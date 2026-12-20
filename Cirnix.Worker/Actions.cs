using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

using Cirnix.Global;
using Cirnix.Global.ServerStatus;
using Cirnix.KeyHook;
using Cirnix.Memory;

using static Cirnix.Global.Globals;
using static Cirnix.Global.Hotkey;
using static Cirnix.Global.TgaReader;
using static Cirnix.Memory.Component;
using static Cirnix.Memory.ControlDelay;
using static Cirnix.Memory.GameDll;
using static Cirnix.Memory.Message;
using static Cirnix.Memory.States;
using static Cirnix.Worker.Actions;

namespace Cirnix.Worker
{
    public static class InitFunction
    {
        private static string _pendingHotkeyConflictMessage;
        private static readonly object ConflictLock = new object();

        public static string PendingHotkeyConflictMessage
        {
            get
            {
                lock (ConflictLock) return _pendingHotkeyConflictMessage;
            }
            internal set
            {
                lock (ConflictLock) _pendingHotkeyConflictMessage = value;
            }
        }

        public static string ConsumePendingHotkeyConflictMessage()
        {
            lock (ConflictLock)
            {
                string msg = _pendingHotkeyConflictMessage;
                _pendingHotkeyConflictMessage = null;
                return msg;
            }
        }

        public static void Init()
        {
            InitHotkey();
            InitCommand();

            MemoryOptimizeChecker = new HangWatchdog(() => new TimeSpan(0, Settings.MemoryOptimizeCoolDown, 0));
            MemoryOptimizeChecker.Condition = () => Settings.IsMemoryOptimize;
            MemoryOptimizeChecker.Actions += async () => await CProcess.TrimProcessMemory(true);
        }

        /// <summary>
        /// Unified 6-stage hotkey startup pipeline (invoked strictly BEFORE KeyboardHooker.HookStart()):
        /// 1. Ensure legacy block keys are migrated.
        /// 2. Reset table and register SmartKey, KeyRemapping, ChatHotkey, and AutoMouse.
        /// 3. Apply independent ESC / Space blocks without overwriting existing user hotkeys.
        /// 4. Record any startup conflict notice.
        /// 5. Atomically publish the immutable HotkeyEntry[256] snapshot.
        /// 6. Caller invokes KeyboardHooker.HookStart().
        /// </summary>
        internal static void InitHotkey()
        {
            // Stage 1: Ensure legacy block key migration has completed.
            Settings.MigrateLegacyBlockKeys();

            if (hotkeyList == null)
                return;

            List<string> conflicts = new List<string>();
            hotkeyList.ClearAll();

            // Stage 2a: SmartKey bindings.
            SmartKey sKey = (SmartKey)Settings.SmartKeyFlag;
            Keys[] smartKeyList =
            {
                Keys.Q, Keys.W, Keys.E, Keys.R, Keys.T,
                Keys.A, Keys.D, Keys.F, Keys.G,
                Keys.Z, Keys.X, Keys.C, Keys.V
            };

            KeyRemapSlot[] remapSlots = GetKeyRemapSlots();
            foreach (Keys key in smartKeyList)
            {
                if (!sKey.HasFlag(ConvertToSmartKey(key)))
                    continue;

                Keys target = key;
                if (Settings.IsKeyRemapped && TryGetRemapTarget(remapSlots, key, out Keys mappedTarget))
                    target = mappedTarget;

                hotkeyList.Register(key, SmartKeyFunc, target, false, true, HotkeyOwner.SmartKey);
            }

            // Stage 2b: KeyRemapping bindings (when enabled).
            if (Settings.IsKeyRemapped)
            {
                for (int i = 0; i < remapSlots.Length; i++)
                {
                    Keys source = remapSlots[i].Source;
                    if (source == Keys.None) continue;

                    if (hotkeyList.TryGetOwner(source, out HotkeyOwner existing))
                    {
                        if (existing != HotkeyOwner.SmartKey && existing != HotkeyOwner.KeyRemap)
                            conflicts.Add(Locale.T("Worker.Hotkey.Conflict") + $" ({GetHotkeyString(source)})");
                        continue;
                    }

                    hotkeyList.Register(source, KeyRemapping, remapSlots[i].Target, false, true, HotkeyOwner.KeyRemap);
                }
            }

            // Stage 2c: ChatHotkey bindings (loaded strictly before HookStart).
            MainWorker.EnsureChatHotkeyListLoaded();
            MainWorker.chatHotkeyList?.RegisterConfiguredHotkeys(conflicts);

            // Stage 2d: AutoMouse bindings.
            AutoMouse.RegisterConfiguredHotkeys(conflicts);

            // Stage 3: Independent BlockKey settings (preserve existing user hotkeys on conflict).
            ApplyStartupBlockKey(Keys.Escape, Settings.IsBlockEsc, conflicts);
            ApplyStartupBlockKey(Keys.Space, Settings.IsBlockSpace, conflicts);

            // Stage 4: Record any conflict message for UI notification.
            PendingHotkeyConflictMessage = conflicts.Count > 0
                ? string.Join(Environment.NewLine, conflicts)
                : null;

            // Stage 5: Publish final immutable dispatch table snapshot.
            hotkeyList.RebuildSnapshot();
        }

        private static void ApplyStartupBlockKey(Keys key, bool enabled, List<string> conflicts)
        {
            if (!enabled)
                return;

            if (!hotkeyList.SetBlockedKey(key, true, out HotkeyOwner conflictOwner) && conflictOwner != HotkeyOwner.None)
            {
                // Preserve the existing user hotkey and pause the conflicting block.
                conflicts.Add(Locale.T("Option.Macro.BlockConflictMsg", GetHotkeyString(key)));
            }
        }

