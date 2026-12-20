using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Cirnix.Global;
using Cirnix.Global.Localization;
using MetroFramework.Forms;

namespace Cirnix.Forms.Update
{
    public sealed partial class UpdateForm : MetroForm, ILocalizable
    {
        private const string ExpectedExeName = "Cirnix.exe";
        private const string ExpectedChecksumName = "SHA256SUMS.txt";
        private const int MaxChecksumFileBytes = 64 * 1024;
        private const int DownloadBufferSize = 81920;

        private static readonly Regex Sha256LineRegex = new Regex(
            @"^(?<hash>[0-9a-fA-F]{64})[ \t]+\*?(?<file>.+?)\s*$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly HttpClient DownloadClient = CreateDownloadClient();

        private readonly Release _targetRelease;
        private readonly Action _beforeExitCleanup;
        private readonly string _displayName;
        private readonly bool _legacyNoRelease;
        private readonly string _programPath;
        private readonly Stopwatch _stopwatch = new Stopwatch();

        private CancellationTokenSource _cts;
        private bool _isWorking;
        private bool _localeSubscribed;
        private bool _handoffCompleted;
        private string _currentTitleKey = "Update.HeaderRunning";
        private string _currentMsgKey = "Update.Connecting";
        private bool _hasDynamicProgressText;

        public UpdateForm(Release targetRelease, Action beforeExitCleanup = null)
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            _targetRelease = targetRelease;
            _beforeExitCleanup = beforeExitCleanup;
            _displayName = Global.Theme.Title;
            _programPath = Assembly.GetEntryAssembly()?.Location;

            SubscribeLocale();
            ApplyLocale();
            Shown += UpdateForm_Shown;
        }

        // Temporary backward-compatible overloads for un-migrated Wave 2 callers (TrayIcon.cs / InfoForm.cs).
        public UpdateForm(string name, string url) : this(name, url, false)
        {
        }

        public UpdateForm(string name, string url, bool isSingle)
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            _displayName = string.IsNullOrWhiteSpace(name) ? Global.Theme.Title : name;
            _programPath = Assembly.GetEntryAssembly()?.Location;
            _targetRelease = FindCachedReleaseByUrl(url);
            _legacyNoRelease = _targetRelease == null;
            _ = isSingle;

            SubscribeLocale();
            ApplyLocale();
            Shown += UpdateForm_Shown;
        }

