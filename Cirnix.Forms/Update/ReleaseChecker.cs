using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Cirnix.Global;
using Newtonsoft.Json;

namespace Cirnix.Forms.Update
{
    public enum ReleaseCheckStatus
    {
        Success,
        NoReleases,
        RateLimited,
        NetworkError,
        ParseError
    }

    public sealed class ReleaseCheckResult
    {
        public ReleaseCheckStatus Status { get; }
        public Release Recommended { get; }
        public Release Latest { get; }
        public string ErrorMessage { get; }
        public HttpStatusCode? HttpStatusCode { get; }

        public ReleaseCheckResult(
            ReleaseCheckStatus status,
            Release recommended = null,
            Release latest = null,
            string errorMessage = null,
            HttpStatusCode? httpStatusCode = null)
        {
            Status = status;
            Recommended = recommended;
            Latest = latest;
            ErrorMessage = errorMessage;
            HttpStatusCode = httpStatusCode;
        }
    }

    public static class ReleaseChecker
    {
        public const string RepoOwner = "s09289728096";
        public const string RepoName = "OpenCirnix";
        public static readonly string HistoryURL = "https://github.com/s09289728096/OpenCirnix/releases";
        public static readonly string ReleasesApiUrl = "https://api.github.com/repos/s09289728096/OpenCirnix/releases?per_page=10";

        private static readonly object CacheLock = new object();
        private static readonly HttpClient SharedClient = CreateSharedClient();
        private static string _cachedEtag;
        private static ReleaseCheckResult _cachedResult;

        private static HttpClient CreateSharedClient()
        {
            EnsureTls12();
            HttpClientHandler handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            HttpClient client = new HttpClient(handler, disposeHandler: true)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            return client;
        }