        internal static void InitCommand()
        {
            commandList.RegisterAsync("lc", "ㅣㅊ", LoadCodeAsync);
            commandList.RegisterAsync("tlc", "싳", LoadCode2Async);
            commandList.RegisterAsync("olc", "ㅐㅣㅊ", LoadCode3Async);
            commandList.Register("dr", "ㅇㄱ", SetGameDelay);
            commandList.Register("ss", "ㄴㄴ", SetStartSpeed);
            commandList.Register("hp", "ㅗㅔ", SetHPView);
            commandList.Register("dice", "주사위", RollDice);
            commandList.Register("rg", "ㄱㅎ", ExecuteRG);
            commandList.RegisterAsync("save", string.Empty, RpgSaveAsync, CommandTag.Chat);
            commandList.Register("cam", "시야", CamDistance);
            commandList.Register("camx", "ㅊ믙", CamAngleX);
            commandList.Register("camy", "ㅊ므ㅛ", CamAngleY);
            commandList.RegisterAsync("mo", "ㅡㅐ", MemoryOptimizeAsync);
            commandList.Register("exit", "종료", ProgramExit);
            commandList.RegisterAsync("cmd", "층", LoadCommandsAsync);
            commandList.Register("set", "ㄴㄷㅅ", SetSave);
            commandList.Register("chk", "체크", CheatCheck);
            commandList.Register("map", "맵", ShowMapPath);
            commandList.Register("mset", "ㅡㄴㄷㅅ", SetMap);
            commandList.Register("kr", "키리맵핑", ToggleKeyRemapping);
            commandList.RegisterAsync("rs", "ㄱㄴ", SearchRoomListRoomAsync);
            commandList.RegisterAsync("ms", "ㅡㄴ", SearchRoomListMapAsync);
            commandList.RegisterAsync("rework", "ㄱㄷ재가", ReworkAsync);
            commandList.RegisterAsync("j", "ㅓ", RoomJoinAsync);
            commandList.RegisterAsync("c", "ㅊ", RoomCreateAsync);
            commandList.RegisterAsync("dbg", "윻", KeyDebugAsync);
            commandList.Register("wa", "ㅈㅁ", BanlistCheck);
            commandList.Register("va", "ㅍㅁ", IpAddrMaching);
            commandList.Register("max", "ㅡㅁㅌ", MaxRoomFunc);
            commandList.Register("min", "ㅡㅑㅜ", MinRoomFunc);
            commandList.Register("as", "ㅁㄴ", AutoStartFunc);
        }
    }

    internal static class Actions
    {
        internal readonly struct KeyRemapSlot
        {
            public readonly Keys Source;
            public readonly Keys Target;

            public KeyRemapSlot(Keys source, Keys target)
            {
                Source = source;
                Target = target;
            }
        }

        private const string MapFolderMarker = @"\Warcraft III\Maps\";
        private const int ReplayDebounceMs = 1500;

        private static readonly object SaveStateLock = new object();
        private static readonly object DiceLock = new object();
        private static readonly Random DiceRng = new Random();
        private static readonly TimeSpan RoomSearchMaxAge = TimeSpan.FromSeconds(5);

        private static string name = string.Empty;
        private static bool IsSaved = false;
        private static bool IsTime = false;
        private static bool WaitGameStart = false;
        private static bool WaitLobby = false;
        private static bool InitializedWarcraft = false;
        private static int _replayHandling;
        private static long _lastReplayTick;
        private static int _statusCheckActive;

        internal static HangWatchdog MemoryOptimizeChecker;

        internal static KeyRemapSlot[] GetKeyRemapSlots()
        {
            return new[]
            {
                new KeyRemapSlot((Keys)Settings.KeyMap7, Keys.NumPad7),
                new KeyRemapSlot((Keys)Settings.KeyMap8, Keys.NumPad8),
                new KeyRemapSlot((Keys)Settings.KeyMap4, Keys.NumPad4),
                new KeyRemapSlot((Keys)Settings.KeyMap5, Keys.NumPad5),
                new KeyRemapSlot((Keys)Settings.KeyMap1, Keys.NumPad1),
                new KeyRemapSlot((Keys)Settings.KeyMap2, Keys.NumPad2)
            };
        }