        private static HttpClient CreateDownloadClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                ServicePointManager.SecurityProtocol &= ~(SecurityProtocolType.Ssl3 | SecurityProtocolType.Tls | SecurityProtocolType.Tls11);
            }
            catch
            {
                // Ignore if runtime does not support changing protocol flags.
            }

            HttpClientHandler handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            HttpClient client = new HttpClient(handler, disposeHandler: true)
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
            string versionToken = AppVersion.Current?.ToDisplayString(false) ?? "0.00";
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "OpenCirnix/" + versionToken);
            return client;
        }

        private static Release FindCachedReleaseByUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            Release latest = ReleaseChecker.Latest;
            if (ReleaseMatchesUrl(latest, url)) return latest;
            Release recommended = ReleaseChecker.Recommanded;
            if (ReleaseMatchesUrl(recommended, url)) return recommended;
            return null;
        }

        private static bool ReleaseMatchesUrl(Release release, string url)
        {
            if (release?.assets == null) return false;
            Release.Asset exe = release.FindExecutableAsset();
            return exe != null && string.Equals(exe.browser_download_url, url, StringComparison.OrdinalIgnoreCase);
        }

        private void SubscribeLocale()
        {
            if (!_localeSubscribed)
            {
                Locale.LanguageChanged += OnLanguageChanged;
                _localeSubscribed = true;
            }
        }

        private void CleanupLocaleSubscription()
        {
            if (_localeSubscribed)
            {
                Locale.LanguageChanged -= OnLanguageChanged;
                _localeSubscribed = false;
            }
        }

        private void DisposeRuntimeResources()
        {
            if (_cts != null)
            {
                _cts.Dispose();
                _cts = null;
            }
        }

        private void OnLanguageChanged()
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                if (IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke(new Action(ApplyLocale));
                    }
                    catch (InvalidOperationException)
                    {
                        // Handle torn down concurrently.
                    }
                }
                return;
            }
            ApplyLocale();
        }

        public void ApplyLocale()
        {
            if (IsDisposed || Disposing) return;
            Text = Locale.T("Update.WindowTitle", _displayName);
            LabelTitle.Text = Locale.T(_currentTitleKey);
            if (!_hasDynamicProgressText)
                LabelMsg.Text = Locale.T(_currentMsgKey);
            BTN_Cancel.Text = Locale.T("Common.Cancel");
        }

        private async void UpdateForm_Shown(object sender, EventArgs e)
        {
            await RunUpdateWorkflowAsync();
        }

        private async Task RunUpdateWorkflowAsync()
        {
            if (_isWorking) return;
            _isWorking = true;
            string downloadPath = null;
            string helperPath = null;

            try
            {
                SetStatus("Update.HeaderRunning", "Update.Connecting");

                if (_legacyNoRelease || _targetRelease == null)
                {
                    OfferManualDownload(ReleaseChecker.HistoryURL, "Tray.UpdateNoHashMsg", askYesNo: true);
                    return;
                }

                Release.Asset exeAsset = _targetRelease.FindExecutableAsset();
                Release.Asset checksumAsset = _targetRelease.FindChecksumAsset();
                string releasePageUrl = IsHttpsUrl(_targetRelease.html_url)
                    ? _targetRelease.html_url
                    : ReleaseChecker.HistoryURL;

                if (exeAsset == null || !IsHttpsUrl(exeAsset.browser_download_url))
                {
                    SetStatus("Update.FailedTitle", "Update.InvalidPackage");
                    MetroDialog.OK(
                        Locale.T("Update.FailedTitle"),
                        Locale.T("Update.FailedMsg", Locale.T("Update.InvalidPackage")));
                    OfferOpenBrowserIfDesired(releasePageUrl);
                    return;
                }

                // Approved Q10: refuse unverified auto-install if SHA256SUMS.txt is missing.
                if (checksumAsset == null || !IsHttpsUrl(checksumAsset.browser_download_url))
                {
                    OfferManualDownload(releasePageUrl, "Tray.UpdateNoHashMsg", askYesNo: true);
                    return;
                }

                if (string.IsNullOrEmpty(_programPath))
                {
                    ShowUpdateFailure(Locale.T("Update.InvalidPackage"));
                    return;
                }

                string appDir = Path.GetDirectoryName(_programPath);
                string writeError = null;
                if (string.IsNullOrEmpty(appDir) || !CanWriteToDirectory(appDir, out writeError))
                {
                    ShowUpdateFailure(writeError ?? Locale.T("Update.InvalidPackage"));
                    OfferOpenBrowserIfDesired(releasePageUrl);
                    return;
                }

                _cts = new CancellationTokenSource();
                CancellationToken ct = _cts.Token;

                // Step 3: download and parse SHA256SUMS.txt
                string checksumText = await DownloadTextAsync(checksumAsset.browser_download_url, MaxChecksumFileBytes, ct);
                if (!TryParseSha256Sums(checksumText, ExpectedExeName, out string expectedSha256))
                {
                    ShowUpdateFailure(Locale.T("Update.HashMismatch"));
                    return;
                }

                // Step 4: stream download Cirnix.exe with incremental SHA-256
                downloadPath = Path.Combine(appDir, $"{ExpectedExeName}.download.{Guid.NewGuid():N}");
                string actualSha256 = await DownloadAndHashAsync(
                    exeAsset.browser_download_url,
                    exeAsset.size,
                    downloadPath,
                    ct);

                // Step 5: verify downloaded executable
                SetStatus("Update.Verifying", "Update.Verifying");
                if (!VerifyDownloadedExecutable(downloadPath, expectedSha256, actualSha256, _targetRelease.ParsedVersion, out string verifyErrorKey))
                {
                    SafeDeleteFile(downloadPath);
                    downloadPath = null;
                    ShowUpdateFailure(Locale.T(verifyErrorKey));
                    return;
                }

                // Verification passed: disable cancel before handing off to helper process.
                BTN_Cancel.Enabled = false;
                _isWorking = false;

                SetStatus("Update.DoneTitle", "Update.DoneRestartLabel");
                progressBarUpdateState.ProgressBarStyle = ProgressBarStyle.Continuous;
                progressBarUpdateState.Value = 100;
                MetroDialog.OK(Locale.T("Update.DoneTitle"), Locale.T("Update.DoneRestartMsg"));

                // Step 7: copy verified download to %TEMP% helper and launch Unicode self-swap mode.
                helperPath = Path.Combine(Path.GetTempPath(), $"OpenCirnixUpdater_{Guid.NewGuid():N}.exe");
                File.Copy(downloadPath, helperPath, overwrite: true);

                string backupPath = _programPath + ".bak";
                int currentPid = Process.GetCurrentProcess().Id;
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = helperPath,
                    Arguments = BuildApplyUpdateArgs(currentPid, _programPath, downloadPath, backupPath),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetTempPath()
                };

                Process.Start(psi);
                _handoffCompleted = true;

                // Release resources / hooks via caller cleanup callback (or fallback global shutdown) and exit.
                Action cleanup = _beforeExitCleanup ?? Globals.ProgramShutDown;
                cleanup?.Invoke();
                Close();
                Application.Exit();
            }
            catch (OperationCanceledException)
            {
                SafeDeleteFile(downloadPath);
                downloadPath = null;
                CloseSafely();
            }
            catch (Exception ex)
            {
                SafeDeleteFile(helperPath);
                SafeDeleteFile(downloadPath);
                helperPath = null;
                downloadPath = null;
                ShowUpdateFailure(ex.Message);
            }
            finally
            {
                _isWorking = false;
                if (!_handoffCompleted)
                    CloseSafely();
            }
        }

        private async Task<string> DownloadTextAsync(string url, int maxBytes, CancellationToken ct)
        {
            using (HttpResponseMessage response = await DownloadClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                long? contentLength = response.Content.Headers.ContentLength;
                if (contentLength.HasValue && contentLength.Value > maxBytes)
                    throw new InvalidDataException("Checksum file exceeds maximum allowed size.");

                using (Stream stream = await response.Content.ReadAsStreamAsync())
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buffer = new byte[4096];
                    int totalRead = 0;
                    int read;
                    while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                    {
                        totalRead += read;
                        if (totalRead > maxBytes)
                            throw new InvalidDataException("Checksum file exceeds maximum allowed size.");
                        ms.Write(buffer, 0, read);
                    }
                    return Encoding.UTF8.GetString(ms.ToArray());
                }
            }
        }

        private async Task<string> DownloadAndHashAsync(string url, long expectedSizeHint, string destinationPath, CancellationToken ct)
        {
            _stopwatch.Restart();
            long lastUiUpdateMs = -1000;

            using (HttpResponseMessage response = await DownloadClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                long totalBytes = response.Content.Headers.ContentLength ?? expectedSizeHint;
                if (totalBytes <= 0)
                    SetProgressMarquee();
                else
                    SetProgressValue(0);

                using (Stream responseStream = await response.Content.ReadAsStreamAsync())
                using (FileStream fileStream = new FileStream(
                    destinationPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    DownloadBufferSize,
                    useAsync: true))
                using (SHA256 sha256 = SHA256.Create())
                {
                    byte[] buffer = new byte[DownloadBufferSize];
                    long received = 0;
                    int bytesRead;

                    while ((bytesRead = await responseStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                    {
                        sha256.TransformBlock(buffer, 0, bytesRead, null, 0);
                        await fileStream.WriteAsync(buffer, 0, bytesRead, ct);
                        received += bytesRead;

                        long elapsedMs = _stopwatch.ElapsedMilliseconds;
                        if (elapsedMs - lastUiUpdateMs >= 100)
                        {
                            lastUiUpdateMs = elapsedMs;
                            UpdateDownloadProgressUi(received, totalBytes);
                        }
                    }

                    sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    await fileStream.FlushAsync(ct);

                    if (received <= 0)
                        throw new InvalidDataException("Downloaded file is empty.");

                    UpdateDownloadProgressUi(received, totalBytes > 0 ? totalBytes : received);
                    return BytesToLowerHex(sha256.Hash);
                }
            }
        }

        private bool VerifyDownloadedExecutable(
            string filePath,
            string expectedSha256Hex,
            string actualSha256Hex,
            AppVersion targetVersion,
            out string errorKey)
        {
            errorKey = "Update.InvalidPackage";
            FileInfo info = new FileInfo(filePath);
            if (!info.Exists || info.Length < 2)
                return false;

            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int b0 = fs.ReadByte();
                int b1 = fs.ReadByte();
                if (b0 != 0x4D || b1 != 0x5A) // PE "MZ" header
                    return false;
            }

            if (!string.Equals(actualSha256Hex, expectedSha256Hex, StringComparison.OrdinalIgnoreCase))
            {
                errorKey = "Update.HashMismatch";
                return false;
            }

            try
            {
                AssemblyName asmName = AssemblyName.GetAssemblyName(filePath);
                if (asmName?.Version == null)
                    return false;

                if (targetVersion != null
                    && (asmName.Version.Major != targetVersion.Major || asmName.Version.Minor != targetVersion.Minor))
                {
                    return false;
                }
            }
            catch (BadImageFormatException)
            {
                return false;
            }
            catch (FileLoadException)
            {
                return false;
            }

            errorKey = null;
            return true;
        }

        private void UpdateDownloadProgressUi(long received, long totalBytes)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;

            double receivedMb = Math.Round(received / 1048576.0, 1);
            string speedText = FormatTransmissionSpeed(received);

            _hasDynamicProgressText = true;
            if (totalBytes > 0)
            {
                int percent = (int)Math.Min(100, Math.Max(0, (received * 100L) / totalBytes));
                double totalMb = Math.Round(totalBytes / 1048576.0, 1);
                string remainingText = FormatRemainingTime(received, totalBytes);

                SetProgressValue(percent);
                LabelMsg.Text = string.Format(
                    "{0}    {1}\n{2}    {3}",
                    Locale.T("Update.Downloading", receivedMb, totalMb),
                    Locale.T("Update.Progress", percent),
                    Locale.T("Update.Speed", speedText),
                    Locale.T("Update.Remaining", remainingText));
            }
            else
            {
                SetProgressMarquee();
                LabelMsg.Text = string.Format(
                    "{0}\n{1}",
                    Locale.T("Update.Downloading", receivedMb, "?"),
                    Locale.T("Update.Speed", speedText));
            }
        }

        private void SetStatus(string titleKey, string msgKey)
        {
            _currentTitleKey = titleKey;
            _currentMsgKey = msgKey;
            _hasDynamicProgressText = false;
            if (IsDisposed || Disposing) return;
            LabelTitle.Text = Locale.T(titleKey);
            LabelMsg.Text = Locale.T(msgKey);
        }

        private void SetProgressMarquee()
        {
            if (IsDisposed || Disposing) return;
            if (progressBarUpdateState.ProgressBarStyle != ProgressBarStyle.Marquee)
                progressBarUpdateState.ProgressBarStyle = ProgressBarStyle.Marquee;
        }

        private void SetProgressValue(int percent)
        {
            if (IsDisposed || Disposing) return;
            if (progressBarUpdateState.ProgressBarStyle != ProgressBarStyle.Continuous)
                progressBarUpdateState.ProgressBarStyle = ProgressBarStyle.Continuous;
            int clamped = Math.Max(0, Math.Min(100, percent));
            progressBarUpdateState.Value = clamped;
        }

        private string FormatTransmissionSpeed(long received)
        {
            long elapsedMs = _stopwatch.ElapsedMilliseconds;
            if (elapsedMs <= 0) return "0 B";
            double speed = received / (elapsedMs / 1000.0);
            if (speed >= 1000000) return $"{Math.Round(speed / 1048576.0, 1)}MB";
            if (speed >= 1000) return $"{Math.Round(speed / 1024.0, 1)}KB";
            return $"{Math.Round(speed)}bytes";
        }

        private string FormatRemainingTime(long received, long totalBytes)
        {
            long elapsedMs = _stopwatch.ElapsedMilliseconds;
            if (received <= 0 || elapsedMs <= 0 || totalBytes <= received)
                return Locale.T("Update.Finishing");

            double bytesPerSecond = received / (elapsedMs / 1000.0);
            if (bytesPerSecond <= 0)
                return Locale.T("Update.Finishing");

            long leftSeconds = (long)Math.Round((totalBytes - received) / bytesPerSecond, 0);
            if (leftSeconds <= 0)
                return Locale.T("Update.Finishing");

            StringBuilder sb = new StringBuilder();
            if (leftSeconds >= 60)
            {
                sb.Append(Locale.T("Update.RemainingMin", leftSeconds / 60));
                if (leftSeconds % 60 > 0)
                    sb.Append(' ');
            }
            if (leftSeconds % 60 > 0)
                sb.Append(Locale.T("Update.RemainingSec", leftSeconds % 60));

            return sb.Length > 0 ? sb.ToString() : Locale.T("Update.Finishing");
        }

        private void ShowUpdateFailure(string detail)
        {
            SetStatus("Update.FailedTitle", "Update.FailedTitle");
            if (!IsDisposed && !Disposing)
            {
                MetroDialog.OK(
                    Locale.T("Update.FailedTitle"),
                    Locale.T("Update.FailedMsg", detail ?? string.Empty));
            }
        }

        private void OfferManualDownload(string url, string messageKey, bool askYesNo)
        {
            if (IsDisposed || Disposing) return;
            if (askYesNo)
            {
                if (MetroDialog.YesNo(Locale.T("Update.FailedTitle"), Locale.T(messageKey)))
                    OpenUrlInBrowser(url);
            }
            else
            {
                MetroDialog.OK(Locale.T("Update.FailedTitle"), Locale.T(messageKey));
                OpenUrlInBrowser(url);
            }
        }

        private void OfferOpenBrowserIfDesired(string url)
        {
            if (IsDisposed || Disposing || !IsHttpsUrl(url)) return;
            if (MetroDialog.YesNo(Locale.T("Info.OpenReleasePage"), url))
                OpenUrlInBrowser(url);
        }

        private static void OpenUrlInBrowser(string url)
        {
            if (!IsHttpsUrl(url)) return;
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore browser launch failures.
            }
        }

        private void CloseSafely()
        {
            if (IsDisposed || Disposing) return;
            try
            {
                Close();
            }
            catch
            {
                // Ignore close failures during teardown.
            }
        }

        private void BTN_Cancel_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void UpdateForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_handoffCompleted || !_isWorking) return;

            if (_cts != null && !_cts.IsCancellationRequested)
            {
                e.Cancel = true;
                if (MetroDialog.YesNo(Locale.T("Update.CancelTitle"), Locale.T("Update.CancelMsg")))
                {
                    BTN_Cancel.Enabled = false;
                    _cts.Cancel();
                }
            }
            else
            {
                e.Cancel = true;
            }
        }

        private static bool IsHttpsUrl(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out Uri uri)
                && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        }

        private static bool CanWriteToDirectory(string directoryPath, out string error)
        {
            error = null;
            string probePath = Path.Combine(directoryPath, $".cirnix_write_probe_{Guid.NewGuid():N}.tmp");
            try
            {
                using (FileStream fs = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0);
                }
                File.Delete(probePath);
                return true;
            }
            catch (Exception ex)
            {
                SafeDeleteFile(probePath);
                error = ex.Message;
                return false;
            }
        }

        private static string BytesToLowerHex(byte[] bytes)
        {
            char[] hex = new char[bytes.Length * 2];
            const string alphabet = "0123456789abcdef";
            for (int i = 0; i < bytes.Length; i++)
            {
                int b = bytes[i];
                hex[i * 2] = alphabet[b >> 4];
                hex[i * 2 + 1] = alphabet[b & 0x0F];
            }
            return new string(hex);
        }

        private static void SafeDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best effort cleanup only.
            }
        }

        private static string BuildApplyUpdateArgs(int pid, string targetPath, string sourcePath, string backupPath)
        {
            return $"--apply-update --pid {pid} --target \"{targetPath}\" --source \"{sourcePath}\" --backup \"{backupPath}\"";
        }

        public static bool TryParseSha256Sums(string content, string fileName, out string expectedHex)
        {
            expectedHex = null;
            if (string.IsNullOrWhiteSpace(content) || string.IsNullOrWhiteSpace(fileName))
                return false;

            string text = content[0] == '\uFEFF' ? content.Substring(1) : content;
            string normalizedTarget = fileName.Trim();
            if (normalizedTarget.StartsWith("./", StringComparison.Ordinal) || normalizedTarget.StartsWith(".\\", StringComparison.Ordinal))
                normalizedTarget = normalizedTarget.Substring(2);

            string[] lines = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries);
            string found = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed[0] == '#') continue;

                Match match = Sha256LineRegex.Match(trimmed);
                if (!match.Success) continue;

                string candidate = match.Groups["file"].Value.Trim();
                if (candidate.StartsWith("./", StringComparison.Ordinal) || candidate.StartsWith(".\\", StringComparison.Ordinal))
                    candidate = candidate.Substring(2);

                if (string.Equals(candidate, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    string hex = match.Groups["hash"].Value.ToLowerInvariant();
                    if (found != null && !string.Equals(found, hex, StringComparison.Ordinal))
                        return false; // Conflicting duplicate entries.
                    found = hex;
                }
            }

            if (found == null) return false;
            expectedHex = found;
            return true;
        }

        public static int RunApplyUpdateMode(string[] args)
        {
            if (args == null) return 2;

            int pid = -1;
            string targetPath = null;
            string sourcePath = null;
            string backupPath = null;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "--apply-update", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (string.Equals(arg, "--pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    if (!int.TryParse(args[++i], out pid) || pid < 0)
                        return 2;
                }
                else if (string.Equals(arg, "--target", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    targetPath = args[++i];
                }
                else if (string.Equals(arg, "--source", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    sourcePath = args[++i];
                }
                else if (string.Equals(arg, "--backup", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    backupPath = args[++i];
                }
                else
                {
                    return 2;
                }
            }

            if (pid < 0
                || string.IsNullOrWhiteSpace(targetPath)
                || string.IsNullOrWhiteSpace(sourcePath)
                || string.IsNullOrWhiteSpace(backupPath))
            {
                return 2;
            }

            string currentHelperPath = Assembly.GetEntryAssembly()?.Location;
            int code = ApplyUpdateCore(pid, targetPath, sourcePath, backupPath, currentHelperPath, launchUpdated: true, out string error);
            if (code != 0 && !string.IsNullOrEmpty(error))
            {
                try { Console.Error.WriteLine(error); } catch { }
            }
            return code;
        }

        public static int ApplyUpdateCore(
            int oldPid,
            string targetPath,
            string sourcePath,
            string backupPath,
            string currentHelperPath,
            bool launchUpdated,
            out string error)
        {
            error = null;

            if (string.IsNullOrWhiteSpace(targetPath)
                || string.IsNullOrWhiteSpace(sourcePath)
                || string.IsNullOrWhiteSpace(backupPath))
            {
                error = "Missing required path argument.";
                return 2;
            }

            if (string.Equals(Path.GetFullPath(targetPath), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetFullPath(targetPath), Path.GetFullPath(backupPath), StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(backupPath), StringComparison.OrdinalIgnoreCase))
            {
                error = "Target, source, and backup paths must be distinct.";
                return 2;
            }

            if (oldPid > 0)
            {
                try
                {
                    using (Process oldProc = Process.GetProcessById(oldPid))
                    {
                        if (!oldProc.HasExited && !oldProc.WaitForExit(15000))
                        {
                            error = $"Timed out waiting for process {oldPid} to exit.";
                            return 3;
                        }
                    }
                }
                catch (ArgumentException)
                {
                    // Process already exited before helper started.
                }
                catch (InvalidOperationException)
                {
                    // Process already exited.
                }
            }

            try
            {
                FileInfo srcInfo = new FileInfo(sourcePath);
                if (!srcInfo.Exists || srcInfo.Length <= 0)
                {
                    error = "Source update file is missing or empty.";
                    return 4;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return 4;
            }

            bool movedTargetToBackup = false;
            try
            {
                if (File.Exists(backupPath))
                    RetryFileOp(() => File.Delete(backupPath));

                if (File.Exists(targetPath))
                {
                    RetryFileOp(() => File.Move(targetPath, backupPath));
                    movedTargetToBackup = true;
                }

                try
                {
                    RetryFileOp(() => File.Move(sourcePath, targetPath));
                }
                catch (Exception moveSourceEx)
                {
                    if (movedTargetToBackup && !File.Exists(targetPath) && File.Exists(backupPath))
                    {
                        try
                        {
                            RetryFileOp(() => File.Move(backupPath, targetPath));
                        }
                        catch (Exception rollbackEx)
                        {
                            error = $"Swap failed ({moveSourceEx.Message}); rollback also failed ({rollbackEx.Message}).";
                            return 6;
                        }
                    }
                    error = $"Swap failed and backup was restored: {moveSourceEx.Message}";
                    return 5;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return 5;
            }

            if (launchUpdated)
            {
                try
                {
                    StringBuilder args = new StringBuilder("--updated");
                    if (!string.IsNullOrWhiteSpace(currentHelperPath))
                        args.Append($" --cleanup \"{currentHelperPath}\"");
                    if (!string.IsNullOrWhiteSpace(backupPath))
                        args.Append($" --backup \"{backupPath}\"");

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = targetPath,
                        Arguments = args.ToString(),
                        UseShellExecute = false,
                        WorkingDirectory = Path.GetDirectoryName(targetPath) ?? Environment.CurrentDirectory
                    };
                    Process.Start(psi);
                }
                catch (Exception ex)
                {
                    error = $"Update applied, but relaunch failed: {ex.Message}";
                    return 7;
                }
            }

            return 0;
        }

        public static void MarkUpdated()
        {
            Globals.isUpdated = true;
        }

        public static int RunSmokeTest()
        {
            try
            {
                string[] locales = { "zh-TW", "zh-CN", "ko-KR" };
                for (int i = 0; i < locales.Length; i++)
                {
                    if (!Locale.SetLocale(locales[i], persist: false))
                    {
                        Console.Error.WriteLine($"SMOKE_FAIL: SetLocale failed for {locales[i]}");
                        return 1;
                    }

                    string optionLabel = Locale.T("Main.BtnOption");
                    if (string.IsNullOrWhiteSpace(optionLabel) || string.Equals(optionLabel, "Main.BtnOption", StringComparison.Ordinal))
                    {
                        Console.Error.WriteLine($"SMOKE_FAIL: Missing Main.BtnOption for {locales[i]}");
                        return 1;
                    }
                }

                if (AppVersion.Current == null)
                {
                    Console.Error.WriteLine("SMOKE_FAIL: AppVersion.Current is null");
                    return 1;
                }

                // Minimal uncompressed 2x2 24-bit top-left TGA (18-byte header + 12-byte pixel data).
                byte[] tinyTga = new byte[30];
                tinyTga[2] = 2;     // Uncompressed true-color
                tinyTga[12] = 2;    // Width = 2
                tinyTga[14] = 2;    // Height = 2
                tinyTga[16] = 24;   // 24 bits per pixel
                tinyTga[17] = 0x20; // Top-left origin
                // Pixel (0,0) red, (1,0) green, (0,1) blue, (1,1) white (BGR order)
                tinyTga[18] = 0x00; tinyTga[19] = 0x00; tinyTga[20] = 0xFF;
                tinyTga[21] = 0x00; tinyTga[22] = 0xFF; tinyTga[23] = 0x00;
                tinyTga[24] = 0xFF; tinyTga[25] = 0x00; tinyTga[26] = 0x00;
                tinyTga[27] = 0xFF; tinyTga[28] = 0xFF; tinyTga[29] = 0xFF;

                using (System.Drawing.Bitmap bmp = TgaReader.Load(tinyTga))
                {
                    if (bmp == null || bmp.Width != 2 || bmp.Height != 2)
                    {
                        Console.Error.WriteLine("SMOKE_FAIL: TgaReader did not return 2x2 bitmap");
                        return 1;
                    }
                }

                Console.WriteLine("SMOKE_OK");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"SMOKE_FAIL: {ex.GetType().Name}: {ex.Message}");
                return 1;
            }
        }

        private static void RetryFileOp(Action action, int maxAttempts = 10, int delayMs = 200)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    action();
                    return;
                }
                catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && attempt < maxAttempts)
                {
                    Thread.Sleep(delayMs);
                }
            }
        }
    }
}
