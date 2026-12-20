using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Cirnix.Global.ServerStatus
{
    public sealed class FateAnotherRoomProvider : IRoomListProvider, IDisposable
    {
        public const string DefaultProviderId = "fateanother";
        public const string DefaultDisplayName = "FateAnother (789/Another)";
        public const string DefaultEndpointUrl = "https://www.fateanother.com/room_info";
        public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(5);

        private const int ConnectionLeaseTimeoutMs = 60000;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
        private static readonly long MinUnixSeconds = DateTimeOffset.MinValue.ToUnixTimeSeconds();
        private static readonly long MaxUnixSeconds = DateTimeOffset.MaxValue.ToUnixTimeSeconds();

        private static readonly HttpClient SharedHttpClient = CreateSharedHttpClient();

        private readonly Uri _endpointUri;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private readonly object _cacheLock = new object();

        private string _lastETag;
        private RoomListSnapshot _lastSnapshot;

        public string ProviderId => DefaultProviderId;
        public string DisplayName => DefaultDisplayName;
        public TimeSpan RecommendedPollInterval => DefaultPollInterval;
        public string EndpointUrl => _endpointUri.AbsoluteUri;

        static FateAnotherRoomProvider()
        {
            EnsureTls12Enabled();
            ConfigureConnectionLease(new Uri(DefaultEndpointUrl));
        }

        public FateAnotherRoomProvider()
            : this(DefaultEndpointUrl)
        {
        }

        public FateAnotherRoomProvider(string endpointUrl)
        {
            _endpointUri = ValidateEndpoint(endpointUrl);
            ConfigureConnectionLease(_endpointUri);
            _httpClient = SharedHttpClient;
            _ownsHttpClient = false;
        }

        public FateAnotherRoomProvider(string endpointUrl, HttpMessageHandler handler, bool disposeHandler = false)
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));

            _endpointUri = ValidateEndpoint(endpointUrl);
            _httpClient = new HttpClient(handler, disposeHandler)
            {
                Timeout = RequestTimeout
            };
            ApplyDefaultHeaders(_httpClient);
            _ownsHttpClient = true;
        }

        public void Dispose()
        {
            if (_ownsHttpClient)
                _httpClient.Dispose();
        }

        public async Task<RoomListSnapshot> FetchAsync(CancellationToken ct = default)
        {
            string cachedETag;
            RoomListSnapshot cachedSnapshot;
            lock (_cacheLock)
            {
                cachedETag = _lastETag;
                cachedSnapshot = _lastSnapshot;
            }

            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, _endpointUri))
            {
                if (!string.IsNullOrEmpty(cachedETag) && cachedSnapshot != null)
                    request.Headers.TryAddWithoutValidation("If-None-Match", cachedETag);

                using (HttpResponseMessage response = await _httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseContentRead, ct)
                    .ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NotModified)
                    {
                        if (cachedSnapshot != null)
                        {
                            RoomListSnapshot refreshed = cachedSnapshot.WithFetchedAt(DateTimeOffset.UtcNow);
                            lock (_cacheLock)
                            {
                                _lastSnapshot = refreshed;
                            }
                            return refreshed;
                        }

                        lock (_cacheLock)
                        {
                            _lastETag = null;
                        }
                        throw new InvalidOperationException("Received HTTP 304 Not Modified without a cached room snapshot.");
                    }

                    response.EnsureSuccessStatusCode();

                    string json = await ReadContentAsUtf8StringAsync(response.Content).ConfigureAwait(false);
                    DateTimeOffset fetchedAtUtc = DateTimeOffset.UtcNow;
                    RoomListSnapshot snapshot = ParseJson(json, fetchedAtUtc);
                    string newETag = response.Headers.ETag != null ? response.Headers.ETag.ToString() : null;

                    lock (_cacheLock)
                    {
                        _lastETag = string.IsNullOrEmpty(newETag) ? null : newETag;
                        _lastSnapshot = snapshot;
                    }

                    return snapshot;
                }
            }
        }

        public RoomListSnapshot ParseJson(string json, DateTimeOffset fetchedAtUtc)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new FormatException("Room info JSON payload is empty.");

            string normalized = json[0] == '\uFEFF' ? json.Substring(1) : json;
            JObject root;
            using (StringReader sr = new StringReader(normalized))
            using (JsonTextReader reader = new JsonTextReader(sr) { DateParseHandling = DateParseHandling.None })
            {
                JToken parsed = JToken.ReadFrom(reader);
                root = parsed as JObject;
                if (root == null)
                    throw new FormatException("Room info JSON root must be an object.");
            }

            DateTimeOffset serverTimeUtc = TryUnixSecondsToDateTimeOffset(TryParseLong(root["server_time"])) ?? fetchedAtUtc;

            List<RoomEntry> rooms = new List<RoomEntry>();
            List<BotStatus> bots = new List<BotStatus>();
            HashSet<string> usedKeys = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, int> keyCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            JArray botsArray = root["bots"] as JArray;
            if (botsArray != null)
            {
                for (int i = 0; i < botsArray.Count; i++)
                {
                    JObject botObj = botsArray[i] as JObject;
                    if (botObj == null) continue;

                    string botName = ReadString(botObj["bot"]);
                    if (string.IsNullOrEmpty(botName))
                        botName = "UnknownBot";

                    bool isOnline = ReadBool(botObj["online"]);
                    int gameCount = 0;

                    JArray gamesArray = botObj["games"] as JArray;
                    if (gamesArray != null)
                    {
                        for (int g = 0; g < gamesArray.Count; g++)
                        {
                            JObject gameObj = gamesArray[g] as JObject;
                            if (gameObj == null) continue;

                            RoomEntry entry = ParseBotGame(botName, gameObj, usedKeys, keyCounts);
                            rooms.Add(entry);
                            gameCount++;
                        }
                    }

                    bots.Add(new BotStatus(botName, isOnline, gameCount));
                }
            }

            bool pvpgnError = ReadBool(root["pvpgn_error"]);

            JArray pvpgnArray = root["pvpgn"] as JArray;
            if (pvpgnArray != null)
            {
                for (int i = 0; i < pvpgnArray.Count; i++)
                {
                    JObject pvObj = pvpgnArray[i] as JObject;
                    if (pvObj == null) continue;

                    RoomEntry entry = ParsePvpgnRoom(pvObj, usedKeys, keyCounts);
                    rooms.Add(entry);
                }
            }

            return new RoomListSnapshot(
                fetchedAtUtc,
                serverTimeUtc,
                ProviderId,
                DisplayName,
                rooms,
                bots,
                pvpgnError: pvpgnError,
                pvpgnStale: false,
                botsStale: false,
                totalOnlineUsers: null);
        }

        private RoomEntry ParseBotGame(
            string botName,
            JObject gameObj,
            HashSet<string> usedKeys,
            Dictionary<string, int> keyCounts)
        {
            string rawName = ReadString(gameObj["name"]);
            string rawMap = ReadString(gameObj["map"]);
            string mapFileName = RoomEntry.ExtractMapFileName(rawMap);

            long? createdAtUnix = TryParseLong(gameObj["created_at"]);
            DateTimeOffset? createdAtUtc = TryUnixSecondsToDateTimeOffset(createdAtUnix);
            long? startedAtUnix = TryParseLong(gameObj["started_at"]);
            DateTimeOffset? startedAtUtc = TryUnixSecondsToDateTimeOffset(startedAtUnix);

            int? openSlotsRaw = TryParseInt(gameObj["open_slots"]);
            int openSlots = openSlotsRaw.HasValue && openSlotsRaw.Value > 0 ? openSlotsRaw.Value : 0;

            List<RoomPlayer> players = new List<RoomPlayer>();
            int nonObPlayers = 0;
            JArray playersArray = gameObj["players"] as JArray;
            if (playersArray != null)
            {
                for (int p = 0; p < playersArray.Count; p++)
                {
                    JObject pObj = playersArray[p] as JObject;
                    if (pObj == null) continue;

                    string pName = ReadString(pObj["name"]);
                    if (string.IsNullOrEmpty(pName)) continue;

                    bool isObserver = ReadBool(pObj["observer"]);
                    bool isReconnecting = ReadBool(pObj["reconnecting"]);
                    players.Add(new RoomPlayer(pName, isObserver, isReconnecting));
                    if (!isObserver)
                        nonObPlayers++;
                }
            }

            int currentPlayers = players.Count;
            int? maxPlayers = null;
            if (openSlotsRaw.HasValue && (nonObPlayers + openSlots > 0 || currentPlayers > 0))
            {
                maxPlayers = Math.Max(currentPlayers, nonObPlayers + openSlots);
            }

            RoomPhase phase = ParseBotPhase(ReadString(gameObj["phase"]), openSlots, nonObPlayers);
            string baseKey = $"bot:{ProviderId}:{botName}:{createdAtUnix ?? 0}:{rawName}";
            string roomKey = MakeUniqueKey(baseKey, usedKeys, keyCounts);
            string hostDisplay = RoomEntry.ComputeHostDisplay(RoomSource.Bot, botName, players);

            return new RoomEntry(
                roomKey,
                RoomSource.Bot,
                botName,
                string.Empty,
                rawName,
                mapFileName,
                phase,
                currentPlayers,
                maxPlayers,
                openSlots,
                players,
                createdAtUtc,
                startedAtUtc,
                hostDisplay,
                hasWeakIdentity: false,
                isStale: false);
        }

        private RoomEntry ParsePvpgnRoom(
            JObject pvObj,
            HashSet<string> usedKeys,
            Dictionary<string, int> keyCounts)
        {
            string roomId = ReadIdentifierString(pvObj["room_id"]);
            string rawName = ReadString(pvObj["room_name"]);
            int playerCount = TryParseInt(pvObj["player_count"]) ?? 0;
            if (playerCount < 0)
                playerCount = 0;

            bool hasWeakIdentity = string.IsNullOrEmpty(roomId);
            string baseKey = hasWeakIdentity
                ? $"pvpgn-weak:{ProviderId}:{rawName}"
                : $"pvpgn:{ProviderId}:{roomId}";
            string roomKey = MakeUniqueKey(baseKey, usedKeys, keyCounts);

            return new RoomEntry(
                roomKey,
                RoomSource.Pvpgn,
                string.Empty,
                roomId,
                rawName,
                string.Empty,
                RoomPhase.Lobby,
                playerCount,
                null,
                0,
                Array.Empty<RoomPlayer>(),
                null,
                null,
                "PvPGN",
                hasWeakIdentity: hasWeakIdentity,
                isStale: false);
        }

        private static RoomPhase ParseBotPhase(string rawPhase, int openSlots, int nonObPlayers)
        {
            if (string.IsNullOrWhiteSpace(rawPhase))
                return RoomPhase.Unknown;

            switch (rawPhase.Trim().ToLowerInvariant())
            {
                case "lobby":
                    return (openSlots <= 0 && nonObPlayers > 0) ? RoomPhase.Full : RoomPhase.Lobby;
                case "full":
                    return RoomPhase.Full;
                case "loading":
                    return RoomPhase.Loading;
                case "playing":
                case "in_game":
                case "ingame":
                case "started":
                    return RoomPhase.Playing;
                default:
                    return RoomPhase.Unknown;
            }
        }

        private static string MakeUniqueKey(
            string baseKey,
            HashSet<string> usedKeys,
            Dictionary<string, int> keyCounts)
        {
            if (!keyCounts.TryGetValue(baseKey, out int count))
            {
                if (usedKeys.Add(baseKey))
                {
                    keyCounts[baseKey] = 1;
                    return baseKey;
                }
                count = 1;
            }

            while (true)
            {
                count++;
                string candidate = $"{baseKey}#dup{count}";
                if (usedKeys.Add(candidate))
                {
                    keyCounts[baseKey] = count;
                    return candidate;
                }
            }
        }

        private static string ReadString(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null || token.Type == JTokenType.Undefined)
                return string.Empty;

            if (token.Type == JTokenType.String)
                return token.Value<string>() ?? string.Empty;

            if (token is JValue val && val.Value != null)
                return Convert.ToString(val.Value, CultureInfo.InvariantCulture) ?? string.Empty;

            return string.Empty;
        }

        private static string ReadIdentifierString(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null || token.Type == JTokenType.Undefined)
                return string.Empty;

            if (token.Type == JTokenType.Integer)
                return token.Value<long>().ToString(CultureInfo.InvariantCulture);

            if (token.Type == JTokenType.String)
            {
                string s = token.Value<string>();
                return string.IsNullOrWhiteSpace(s) ? string.Empty : s.Trim();
            }

            if (token.Type == JTokenType.Float)
            {
                double d = token.Value<double>();
                if (!double.IsNaN(d) && !double.IsInfinity(d) && Math.Floor(d) == d && d >= long.MinValue && d <= long.MaxValue)
                    return ((long)d).ToString(CultureInfo.InvariantCulture);
            }

            return string.Empty;
        }

        private static bool ReadBool(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null || token.Type == JTokenType.Undefined)
                return false;

            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();

            if (token.Type == JTokenType.Integer)
                return token.Value<long>() != 0;

            if (token.Type == JTokenType.String)
            {
                string s = (token.Value<string>() ?? string.Empty).Trim();
                if (bool.TryParse(s, out bool b))
                    return b;
                if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n))
                    return n != 0;
            }

            return false;
        }

        private static long? TryParseLong(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null || token.Type == JTokenType.Undefined)
                return null;

            if (token.Type == JTokenType.Integer)
                return token.Value<long>();

            if (token.Type == JTokenType.String)
            {
                string s = (token.Value<string>() ?? string.Empty).Trim();
                if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
                    return parsed;
                return null;
            }

            if (token.Type == JTokenType.Float)
            {
                double d = token.Value<double>();
                if (!double.IsNaN(d) && !double.IsInfinity(d) && d >= long.MinValue && d <= long.MaxValue)
                    return (long)d;
            }

            return null;
        }

        private static int? TryParseInt(JToken token)
        {
            long? value = TryParseLong(token);
            if (!value.HasValue)
                return null;

            if (value.Value > int.MaxValue) return int.MaxValue;
            if (value.Value < int.MinValue) return int.MinValue;
            return (int)value.Value;
        }

        private static DateTimeOffset? TryUnixSecondsToDateTimeOffset(long? unixSeconds)
        {
            if (!unixSeconds.HasValue)
                return null;

            long sec = unixSeconds.Value;
            if (sec < MinUnixSeconds || sec > MaxUnixSeconds)
                return null;

            try
            {
                return DateTimeOffset.FromUnixTimeSeconds(sec);
            }
            catch
            {
                return null;
            }
        }

        private static async Task<string> ReadContentAsUtf8StringAsync(HttpContent content)
        {
            byte[] bytes = await content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0)
                return string.Empty;

            return Encoding.UTF8.GetString(bytes);
        }

        private static Uri ValidateEndpoint(string endpointUrl)
        {
            if (string.IsNullOrWhiteSpace(endpointUrl))
                throw new ArgumentException("Endpoint URL must not be empty.", nameof(endpointUrl));

            if (!Uri.TryCreate(endpointUrl.Trim(), UriKind.Absolute, out Uri uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new ArgumentException($"Invalid HTTP/HTTPS endpoint URL: {endpointUrl}", nameof(endpointUrl));
            }

            return uri;
        }

        private static HttpClient CreateSharedHttpClient()
        {
            HttpClientHandler handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            HttpClient client = new HttpClient(handler, disposeHandler: true)
            {
                Timeout = RequestTimeout
            };
            ApplyDefaultHeaders(client);
            return client;
        }

        private static void ApplyDefaultHeaders(HttpClient client)
        {
            client.DefaultRequestHeaders.Accept.Clear();
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            string version = "0.00";
            try
            {
                AppVersion current = AppVersion.Current;
                if (current != null)
                    version = current.ToDisplayString(includePrefixV: false);
            }
            catch
            {
                version = "0.00";
            }

            client.DefaultRequestHeaders.UserAgent.Clear();
            if (!client.DefaultRequestHeaders.UserAgent.TryParseAdd($"OpenCirnix/{version}"))
                client.DefaultRequestHeaders.UserAgent.TryParseAdd("OpenCirnix/0.00");
        }

        private static void EnsureTls12Enabled()
        {
            try
            {
                if ((ServicePointManager.SecurityProtocol & SecurityProtocolType.Tls12) == 0)
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
                // Ignore on restricted environments.
            }
        }

        private static void ConfigureConnectionLease(Uri uri)
        {
            try
            {
                ServicePoint sp = ServicePointManager.FindServicePoint(uri);
                if (sp != null)
                    sp.ConnectionLeaseTimeout = ConnectionLeaseTimeoutMs;
            }
            catch
            {
                // Ignore for synthetic test URIs.
            }
        }
    }
}