        internal static bool TryGetRemapTarget(KeyRemapSlot[] slots, Keys source, out Keys target)
        {
            target = Keys.None;
            if (source == Keys.None || slots == null) return false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Source == source)
                {
                    target = slots[i].Target;
                    return true;
                }
            }
            return false;
        }

        internal static string GetDisplayMapSubPath(string mapPath)
        {
            if (string.IsNullOrEmpty(mapPath)) return string.Empty;
            int idx = mapPath.IndexOf(MapFolderMarker, StringComparison.OrdinalIgnoreCase);
            return idx >= 0 ? mapPath.Substring(idx + 14) : mapPath;
        }

        internal static string GetSafeFullArgs(string[] args, bool isLower = false)
        {
            if (args == null) return string.Empty;
            StringBuilder arg = new StringBuilder();
            for (int i = 1; i < args.Length; i++)
            {
                arg.Append(GetDirectorySafeName(args[i]));
                if (i + 1 != args.Length) arg.Append(" ");
            }
            return isLower ? arg.ToString().ToLower() : arg.ToString();
        }

        internal static string GetFullArgs(string[] args, bool isLower = false)
        {
            if (args == null) return string.Empty;
            StringBuilder arg = new StringBuilder();
            for (int i = 1; i < args.Length; i++)
            {
                arg.Append(args[i]);
                if (i + 1 != args.Length) arg.Append(" ");
            }
            return isLower ? arg.ToString().ToLower() : arg.ToString();
        }

        internal static string GetSafeMixArgs(string[] args, int start, int end = -1, bool isLower = false)
        {
            if (args == null) return string.Empty;
            StringBuilder arg = new StringBuilder();
            if (end == -1) end = args.Length;
            for (int i = start; i < end; i++)
            {
                arg.Append(GetDirectorySafeName(args[i]));
                if (i + 1 != end) arg.Append(" ");
            }
            return isLower ? arg.ToString().ToLower() : arg.ToString();
        }

        internal static string GetMixArgs(string[] args, int start, int end = -1, bool isLower = false)
        {
            if (args == null) return string.Empty;
            StringBuilder arg = new StringBuilder();
            if (end == -1) end = args.Length;
            for (int i = start; i < end; i++)
            {
                arg.Append(args[i]);
                if (i + 1 != end) arg.Append(" ");
            }
            return isLower ? arg.ToString().ToLower() : arg.ToString();
        }

        private static async Task<bool> WaitForFileReadyAsync(string path, int maxAttempts, int delayMs)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        if (fs.Length > 0)
                            return true;
                    }
                }
                catch (IOException)
                {
                    // File is still being written or locked by WC3.
                }
                catch
                {
                    return false;
                }

                if (attempt + 1 < maxAttempts)
                    await Task.Delay(delayMs).ConfigureAwait(false);
            }
            return false;
        }

        private static async Task SaveFileMover(string path)
        {
            string destDir = GetCurrentPath(1);
            if (!Directory.Exists(destDir))
                Directory.CreateDirectory(destDir);

            string targetName;
            lock (SaveStateLock)
            {
                if (string.IsNullOrEmpty(name))
                {
                    IsTime = true;
                    name = GetFileTime(path);
                }
                targetName = name;
            }

            string fileName = $"{destDir}\\{targetName}.txt";
            await WaitForFileReadyAsync(path, 8, 250).ConfigureAwait(false);
            if (File.Exists(fileName))
                File.Delete(fileName);

            try
            {
                File.Move(path, fileName);
            }
            catch
            {
                await Task.Delay(1000).ConfigureAwait(false);
                if (File.Exists(fileName))
                    File.Delete(fileName);
                File.Move(path, fileName);
            }
        }

        internal static async void SaveFileWatcher_Created(object sender, FileSystemEventArgs e)
        {
            try
            {
                bool saved;
                lock (SaveStateLock) saved = IsSaved;
                if (!saved || string.IsNullOrEmpty(e?.FullPath)) return;

                string currentMapPath = GetCurrentPath(0);
                if (!string.IsNullOrEmpty(currentMapPath)
                    && e.FullPath.IndexOf(currentMapPath, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    MainWorker.SetSaveWatcherActive(false);
                    await SaveFileMover(e.FullPath).ConfigureAwait(false);
                    Category[2] = Path.GetFileName(GetLastest(GetCurrentPath(1)));
                    SendMsg(true, Locale.T("Worker.Save.Saved", Category[1], Category[2]));
                    ListUpdate?.Invoke(2);
                    return;
                }

                if (!Settings.IsGrabitiSaveAutoAdd) return;
                bool isExist = false;
                string oldName = string.Empty;
                foreach (SavePath item in saveFilePath)
                {
                    if (!string.IsNullOrEmpty(item.path)
                        && e.FullPath.IndexOf(item.path, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        isExist = true;
                        oldName = item.nameEN;
                        break;
                    }
                }

                MainWorker.SetSaveWatcherActive(false);
                if (isExist)
                {
                    Category[0] = oldName;
                    string defaultCategory = ResolveDefaultCategoryForCurrentMap();
                    Category[1] = defaultCategory;
                    SendMsg(true, Locale.T("Worker.Save.DetectedUnspecified", SaveCategoryResolver.GetDisplayName(defaultCategory)));
                    await SaveFileMover(e.FullPath).ConfigureAwait(false);
                    ListUpdate?.Invoke(2);
                    return;
                }

                string[] lines = await GetLines(e.FullPath).ConfigureAwait(false);
                if (IsGrabitiSaveText(lines) || IsTwrSaveText(lines))
                {
                    string dirName = Path.GetDirectoryName(e.FullPath);
                    if (!string.IsNullOrEmpty(dirName) && dirName.Length >= DocumentPath.Length)
                    {
                        SendMsg(true, Locale.T("Worker.Save.AutoAdded"));
                        string relPath = $"\\{dirName.Substring(DocumentPath.Length)}";
                        string mapName = relPath.Substring(relPath.LastIndexOf('\\') + 1);
                        saveFilePath.AddPath(relPath, mapName);
                        Category[0] = mapName;
                        Category[1] = ResolveDefaultCategoryForCurrentMap();
                        await SaveFileMover(e.FullPath).ConfigureAwait(false);
                        ListUpdate?.Invoke(2);
                        return;
                    }
                }

                ListUpdate?.Invoke(0);
            }
            catch (Exception ex)
            {
                LogManager.Write($"SaveFileWatcher_Created error: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static string ResolveDefaultCategoryForCurrentMap()
        {
            string persistedDefault = SaveCategoryResolver.IsDefaultCategoryName(Settings.HeroType)
                ? Settings.HeroType
                : null;
            return SaveCategoryResolver.ResolveDefaultPhysicalCategory(GetCurrentPath(0), persistedDefault);
        }

        internal static void WatcherTimer_Callback(object state)
        {
            MainWorker.SetSaveWatcherActive(false);
        }

        internal static async void ReplayWatcher_Function(object sender, FileSystemEventArgs e)
        {
            // Debounce and serialize concurrent Created + Changed events.
            long nowTick = Environment.TickCount & int.MaxValue;
            long lastTick = Interlocked.Read(ref _lastReplayTick);
            if (lastTick != 0 && unchecked((nowTick - lastTick) & int.MaxValue) < ReplayDebounceMs)
                return;

            if (Interlocked.CompareExchange(ref _replayHandling, 1, 0) != 0)
                return;

            try
            {
                Interlocked.Exchange(ref _lastReplayTick, nowTick);

                if (Settings.IsOptimizeAfterEndGame && await CProcess.TrimProcessMemory().ConfigureAwait(false) && Settings.IsMemoryOptimize)
                    MemoryOptimizeChecker?.Restart();

                if (!Settings.IsAutoReplay)
                {
                    lock (SaveStateLock)
                    {
                        IsTime = IsSaved = false;
                        name = string.Empty;
                    }
                    return;
                }

                await Task.Delay(1000).ConfigureAwait(false);
                if (MainWorker.ReplayWatcher != null)
                    MainWorker.ReplayWatcher.EnableRaisingEvents = false;

                string dir = !string.IsNullOrEmpty(e?.FullPath) ? Path.GetDirectoryName(e.FullPath) : null;
                if (string.IsNullOrEmpty(dir)) return;

                string lastReplay = Path.Combine(dir, "LastReplay.w3g");
                if (!await WaitForFileReadyAsync(lastReplay, 8, 250).ConfigureAwait(false))
                    return;

                FileInfo replayInfo = new FileInfo(lastReplay);
                if (!replayInfo.Exists || replayInfo.Length < 1024)
                    return;

                bool savedFlag;
                bool isTimeFlag;
                string savedName;
                lock (SaveStateLock)
                {
                    savedFlag = IsSaved;
                    isTimeFlag = IsTime;
                    savedName = name;
                    if (savedFlag)
                    {
                        IsSaved = false;
                        IsTime = false;
                        name = string.Empty;
                    }
                }

                if (savedFlag)
                {
                    string currentCategory = $"{DocumentPath}\\Replay\\{Category[0]}\\{Category[1]}";
                    if (!Directory.Exists(currentCategory))
                        Directory.CreateDirectory(currentCategory);
                    string fileName = $"{currentCategory}\\{(isTimeFlag ? string.Empty : "_")}{savedName}.w3g";
                    if (File.Exists(fileName)) File.Delete(fileName);
                    File.Move(lastReplay, fileName);
                }
                else if (Settings.NoSavedReplaySave)
                {
                    string noSavedDir = $"{DocumentPath}\\Replay\\NoSavedReplay";
                    if (!Directory.Exists(noSavedDir))
                        Directory.CreateDirectory(noSavedDir);
                    string fileName = $"{noSavedDir}\\{GetFileTime(lastReplay)}.w3g";
                    if (File.Exists(fileName)) File.Delete(fileName);
                    File.Move(lastReplay, fileName);
                }
            }
            catch (Exception ex)
            {
                LogManager.Write($"ReplayWatcher_Function error: {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                if (MainWorker.ReplayWatcher != null)
                    MainWorker.ReplayWatcher.EnableRaisingEvents = Settings.IsAutoReplay;
                Volatile.Write(ref _replayHandling, 0);
            }
        }

        internal static async void ScreenShotWatcher_Created(object sender, FileSystemEventArgs e)
        {
            if (string.IsNullOrEmpty(e?.FullPath) || !Path.HasExtension(e.FullPath))
                return;

            try
            {
                if (!await WaitForFileReadyAsync(e.FullPath, 10, 200).ConfigureAwait(false))
                    return;

                byte[] data = await ReadFile(e.FullPath).ConfigureAwait(false);
                if (data == null || data.Length == 0)
                    return;

                string dir = Path.GetDirectoryName(e.FullPath);
                if (string.IsNullOrEmpty(dir)) return;

                string outputBase = Path.Combine(dir, Path.GetFileNameWithoutExtension(e.FullPath));
                bool saved;
                try
                {
                    saved = SaveTo(data, outputBase, Settings.ConvertExtention);
                }
                catch (Exception ex)
                {
                    LogManager.Write($"ScreenShotWatcher SaveTo error: {ex.GetType().Name}: {ex.Message}");
                    saved = false;
                }

                // Delete original .tga ONLY when conversion succeeded.
                if (saved && Settings.IsOriginalRemove)
                {
                    try { File.Delete(e.FullPath); }
                    catch (Exception ex)
                    {
                        LogManager.Write($"ScreenShotWatcher delete error: {ex.GetType().Name}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.Write($"ScreenShotWatcher_Created error: {ex.GetType().Name}: {ex.Message}");
            }
        }

        internal static async void MapFileWatcher_Created(object sender, FileSystemEventArgs e)
        {
            if (string.IsNullOrEmpty(e?.FullPath))
                return;

            try
            {
                // Wait for map download/copy to release file handle before reading MPQ.
                if (!await WaitForFileReadyAsync(e.FullPath, 15, 500).ConfigureAwait(false))
                    return;

                SendMsg(true, Locale.T("Worker.Cheat.CheckingFile", Path.GetFileName(e.FullPath)));
                bool isCheat = IsCheatMap(e.FullPath);
                SendMsg(true, Locale.T(isCheat ? "Worker.Cheat.ResultTrue" : "Worker.Cheat.ResultFalse"));
            }
            catch (Exception ex)
            {
                LogManager.Write($"MapFileWatcher_Created error: {ex.GetType().Name}: {ex.Message}");
                SendMsg(true, Locale.T("Worker.Cheat.Error"));
            }
            finally
            {
                if (MainWorker.MapFileWatcher != null)
                    MainWorker.MapFileWatcher.EnableRaisingEvents = false;
            }
        }

        internal static Task LoadCodeAsync(string[] args) => LoadCodeCoreAsync(args, 0);
        internal static Task LoadCode2Async(string[] args) => LoadCodeCoreAsync(args, 1);
        internal static Task LoadCode3Async(string[] args) => LoadCodeCoreAsync(args, 2);

        private static async Task LoadCodeCoreAsync(string[] args, int mode)
        {
            if (args?.Length > 1 && !string.IsNullOrEmpty(args[1]))
            {
                string saveName = GetSafeFullArgs(args);
                string path = $"{GetCurrentPath(0)}\\{saveName}";
                if (mode > 0)
                    SendMsg(false, new[] { path });

                if (!Directory.Exists(path))
                {
                    SendMsg(true, Locale.T("Worker.Save.NotExist", saveName));
                    return;
                }

                Settings.HeroType = Category[1] = saveName;
                Category[2] = Path.GetFileName(GetLastest(GetCurrentPath(1)));
                ListUpdate?.Invoke(2);
            }

            try
            {
                if (mode == 0) GetCodes();
                else if (mode == 1) GetCodes2();
                else GetCodes3();
            }
            catch
            {
                SendMsg(true, Locale.T("Worker.Save.ReadError"));
                return;
            }

            if (string.IsNullOrEmpty(Code[0]))
            {
                SendMsg(true, Locale.T("Worker.Save.ReadError"));
                return;
            }

            SendMsg(true, Locale.T("Worker.Save.Loading", Category[1], Category[2]));
            if (mode == 0) SendMsg(false, "-load");

            int maxChunk = mode == 0 ? 127 : 130;
            for (int i = 0; i < 24; i++)
            {
                if (string.IsNullOrEmpty(Code[i])) break;
                int len = Code[i].Length >= maxChunk ? maxChunk : Code[i].Length;
                SendMsg(false, new[] { Code[i].Substring(0, len) }, Settings.GlobalDelay);
            }

            await Task.Delay(500).ConfigureAwait(false);
            await TypeCommandsAsync().ConfigureAwait(false);
        }

        internal static async Task LoadCommandsAsync(string[] args)
        {
            if (args?.Length > 1 && int.TryParse(args[1], out int presetIndex))
                await TypeCommandsAsync(presetIndex).ConfigureAwait(false);
            else
                SendMsg(true, Locale.T("Worker.Preset.NeedIndex"));
        }

        private static async Task TypeCommandsAsync(int index = -1)
        {
            string command;
            switch (index)
            {
                case -1:
                    switch (Settings.SelectedCommand)
                    {
                        case 1: command = Settings.CommandPreset1; break;
                        case 2: command = Settings.CommandPreset2; break;
                        case 3: command = Settings.CommandPreset3; break;
                        default: return;
                    }
                    break;
                case 1: command = Settings.CommandPreset1; break;
                case 2: command = Settings.CommandPreset2; break;
                case 3: command = Settings.CommandPreset3; break;
                default:
                    SendMsg(true, Locale.T("Worker.Preset.NotExist"));
                    return;
            }

            if (string.IsNullOrWhiteSpace(command))
            {
                if (index != -1)
                    SendMsg(true, Locale.T("Worker.Preset.Empty", index));
                return;
            }

            int globalDelay = Settings.GlobalDelay + 100;
            bool useTitle = false;
            bool silent = false;
            List<string> list = new List<string>(command.Replace("\r", string.Empty).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));

            while (list.Count != 0)
            {
                string item = list[0];
                if (item.Length == 0 || item[0] != '#') break;
                string[] str = item.Substring(1).Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (str.Length == 0) break;
                if (string.Equals(str[0], "silent", StringComparison.OrdinalIgnoreCase))
                {
                    silent = true;
                    list.RemoveAt(0);
                    continue;
                }
                break;
            }

            if (index != -1 && !silent)
                SendMsg(true, Locale.T("Worker.Preset.Typed", index));

            for (int line = 0; line < list.Count; line++)
            {
                string item = list[line];
                if (item.Length == 0) continue;

                switch (item[0])
                {
                    case '#':
                        {
                            string[] str = item.Substring(1).Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                            if (str.Length < 2) break;
                            switch (str[0].ToLowerInvariant())
                            {
                                case "delay":
                                    if (int.TryParse(str[1], out int delay) && delay >= 0)
                                    {
                                        if (delay > 0)
                                            await Task.Delay(delay).ConfigureAwait(false);
                                    }
                                    break;
                                case "globaldelay":
                                    if (int.TryParse(str[1], out int gDelay) && gDelay >= 0)
                                        globalDelay = gDelay;
                                    break;
                                case "title":
                                    switch (str[1].ToLowerInvariant())
                                    {
                                        case "on":
                                        case "true":
                                            useTitle = true;
                                            break;
                                        case "off":
                                        case "false":
                                            useTitle = false;
                                            break;
                                    }
                                    break;
                            }
                            break;
                        }
                    case '%':
                        break;
                    default:
                        if (globalDelay > 0)
                            await Task.Delay(globalDelay).ConfigureAwait(false);
                        SendInstantMsg(useTitle, item);
                        break;
                }
            }
        }

        internal static void SetSave(string[] args)
        {
            string saveName = GetSafeFullArgs(args);
            if (string.IsNullOrEmpty(saveName))
            {
                string rootPath = GetCurrentPath(0);
                if (string.IsNullOrEmpty(rootPath) || !Directory.Exists(rootPath))
                    return;

                List<string> list = new List<string>();
                StringBuilder builder = new StringBuilder();
                bool isFirst = true;
                foreach (DirectoryInfo item in new DirectoryInfo(rootPath).GetDirectories())
                {
                    if (isFirst)
                    {
                        builder.Append($"\x1{Theme.MsgTitleColor}{Theme.MsgTitle} {Theme.MsgColor}{Locale.T("Worker.Save.CategoryListPrefix")}");
                        isFirst = false;
                    }
                    else
                    {
                        if (builder.Length == 0)
                            builder.Append($"\x1{Theme.MsgColor}");
                        builder.Append(", ");
                    }
                    builder.Append(item.Name);
                    string buffer = builder.ToString();
                    if (Encoding.UTF8.GetByteCount(buffer) >= 80)
                    {
                        list.Add(buffer);
                        builder.Clear();
                    }
                }
                if (builder.Length > 0) list.Add(builder.ToString());
                SendMsg(false, list.ToArray());
            }
            else
            {
                string path = $"{GetCurrentPath(0)}\\{saveName}";
                if (Directory.Exists(path))
                    SendMsg(true, Locale.T("Worker.Save.UseCategory", saveName));
                else
                {
                    SendMsg(true, Locale.T("Worker.Save.CreateCategory", saveName));
                    Directory.CreateDirectory(path);
                }
                Settings.HeroType = Category[1] = saveName;
                ListUpdate?.Invoke(2);
            }
        }

        internal static void SetMap(string[] args)
        {
            string saveName = GetSafeFullArgs(args);
            if (string.IsNullOrEmpty(saveName))
            {
                SendMsg(true, Locale.T("Worker.Save.SimilarNotFound", string.Empty));
                return;
            }

            foreach (SavePath item in saveFilePath)
            {
                bool matchEn = !string.IsNullOrEmpty(item.nameEN)
                    && item.nameEN.IndexOf(saveName, StringComparison.OrdinalIgnoreCase) >= 0;
                bool matchKr = !string.IsNullOrEmpty(item.nameKR)
                    && item.nameKR.IndexOf(saveName, StringComparison.OrdinalIgnoreCase) >= 0;

                if (!matchEn && !matchKr)
                    continue;

                SendMsg(true, Locale.T("Worker.Save.SimilarFound", saveName, item.nameEN));
                Settings.MapType = Category[0] = item.nameEN;
                Settings.HeroType = Category[1] = ResolveDefaultCategoryForCurrentMap();
                ListUpdate?.Invoke(2);
                return;
            }
            SendMsg(true, Locale.T("Worker.Save.SimilarNotFound", saveName));
        }

        internal static void SetGameDelay(string[] args)
        {
            if (!(args?.Length > 1)
                || string.IsNullOrEmpty(args[1])
                || !int.TryParse(args[1], out int delay)
                || delay < 0 || delay > 550)
            {
                SendMsg(true, Locale.T("Worker.Delay.RangeError"));
                return;
            }

            SendMsg(true, Locale.T("Worker.Delay.Changed", IsHostPlayer ? "<Host> " : string.Empty, Settings.GameDelay, args[1]));
            Settings.GameDelay = delay;
            if (IsInGame) GameDelay = Settings.GameDelay;
        }

        internal static void SetStartSpeed(string[] args)
        {
            if (!(args?.Length > 1)
                || string.IsNullOrEmpty(args[1])
                || !int.TryParse(args[1], out int delay)
                || delay < 0 || delay > 6)
            {
                SendMsg(true, Locale.T("Worker.StartSpeed.RangeError"));
                return;
            }

            float startSpeed = Settings.StartSpeed;
            SendMsg(true, Locale.T("Worker.StartSpeed.Changed", startSpeed <= 0.01 ? 0 : startSpeed, args[1]));
            StartDelay = delay == 0 ? 0.01f : Convert.ToSingle(delay);
            Settings.StartSpeed = StartDelay;
        }

        internal static void SetHPView(string[] args)
        {
            bool newValue = !HPView;
            HPView = newValue;
            SendMsg(true, Locale.T(newValue ? "Worker.HpView.Shown" : "Worker.HpView.Hidden"));
        }

        internal static void RollDice(string[] args)
        {
            int diceNumber;
            if (!(args?.Length > 1) || string.IsNullOrEmpty(args[1]))
            {
                diceNumber = 100;
            }
            else if (!int.TryParse(args[1], out diceNumber) || diceNumber < 0 || diceNumber >= int.MaxValue)
            {
                SendMsg(true, Locale.T("Worker.Dice.RangeError"));
                return;
            }

            int rolled;
            lock (DiceLock)
                rolled = DiceRng.Next(diceNumber + 1);

            SendMsg(true, new[] { Locale.T("Worker.Dice.Result", rolled, diceNumber) }, 100, false);
        }

        internal static void ExecuteRG(string[] args)
        {
            if (AutoRG.IsRunning)
            {
                SendMsg(true, Locale.T("Worker.AutoRG.Stopped"));
                AutoRG.CancelAsync();
                return;
            }

            if (args?.Length > 1 && int.TryParse(args[1], out int value) && value > 0)
            {
                SendMsg(true, Locale.T("Worker.AutoRG.StartedCount", value));
                AutoRG.RunWorkerAsync(value);
                return;
            }

            SendMsg(true, Locale.T("Worker.AutoRG.StartedInfinite"));
            AutoRG.RunWorkerAsync(-1);
        }

        internal static async Task RpgSaveAsync(string[] args)
        {
            if (!IsInGame) return;
            lock (SaveStateLock)
            {
                IsSaved = true;
                name = GetSafeFullArgs(args);
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(GetCurrentPath(0));
            }
            catch
            {
                MainWorker.SetSaveWatcherActive(true);
                return;
            }

            if (files.Length == 0)
            {
                MainWorker.SetSaveWatcherActive(true);
                return;
            }

            await SaveFileMover(files[0]).ConfigureAwait(false);
            Category[2] = Path.GetFileName(GetLastest(GetCurrentPath(1)));
            SendMsg(true, Locale.T("Worker.Save.Saved", Category[1], Category[2]));
            ListUpdate?.Invoke(2);
        }

        internal static void CamDistance(string[] args)
        {
            if (!(args?.Length > 1)
                || string.IsNullOrEmpty(args[1])
                || !float.TryParse(args[1], out float value)
                || value > 6000 || value < 0)
            {
                SendMsg(true, Locale.T("Worker.Cam.DistanceError"));
                return;
            }

            SendMsg(true, Locale.T("Worker.Cam.DistanceSet", args[1]));
            Settings.CameraDistance = CameraDistance = value;
            CameraInit();
        }

        internal static void CamAngleX(string[] args)
        {
            if (!(args?.Length > 1)
                || string.IsNullOrEmpty(args[1])
                || !float.TryParse(args[1], out float value)
                || value > 360 || value < 0)
            {
                SendMsg(true, Locale.T("Worker.Cam.AngleXError"));
                return;
            }

            SendMsg(true, Locale.T("Worker.Cam.AngleXSet", args[1]));
            Settings.CameraAngleX = CameraAngleX = value;
            CameraInit();
        }

        internal static void CamAngleY(string[] args)
        {
            if (!(args?.Length > 1)
                || string.IsNullOrEmpty(args[1])
                || !float.TryParse(args[1], out float value)
                || value > 360 || value < 0)
            {
                SendMsg(true, Locale.T("Worker.Cam.AngleYError"));
                return;
            }

            SendMsg(true, Locale.T("Worker.Cam.AngleYSet", args[1]));
            Settings.CameraAngleY = CameraAngleY = value;
            CameraInit();
        }

        internal static void ProgramExit(string[] args)
        {
            Warcraft3Info.Close();
        }

        internal static async Task<bool> ProcessCheck()
        {
            if (GameModule.InitWarcraft3Info() != WarcraftState.OK
                || !GameModule.WarcraftCheck())
            {
                InitializedWarcraft = false;
                if (AutoRG.IsRunning)
                    AutoRG.CancelAsync();
                AutoMouse.CheckOff();
                // Backoff delay is owned exclusively by Commands.RunLoopAsync (no double waiting).
                return true;
            }

            if (!InitializedWarcraft)
            {
                InitializedWarcraft = true;
                await Task.Delay(2000).ConfigureAwait(false);
                Warcraft3Info.Refresh();
                GameModule.GetOffset();
                GameDelay = 50;
                RefreshCooldown = 0.01f;
                lock (SaveStateLock)
                    name = string.Empty;
                StartDelay = Settings.StartSpeed > 0 ? Settings.StartSpeed : 0.01f;
                CameraDistance = Settings.CameraDistance;
                CameraAngleX = Settings.CameraAngleX;
                CameraAngleY = Settings.CameraAngleY;
            }

            if (Settings.IsAutoHp && !HPView)
                HPView = true;

            MemoryOptimizeChecker?.Check();
            _ = StatusCheckAsync();
            return false;
        }

        internal static async Task MemoryOptimizeAsync(string[] args)
        {
            if (Settings.IsMemoryOptimize)
                MemoryOptimizeChecker?.Restart();

            int resultDelay;
            if (!(args?.Length > 1) || string.IsNullOrEmpty(args[1]))
            {
                resultDelay = 5;
                SendMsg(true, Locale.T("Worker.MemOpt.Start"));
            }
            else
            {
                if (!int.TryParse(args[1], out resultDelay))
                    resultDelay = 5;
                if (resultDelay < 0) resultDelay = 0;
                if (resultDelay > 10) resultDelay = 10;

                if (resultDelay > 0)
                    SendMsg(true, Locale.T("Worker.MemOpt.StartDelayed", resultDelay));
            }

            try
            {
                if (await CProcess.TrimProcessMemory(resultDelay).ConfigureAwait(false))
                {
                    long changedMemory = CProcess.MemoryValue[0] - CProcess.MemoryValue[2];
                    if (changedMemory < 0)
                    {
                        SendMsg(true, Locale.T("Worker.MemOpt.Result", ConvertSize(CProcess.MemoryValue[0]), "+", ConvertSize(-changedMemory), ConvertSize(CProcess.MemoryValue[2])));
                    }
                    else
                    {
                        SendMsg(true, Locale.T("Worker.MemOpt.Result", ConvertSize(CProcess.MemoryValue[0]), "-", ConvertSize(changedMemory), ConvertSize(CProcess.MemoryValue[2])));
                    }
                    return;
                }
            }
            catch (Exception ex)
            {
                LogManager.Write($"MemoryOptimize error: {ex.GetType().Name}: {ex.Message}");
            }

            SendMsg(true, Locale.T("Worker.MemOpt.Error"));
        }

        internal static async Task StatusCheckAsync()
        {
            if (Interlocked.CompareExchange(ref _statusCheckActive, 1, 0) != 0)
                return;

            try
            {
                if (WaitGameStart)
                {
                    if (!GetSelectedReceiveStatus()) return;
                    WaitGameStart = false;
                    AutoRG.CancelAsync();
                    if (MainWorker.MapFileWatcher != null)
                        MainWorker.MapFileWatcher.EnableRaisingEvents = false;
                    await Task.Delay(500).ConfigureAwait(false);
                    CameraInit();
                    GameDelay = Settings.GameDelay;
                    if (Settings.IsAutoLoad)
                    {
                        await Task.Delay(3000).ConfigureAwait(false);
                        await LoadCodeSelectAsync().ConfigureAwait(false);
                    }
                }
                else
                {
                    if (!WaitLobby && CurrentMusicState == MusicState.BattleNet)
                    {
                        GameDelay = 50;
                        WaitLobby = true;
                        Warcraft3Info.Refresh();
                    }
                    if (!WaitLobby || GameDelay != 100) return;
                    GameDelay = 550;
                    if (Settings.IsCheatMapCheck && !LoadedFiles.IsLoadedMap(out _) && MainWorker.MapFileWatcher != null)
                        MainWorker.MapFileWatcher.EnableRaisingEvents = true;

                    string lastReplay = $"{DocumentPath}\\Replay\\LastReplay.w3g";
                    if (File.Exists(lastReplay))
                    {
                        try
                        {
                            string cirnixReplay = $"{DocumentPath}\\Replay\\CirnixReplay.w3g";
                            if (File.Exists(cirnixReplay))
                                File.Delete(cirnixReplay);
                            File.Move(lastReplay, cirnixReplay);
                        }
                        catch
                        {
                            // Ignored: antivirus or OS may briefly lock replay file.
                        }
                    }

                    WaitLobby = false;
                    WaitGameStart = true;
                }
            }
            catch (Exception ex)
            {
                LogManager.Write($"StatusCheck error: {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                Volatile.Write(ref _statusCheckActive, 0);
            }
        }

        internal static void CheatCheck(string[] args)
        {
            if (!LoadedFiles.IsLoadedMap(out string mapPath))
            {
                SendMsg(true, Locale.T("Worker.Map.NoMapLoaded"));
                return;
            }

            SendMsg(true, Locale.T("Worker.Cheat.CheckingFile", Path.GetFileName(mapPath)));
            try
            {
                SendMsg(true, Locale.T(IsCheatMap(mapPath) ? "Worker.Cheat.ResultKnownTrue" : "Worker.Cheat.ResultKnownFalse"));
            }
            catch (Exception ex)
            {
                LogManager.Write($"CheatCheck error: {ex.GetType().Name}: {ex.Message}");
                SendMsg(true, Locale.T("Worker.Cheat.Error"));
            }
        }

        internal static void ShowMapPath(string[] args)
        {
            if (!LoadedFiles.IsLoadedMap(out string mapPath))
            {
                SendMsg(true, Locale.T("Worker.Map.NoMapLoaded"));
                return;
            }

            SendMsg(true, Locale.T("Worker.Map.CurrentPath", GetDisplayMapSubPath(mapPath)));
        }

        internal static async Task KeyDebugAsync(string[] args)
        {
            KeyboardHooker.HookEnd();
            await Task.Delay(1).ConfigureAwait(false);
            KeyboardHooker.HookStart();
            SendMsg(true, Locale.T("Worker.Hotkey.Reset"));
        }

        internal static void ToggleKeyRemapping(string[] args)
        {
            if (hotkeyList == null)
                return;

            KeyRemapSlot[] slots = GetKeyRemapSlots();
            if (!Settings.IsKeyRemapped)
            {
                // Check unified conflict table BEFORE mutating any bindings.
                // SmartKey on the same key is preserved and upgraded to the remapped target.
                for (int i = 0; i < slots.Length; i++)
                {
                    Keys source = slots[i].Source;
                    if (source == Keys.None) continue;

                    if (hotkeyList.TryGetOwner(source, out HotkeyOwner owner)
                        && owner != HotkeyOwner.SmartKey
                        && owner != HotkeyOwner.KeyRemap)
                    {
                        SendMsg(true, Locale.T("Worker.Hotkey.Conflict"));
                        return;
                    }
                }

                Settings.IsKeyRemapped = true;
                for (int i = 0; i < slots.Length; i++)
                {
                    Keys source = slots[i].Source;
                    if (source == Keys.None) continue;

                    if (isSmartKey(source))
                        hotkeyList.Register(source, SmartKeyFunc, slots[i].Target, false, true, HotkeyOwner.SmartKey);
                    else
                        hotkeyList.Register(source, KeyRemapping, slots[i].Target, false, true, HotkeyOwner.KeyRemap);
                }

                SendMsg(true, Locale.T("Worker.Hotkey.RemapOn"));
            }
            else
            {
                Settings.IsKeyRemapped = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    Keys source = slots[i].Source;
                    if (source == Keys.None) continue;

                    if (!hotkeyList.TryGetOwner(source, out HotkeyOwner owner))
                        continue;

                    if (owner == HotkeyOwner.SmartKey || isSmartKey(source))
                    {
                        // Preserve SmartKey binding on the unmapped physical key.
                        hotkeyList.Register(source, SmartKeyFunc, source, false, true, HotkeyOwner.SmartKey);
                    }
                    else if (owner == HotkeyOwner.KeyRemap)
                    {
                        hotkeyList.UnRegister(source);
                    }
                }

                SendMsg(true, Locale.T("Worker.Hotkey.RemapOff"));
            }
        }

        internal static Task SearchRoomListRoomAsync(string[] args) => SearchRoomListAsync(args, searchByMap: false);
        internal static Task SearchRoomListMapAsync(string[] args) => SearchRoomListAsync(args, searchByMap: true);

        private static async Task SearchRoomListAsync(string[] args, bool searchByMap)
        {
            string searchText = GetFullArgs(args);
            if (string.IsNullOrEmpty(searchText))
            {
                SendMsg(true, Locale.T(searchByMap ? "Worker.RoomSearch.NeedMapName" : "Worker.RoomSearch.NeedRoomName"));
                return;
            }

            SendMsg(true, Locale.T(searchByMap ? "Worker.RoomSearch.SearchingMap" : "Worker.RoomSearch.SearchingRoom", searchText));

            RoomListSnapshot snapshot;
            try
            {
                snapshot = await RoomListService.GetSnapshotAsync(RoomSearchMaxAge).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                LogManager.Write($"RoomSearch failed: {ex.GetType().Name}: {ex.Message}");
                SendMsg(true, Locale.T("Worker.Error.Exception"));
                return;
            }

            if (snapshot == null || snapshot.Rooms == null || snapshot.Rooms.Count == 0)
            {
                SendMsg(true, Locale.T("Worker.RoomSearch.NotFound"));
                return;
            }

            List<RoomEntry> matches = new List<RoomEntry>();
            for (int i = 0; i < snapshot.Rooms.Count; i++)
            {
                RoomEntry room = snapshot.Rooms[i];
                // Strictly filter joinable Lobby rooms regardless of RoomListForm CB_DisplayAll.
                if (room == null || !room.IsJoinable) continue;
                string field = searchByMap ? room.MapFileName : room.Name;
                if (!string.IsNullOrEmpty(field) && field.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0)
                    matches.Add(room);
            }

            if (matches.Count == 0)
            {
                SendMsg(true, Locale.T("Worker.RoomSearch.NotFound"));
            }
            else if (matches.Count <= 2)
            {
                for (int i = 0; i < matches.Count; i++)
                {
                    RoomEntry room = matches[i];
                    SendMsg(false, Locale.T("Worker.RoomSearch.Item", room.Name, room.CurrentPlayers, room.HostDisplay));
                }
            }
            else
            {
                SendMsg(true, Locale.T("Worker.RoomSearch.FoundCount", matches.Count));
                matches.Sort((a, b) => a.CurrentPlayers.CompareTo(b.CurrentPlayers));
                StringBuilder builder = new StringBuilder();
                for (int i = 0; i < matches.Count; i++)
                    builder.Append(Locale.T("Worker.RoomSearch.SummaryItem", matches[i].CurrentPlayers));
                SendMsg(false, builder.ToString());
            }
        }

        internal static async Task LoadCodeSelectAsync()
        {
            if (!LoadedFiles.IsLoadedMap(out string mapPath))
            {
                SendMsg(true, Locale.T("Worker.Map.NoMapLoaded"));
                return;
            }

            string displayPath = GetDisplayMapSubPath(mapPath);
            if (displayPath.IndexOf("twrpg", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                await Task.Delay(3000).ConfigureAwait(false);
                await LoadCode2Async(null).ConfigureAwait(false);
            }
            else
            {
                await LoadCodeAsync(null).ConfigureAwait(false);
            }
        }

        internal static async Task ReworkAsync(string[] args)
        {
            if (IsInGame)
            {
                SendMsg(true, Locale.T("Worker.Rework.InGameError"));
                return;
            }

            System.Diagnostics.Process proc = Warcraft3Info.Process;
            if (proc == null || proc.MainModule == null)
                return;

            string lastInstallPath = Path.GetDirectoryName(proc.MainModule.FileName);
            if (string.IsNullOrEmpty(lastInstallPath))
                return;

            Settings.InstallPath = lastInstallPath;
            string[] procArgs = GetArguments(Warcraft3Info.ID);
            Warcraft3Info.Close();

            await Task.Delay(2000).ConfigureAwait(false);
            int windowState = 1;
            if (procArgs != null && procArgs.Length > 0 && !string.IsNullOrEmpty(procArgs[0]))
            {
                switch (procArgs[0].ToLowerInvariant())
                {
                    case "-windows": windowState = 0; break;
                    case "-nativefullscr": windowState = 2; break;
                    case "-opengl": windowState = 3; break;
                }
            }

            await GameModule.StartWarcraft3(lastInstallPath, windowState).ConfigureAwait(false);
        }

        internal static async Task RoomJoinAsync(string[] args)
        {
            string arg = GetFullArgs(args);
            SendMsg(true, Locale.T("Worker.Room.Joining", arg));
            await Join.RoomJoinAsync(arg).ConfigureAwait(false);
        }

        internal static async Task RoomCreateAsync(string[] args)
        {
            string arg = GetFullArgs(args);
            SendMsg(true, Locale.T("Worker.Room.Creating", arg));
            await Join.RoomCreateAsync(arg).ConfigureAwait(false);
        }

        internal static void BanlistCheck(string[] args)
        {
            BanList.CheckBanList();
        }

        internal static void IpAddrMaching(string[] args)
        {
            BanList.IPAddrMaching();
        }

        internal static void MinRoomFunc(string[] args)
        {
            if (MinRoom.IsRunning)
            {
                SendMsg(true, Locale.T("Worker.MinRoom.Cancel"));
                MinRoom.CancelAsync();
                return;
            }

            if (!(args?.Length > 1) || !int.TryParse(args[1], out int value) || value <= 0)
            {
                SendMsg(true, Locale.T("Worker.MinRoom.RangeError"));
                return;
            }

            SendMsg(true, Locale.T("Worker.MinRoom.Set", value));
            MinRoom.RunWorkerAsync(value);
        }

        internal static void MaxRoomFunc(string[] args)
        {
            if (MaxRoom.IsRunning)
            {
                SendMsg(true, Locale.T("Worker.MaxRoom.Cancel"));
                MaxRoom.CancelAsync();
                return;
            }

            if (!(args?.Length > 1) || !int.TryParse(args[1], out int value) || value <= 0)
            {
                SendMsg(true, Locale.T("Worker.MaxRoom.RangeError"));
                return;
            }

            SendMsg(true, Locale.T("Worker.MaxRoom.Set", value));
            MaxRoom.RunWorkerAsync(value);
        }

        internal static void AutoStartFunc(string[] args)
        {
            if (AutoStarter.IsRunning)
            {
                SendMsg(true, Locale.T("Worker.AutoStart.Cancel"));
                AutoStarter.CancelAsync();
                return;
            }

            if (!(args?.Length > 1) || !int.TryParse(args[1], out int value) || value <= 0)
            {
                SendMsg(true, Locale.T("Worker.AutoStart.RangeError"));
                return;
            }

            SendMsg(true, Locale.T("Worker.AutoStart.Set", value), Locale.T("Worker.AutoStart.DownloadNote"));
            AutoStarter.RunWorkerAsync(value);
        }
    }
}
