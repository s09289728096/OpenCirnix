using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cirnix.Global
{
    public static class Globals
    {
        public static readonly string DocumentPath = $"{Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)}\\Warcraft III";
        public static readonly string ResourcePath = $"{Environment.GetEnvironmentVariable("APPDATA")}\\Cirnix";
        public static string[] Code { get; set; }
        public static int[] version { get; set; }
        public static AppVersion CirnixVersion { get; set; } = AppVersion.Current;
        public static HotkeyList hotkeyList { get; set; }
        public static CommandList commandList { get; set; }
        public static SaveFilePath saveFilePath { get; set; }
        public static string[] Category { get; set; }
        public static bool isOnline { get; set; }
        public static bool isUpdated { get; set; }
        public static CommandTag UserState;
        public static List<string> args = new List<string>();
        public static Action ProgramShutDown;
        public static Action<int> ListUpdate;
        public static IntPtr GlobalHandle = IntPtr.Zero;

        private static bool _exceptionHandlersRegistered;
        private static readonly string[] CheatSetPhases = LoadCheatPhrases();
        private static readonly ByteAhoCorasick CheatAutomaton = new ByteAhoCorasick(CheatSetPhases);

        private static string[] LoadCheatPhrases()
        {
            string raw = Properties.Resources.CheatSetPhrase ?? string.Empty;
            if (raw.Length > 0 && raw[0] == '\uFEFF')
                raw = raw.Substring(1);

            string[] split = raw.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            List<string> phrases = new List<string>(split.Length);
            for (int i = 0; i < split.Length; i++)
            {
                string line = split[i].TrimEnd('\r');
                if (line.Length > 0)
                    phrases.Add(line);
            }
            Debug.Assert(phrases.Count == 25, $"Expected 25 cheat phrases in CheatSetPhrase.txt, got {phrases.Count}.");
            return phrases.ToArray();
        }

        private sealed class ByteAhoCorasick
        {
            private readonly int[] _next;
            private readonly bool[] _match;
            private readonly int _stateCount;

            public ByteAhoCorasick(string[] phrases)
            {
                if (phrases == null || phrases.Length == 0)
                {
                    _next = Array.Empty<int>();
                    _match = Array.Empty<bool>();
                    _stateCount = 0;
                    return;
                }

                List<int[]> trie = new List<int[]>(1024);
                List<bool> isMatch = new List<bool>(1024);

                trie.Add(CreateFilledRow(-1));
                isMatch.Add(false);

                for (int p = 0; p < phrases.Length; p++)
                {
                    string phrase = phrases[p];
                    if (string.IsNullOrEmpty(phrase)) continue;

                    byte[] bytes = Encoding.UTF8.GetBytes(phrase);
                    int state = 0;
                    for (int i = 0; i < bytes.Length; i++)
                    {
                        int b = bytes[i];
                        int next = trie[state][b];
                        if (next == -1)
                        {
                            next = trie.Count;
                            trie.Add(CreateFilledRow(-1));
                            isMatch.Add(false);
                            trie[state][b] = next;
                        }
                        state = next;
                    }
                    isMatch[state] = true;
                }

                int count = trie.Count;
                int[] fail = new int[count];
                Queue<int> queue = new Queue<int>();

                int[] root = trie[0];
                for (int b = 0; b < 256; b++)
                {
                    int child = root[b];
                    if (child == -1)
                    {
                        root[b] = 0;
                    }
                    else
                    {
                        fail[child] = 0;
                        queue.Enqueue(child);
                    }
                }

                while (queue.Count > 0)
                {
                    int u = queue.Dequeue();
                    int[] row = trie[u];
                    int[] failRow = trie[fail[u]];
                    for (int b = 0; b < 256; b++)
                    {
                        int v = row[b];
                        if (v != -1)
                        {
                            int f = failRow[b];
                            fail[v] = f;
                            if (isMatch[f]) isMatch[v] = true;
                            queue.Enqueue(v);
                        }
                        else
                        {
                            row[b] = failRow[b];
                        }
                    }
                }

                int[] flat = new int[count * 256];
                for (int s = 0; s < count; s++)
                {
                    Array.Copy(trie[s], 0, flat, s << 8, 256);
                }

                _next = flat;
                _match = isMatch.ToArray();
                _stateCount = count;
            }

            private static int[] CreateFilledRow(int value)
            {
                int[] row = new int[256];
                for (int i = 0; i < 256; i++)
                    row[i] = value;
                return row;
            }

            public bool ContainsAny(byte[] data)
            {
                if (data == null || data.Length == 0 || _stateCount == 0)
                    return false;

                int state = 0;
                int[] next = _next;
                bool[] match = _match;
                for (int i = 0; i < data.Length; i++)
                {
                    state = next[(state << 8) | data[i]];
                    if (match[state]) return true;
                }
                return false;
            }
        }

        public static void InitGlobal(bool IsUpdated)
        {
            if (!Directory.Exists(ResourcePath))
                Directory.CreateDirectory(ResourcePath);

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; // TLS 1.3 when supported
            }
            catch
            {
                // Keep TLS 1.2 only when OS/.NET runtime does not recognize TLS 1.3 enum value.
            }

            Settings.MigrateLegacyBlockKeys();
            Locale.Init();

            Code = new string[24];
            hotkeyList = new HotkeyList();
            commandList = new CommandList();
            saveFilePath = new SaveFilePath();
            UserState = CommandTag.None;

            CirnixVersion = AppVersion.Current;
            version = new int[3] { CirnixVersion.Major, CirnixVersion.Minor, CirnixVersion.Revision };

            saveFilePath.Read();
            Category = new string[3];
            Category[0] = Settings.MapType;
            Category[1] = Settings.HeroType;
            isOnline = false;
            isUpdated = IsUpdated;
            Theme.LoadTheme();
            ExceptionSender.Init();

            if (!_exceptionHandlersRegistered)
            {
                Application.ThreadException += new ThreadExceptionEventHandler(ExceptionSender.Application_ThreadException);
                Thread.GetDomain().UnhandledException += new UnhandledExceptionEventHandler(ExceptionSender.Application_UnhandledException);
                _exceptionHandlersRegistered = true;
            }
        }

        public static string GetLastest(string directory)
        {
            try
            {
                FileInfo fileInv = null;
                if (Directory.Exists(directory))
                {
                    DirectoryInfo di = new DirectoryInfo(directory);
                    foreach (FileInfo item in di.EnumerateFiles())
                    {
                        if (fileInv == null)
                        {
                            fileInv = item;
                            continue;
                        }

                        int cmp = DateTime.Compare(fileInv.LastWriteTime, item.LastWriteTime);
                        if (cmp < 0 || (cmp == 0 && DateTime.Compare(fileInv.LastAccessTime, item.LastAccessTime) < 0))
                        {
                            fileInv = item;
                        }
                    }
                }
                return fileInv?.FullName;
            }
            catch
            {
                return null;
            }
        }

        public static string[] GetDirectoryList(string directory)
        {
            try
            {
                if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                    return Array.Empty<string>();

                List<string> names = new List<string>();
                foreach (string dir in Directory.EnumerateDirectories(directory))
                {
                    names.Add(Path.GetFileName(dir));
                }
                return names.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public static string[] GetFileList(string directory, bool isOnlyTXT = true)
        {
            try
            {
                if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                    return Array.Empty<string>();

                List<string> names = new List<string>();
                foreach (string file in Directory.EnumerateFiles(directory))
                {
                    if (!isOnlyTXT || string.Equals(Path.GetExtension(file), ".txt", StringComparison.OrdinalIgnoreCase))
                        names.Add(Path.GetFileName(file));
                }
                return names.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public static string GetCurrentPath(int depth)
        {
            switch (depth)
            {
                case 0:
                    return saveFilePath.GetFullPath(Category[0]);
                case 1:
                    return $"{saveFilePath.GetFullPath(Category[0])}\\{Category[1]}";
                case 2:
                    return $"{saveFilePath.GetFullPath(Category[0])}\\{Category[1]}\\{Category[2]}";
                default:
                    throw new Exception("Unspecified Value.");
            }
        }

        public static string GetFileTime(string Path)
        {
            return new FileInfo(Path).LastAccessTime.ToString("yyyy-MM-dd HH.mm.ss");
        }

        private static void ClearCodes()
        {
            if (Code == null || Code.Length < 24)
                Code = new string[24];
            for (int i = 0; i < 24; i++)
                Code[i] = string.Empty;
        }

        private static void FillAndNormalizeCodes(List<string> buffer, bool checkBang)
        {
            ClearCodes();
            for (int i = 0; i < 24; i++)
                Code[i] = i < buffer.Count ? buffer[i] : string.Empty;

            int maxPasses = 24 * 64;
            for (int pass = 0; pass < maxPasses; pass++)
            {
                bool isDone = true;
                for (int i = 0; i < 24; i++)
                {
                    if (string.IsNullOrEmpty(Code[i])) break;
                    char first = Code[i][0];
                    if (first == '/' || (checkBang && first == '!'))
                    {
                        if (i == 0)
                            return; // Cannot shift left past slot 0.

                        isDone = false;
                        for (int j = i; j < 24; j++)
                        {
                            int k = j - 1;
                            if (k < 0 || string.IsNullOrEmpty(Code[j]) || string.IsNullOrEmpty(Code[k]))
                                break;
                            Code[j] = Code[k][Code[k].Length - 1] + Code[j];
                            Code[k] = Code[k].Substring(0, Code[k].Length - 1);
                        }
                    }
                }
                if (isDone) return;
            }
        }

        public static void GetCodes()
        {
            if (Category == null || Category.Length < 3
                || string.IsNullOrEmpty(Category[0])
                || string.IsNullOrEmpty(Category[1])
                || string.IsNullOrEmpty(Category[2]))
            {
                ClearCodes();
                return;
            }

            string path = GetCurrentPath(2);
            if (!File.Exists(path))
            {
                ClearCodes();
                return;
            }

            List<string> buffer = new List<string>();
            string[] lines = File.ReadAllLines(path);
            bool isFound = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line))
                {
                    if (isFound) break;
                    continue;
                }

                int index;
                if ((index = line.IndexOf("\"Code", StringComparison.Ordinal)) == -1
                    && (index = line.IndexOf("\"저장코드", StringComparison.Ordinal)) == -1)
                {
                    if (isFound) break;
                    continue;
                }

                isFound = true;
                index += 8;
                int lastIdx = line.LastIndexOf(" \" )", StringComparison.Ordinal);
                if (lastIdx > index)
                    buffer.Add(line.Substring(index, lastIdx - index).Trim());
            }

            FillAndNormalizeCodes(buffer, checkBang: true);
        }

        public static void GetCodes2()
        {
            if (Category == null || Category.Length < 3
                || string.IsNullOrEmpty(Category[0])
                || string.IsNullOrEmpty(Category[1])
                || string.IsNullOrEmpty(Category[2]))
            {
                ClearCodes();
                return;
            }

            string path = GetCurrentPath(2);
            if (!File.Exists(path))
            {
                ClearCodes();
                return;
            }

            List<string> buffer = new List<string>();
            string[] lines = File.ReadAllLines(path);
            bool isFound = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line))
                {
                    if (isFound) break;
                    continue;
                }

                int index = line.IndexOf("\"로드 코드", StringComparison.Ordinal);
                if (index == -1)
                {
                    if (isFound) break;
                    continue;
                }

                isFound = true;
                index += 10;
                int lastIdx = line.LastIndexOf("\" )", StringComparison.Ordinal);
                if (lastIdx > index)
                    buffer.Add(line.Substring(index, lastIdx - index).Trim());
            }

            FillAndNormalizeCodes(buffer, checkBang: false);
        }

        public static void GetCodes3()
        {
            if (Category == null || Category.Length < 3
                || string.IsNullOrEmpty(Category[0])
                || string.IsNullOrEmpty(Category[1])
                || string.IsNullOrEmpty(Category[2]))
            {
                ClearCodes();
                return;
            }

            string path = GetCurrentPath(2);
            if (!File.Exists(path))
            {
                ClearCodes();
                return;
            }

            List<string> buffer = new List<string>();
            string[] lines = File.ReadAllLines(path);
            bool isFound = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line))
                {
                    if (isFound) break;
                    continue;
                }

                int index = line.IndexOf("\"-", StringComparison.Ordinal);
                if (index == -1)
                {
                    if (isFound) break;
                    continue;
                }

                isFound = true;
                index += 1;
                int lastIdx = line.LastIndexOf("\" )", StringComparison.Ordinal);
                if (lastIdx > index)
                    buffer.Add(line.Substring(index, lastIdx - index).Trim());
            }

            FillAndNormalizeCodes(buffer, checkBang: false);
        }

        public static async Task<string[]> GetLines(string path)
        {
            if (string.IsNullOrEmpty(path) || !string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
                return null;
            try
            {
                await Task.Delay(1000).ConfigureAwait(false);
                return File.ReadAllLines(path);
            }
            catch
            {
                await Task.Delay(1000).ConfigureAwait(false);
                return File.ReadAllLines(path);
            }
        }

        public static bool IsGrabitiSaveText(string[] lines)
        {
            if (lines == null || lines.Length == 0) return false;
            try
            {
                bool isFound = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line))
                    {
                        if (isFound) break;
                        continue;
                    }

                    int index;
                    if ((index = line.IndexOf("\"Code", StringComparison.Ordinal)) == -1
                        && (index = line.IndexOf("\"저장코드", StringComparison.Ordinal)) == -1)
                    {
                        if (isFound) break;
                        continue;
                    }

                    index += 8;
                    int lastIdx = line.LastIndexOf(" \" )", StringComparison.Ordinal);
                    if (lastIdx > index)
                    {
                        isFound = true;
                    }
                    else
                    {
                        return false;
                    }
                }
                return isFound;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsTwrSaveText(string[] lines)
        {
            if (lines == null || lines.Length == 0) return false;
            try
            {
                bool isFound = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line))
                    {
                        if (isFound) break;
                        continue;
                    }

                    int index = line.IndexOf("\"로드 코드", StringComparison.Ordinal);
                    if (index == -1)
                    {
                        if (isFound) break;
                        continue;
                    }

                    index += 10;
                    int lastIdx = line.LastIndexOf("\" )", StringComparison.Ordinal);
                    if (lastIdx > index)
                    {
                        isFound = true;
                    }
                    else
                    {
                        return false;
                    }
                }
                return isFound;
            }
            catch
            {
                return false;
            }
        }

        public static string GetStringFromServer(string URL)
        {
            using (WebClient client = new WebClient())
            {
                client.Headers.Add(HttpRequestHeader.UserAgent, "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                try
                {
                    using (Stream stream = client.OpenRead(URL))
                    using (StreamReader sReader = new StreamReader(stream))
                        return sReader.ReadToEnd();
                }
                catch
                {
                    return null;
                }
            }
        }

        public static byte[] GetDataFromServer(string URL)
        {
            using (WebClient client = new WebClient())
            {
                client.Headers.Add(HttpRequestHeader.UserAgent, "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                try
                {
                    return client.DownloadData(URL);
                }
                catch
                {
                    return null;
                }
            }
        }

        public static async Task<byte[]> ReadFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return Array.Empty<byte>();

            int[] retryDelaysMs = { 0, 100, 250 };
            for (int attempt = 0; attempt < retryDelaysMs.Length; attempt++)
            {
                if (retryDelaysMs[attempt] > 0)
                    await Task.Delay(retryDelaysMs[attempt]).ConfigureAwait(false);

                try
                {
                    using (FileStream stream = new FileStream(
                        path,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite,
                        65536,
                        FileOptions.Asynchronous | FileOptions.SequentialScan))
                    {
                        long len64 = stream.Length;
                        if (len64 <= 0) return Array.Empty<byte>();
                        if (len64 > int.MaxValue) return Array.Empty<byte>();

                        int totalLen = (int)len64;
                        byte[] data = new byte[totalLen];
                        int offset = 0;
                        while (offset < totalLen)
                        {
                            int read = await stream.ReadAsync(data, offset, totalLen - offset).ConfigureAwait(false);
                            if (read <= 0) break;
                            offset += read;
                        }

                        if (offset == totalLen)
                            return data;

                        byte[] trimmed = new byte[offset];
                        if (offset > 0)
                            Buffer.BlockCopy(data, 0, trimmed, 0, offset);
                        return trimmed;
                    }
                }
                catch (IOException)
                {
                    // Retry with short backoff for transient locks.
                }
                catch
                {
                    return Array.Empty<byte>();
                }
            }

            return Array.Empty<byte>();
        }

        public static string ConvertSize(double Size)
        {
            bool reversed = false;
            string result;
            if (Size < 0)
            {
                reversed = true;
                Size *= -1;
            }
            if (Size >= 1000000) result = $"{Math.Round(Size / 1048576.0, 1)} MB";
            else if (Size >= 1000) result = $"{Math.Round(Size / 1024.0, 1)} KB";
            else result = $"{Math.Round(Size)} bytes";

            if (reversed) result = '-' + result;

            return result;
        }

        public static string ConvertTick(long Tick)
        {
            StringBuilder TimeText = new StringBuilder();
            long resultTick = Tick;
            bool isFirst = true;
            for (int i = 0; i < 4; i++)
            {
                long t = 1000;
                switch (i)
                {
                    case 0:
                        t = 86400000;
                        break;
                    case 1:
                        t = 3600000;
                        break;
                    case 2:
                        t = 60000;
                        break;
                }
                if (Tick >= t)
                {
                    long temp = resultTick / t;
                    TimeText.AppendFormat("{0}{1}{2}", (temp < 10 && !isFirst) ? "0" : string.Empty, temp, i != 3 ? ":" : string.Empty);
                    resultTick %= t;
                    isFirst = false;
                }
            }
            return TimeText.ToString();
        }

        public static bool IsFileLocked(string filePath)
        {
            try
            {
                using (File.Open(filePath, FileMode.Open)) { }
                return false;
            }
            catch (IOException e)
            {
                int errorCode = System.Runtime.InteropServices.Marshal.GetHRForException(e) & ((1 << 16) - 1);
                return errorCode == 32 || errorCode == 33;
            }
        }

        public static string GetDirectorySafeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            return name.Replace('\\', ' ').Replace('/', ' ').Replace(':', ' ').Replace('*', ' ').Replace('?', ' ').Replace('\"', ' ').Replace('<', ' ').Replace('>', ' ').Replace('|', ' ');
        }

        public static bool ScanCheatScriptBytes(byte[] scriptBytes)
        {
            return CheatAutomaton.ContainsAny(scriptBytes);
        }

        public static bool IsCheatMap(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;

            byte[] scriptBytes = MpqAccessCoordinator.ExtractFirstExisting(path, @"scripts\war3map.j", "war3map.j");
            if (scriptBytes == null || scriptBytes.Length == 0)
                return false;

            return ScanCheatScriptBytes(scriptBytes);
        }
    }
}