        private static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                ServicePointManager.SecurityProtocol &= ~(SecurityProtocolType.Ssl3 | SecurityProtocolType.Tls | SecurityProtocolType.Tls11);
            }
            catch
            {
                // Keep runtime defaults if protocol flags are unavailable.
            }
        }

        public static ReleaseCheckResult ParseReleasesJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new ReleaseCheckResult(ReleaseCheckStatus.ParseError, errorMessage: "Empty JSON response.");

            try
            {
                List<Release> list = JsonConvert.DeserializeObject<List<Release>>(json);
                if (list == null)
                    return new ReleaseCheckResult(ReleaseCheckStatus.ParseError, errorMessage: "Invalid JSON array.");

                Release recommended = null;
                AppVersion recommendedVersion = null;
                Release latest = null;
                AppVersion latestVersion = null;

                for (int i = 0; i < list.Count; i++)
                {
                    Release release = list[i];
                    if (release == null || release.draft) continue;

                    AppVersion version = release.ParsedVersion;
                    if (version == null) continue;

                    if (latest == null || version.CompareTo(latestVersion) > 0)
                    {
                        latest = release;
                        latestVersion = version;
                    }

                    if (!release.prerelease && !version.IsPrerelease)
                    {
                        if (recommended == null || version.CompareTo(recommendedVersion) > 0)
                        {
                            recommended = release;
                            recommendedVersion = version;
                        }
                    }
                }

                if (recommended == null && latest == null)
                    return new ReleaseCheckResult(ReleaseCheckStatus.NoReleases);

                return new ReleaseCheckResult(ReleaseCheckStatus.Success, recommended, latest);
            }
            catch (Exception ex)
            {
                return new ReleaseCheckResult(ReleaseCheckStatus.ParseError, errorMessage: ex.Message);
            }
        }

        public static Task<ReleaseCheckResult> CheckAsync(CancellationToken ct = default)
        {
            return CheckAsync(customHandler: null, ct: ct);
        }

        public static async Task<ReleaseCheckResult> CheckAsync(HttpMessageHandler customHandler, CancellationToken ct = default)
        {
            EnsureTls12();
            bool useSharedCache = customHandler == null;

            HttpClient client = SharedClient;
            bool disposeClient = false;
            if (!useSharedCache)
            {
                client = new HttpClient(customHandler, disposeHandler: false)
                {
                    Timeout = TimeSpan.FromSeconds(15)
                };
                disposeClient = true;
            }

            try
            {
                string etag = null;
                ReleaseCheckResult cached = null;
                if (useSharedCache)
                {
                    lock (CacheLock)
                    {
                        etag = _cachedEtag;
                        cached = _cachedResult;
                    }
                }

                using (HttpRequestMessage request = CreateRequest(etag))
                using (HttpResponseMessage response = await client.SendAsync(request, ct).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NotModified)
                    {
                        if (useSharedCache && cached != null)
                            return cached;

                        // No cached copy available (rare race): retry once without If-None-Match.
                        using (HttpRequestMessage freshRequest = CreateRequest(null))
                        using (HttpResponseMessage freshResponse = await client.SendAsync(freshRequest, ct).ConfigureAwait(false))
                        {
                            return await HandleResponseAsync(freshResponse, useSharedCache).ConfigureAwait(false);
                        }
                    }

                    return await HandleResponseAsync(response, useSharedCache).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new ReleaseCheckResult(ReleaseCheckStatus.NetworkError, errorMessage: ex.Message);
            }
            finally
            {
                if (disposeClient)
                    client.Dispose();
            }
        }

        private static HttpRequestMessage CreateRequest(string etag)
        {
            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, ReleasesApiUrl);
            string versionToken = AppVersion.Current?.ToDisplayString(false) ?? "0.00";
            request.Headers.TryAddWithoutValidation("User-Agent", "OpenCirnix/" + versionToken);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
            if (!string.IsNullOrEmpty(etag))
                request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            return request;
        }

        private static async Task<ReleaseCheckResult> HandleResponseAsync(HttpResponseMessage response, bool updateCache)
        {
            if (response.StatusCode == HttpStatusCode.Forbidden || (int)response.StatusCode == 429)
            {
                bool isRateLimit = (int)response.StatusCode == 429;
                if (!isRateLimit && response.Headers.TryGetValues("X-RateLimit-Remaining", out IEnumerable<string> remaining))
                {
                    isRateLimit = remaining.Any(v => string.Equals(v?.Trim(), "0", StringComparison.Ordinal));
                }

                string body = null;
                try
                {
                    body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Ignore body read failures on error responses.
                }

                if (!isRateLimit && body != null && body.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0)
                    isRateLimit = true;

                return new ReleaseCheckResult(
                    isRateLimit ? ReleaseCheckStatus.RateLimited : ReleaseCheckStatus.NetworkError,
                    errorMessage: string.IsNullOrWhiteSpace(response.ReasonPhrase) ? response.StatusCode.ToString() : response.ReasonPhrase,
                    httpStatusCode: response.StatusCode);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new ReleaseCheckResult(
                    ReleaseCheckStatus.NetworkError,
                    errorMessage: $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}".Trim(),
                    httpStatusCode: response.StatusCode);
            }

            string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            ReleaseCheckResult parsed = ParseReleasesJson(json);

            if (updateCache && (parsed.Status == ReleaseCheckStatus.Success || parsed.Status == ReleaseCheckStatus.NoReleases))
            {
                string responseEtag = response.Headers.ETag != null ? response.Headers.ETag.ToString() : null;
                lock (CacheLock)
                {
                    _cachedResult = parsed;
                    if (!string.IsNullOrEmpty(responseEtag))
                        _cachedEtag = responseEtag;
                }
            }

            return new ReleaseCheckResult(
                parsed.Status,
                parsed.Recommended,
                parsed.Latest,
                parsed.ErrorMessage,
                response.StatusCode);
        }

        // Temporary backward-compatible shims for un-migrated Wave 2 callers (TrayIcon.cs / InfoForm.cs).
        public static Release Recommanded
        {
            get
            {
                ReleaseCheckResult cached = GetCachedResult();
                if (cached == null)
                {
                    GetRelease();
                    cached = GetCachedResult();
                }
                return cached?.Recommended;
            }
        }

        public static Release Latest
        {
            get
            {
                ReleaseCheckResult cached = GetCachedResult();
                if (cached == null)
                {
                    GetRelease();
                    cached = GetCachedResult();
                }
                return cached?.Latest;
            }
        }

        public static bool GetRelease()
        {
            ReleaseCheckResult result = Task.Run(() => CheckAsync()).GetAwaiter().GetResult();
            return result.Status == ReleaseCheckStatus.Success;
        }

        public static bool Check() => GetRelease();

        private static ReleaseCheckResult GetCachedResult()
        {
            lock (CacheLock)
            {
                return _cachedResult;
            }
        }
    }
}
