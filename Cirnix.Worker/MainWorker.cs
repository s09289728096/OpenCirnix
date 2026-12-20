using System.IO;
using System.Threading;

using Cirnix.Global;

namespace Cirnix.Worker
{
    public static class MainWorker
    {
        private const int SaveWatcherTimeoutMs = 10000;
        private static readonly object InitLock = new object();
        private static readonly object SaveWatcherLock = new object();

        internal static ManualResetEvent WorkerReset;
        internal static FileSystemWatcher SaveFileWatcher { get; private set; }
        internal static System.Threading.Timer SaveWatcherTimer { get; private set; }
        public static FileSystemWatcher ReplayWatcher { get; private set; }
        public static FileSystemWatcher ScreenShotWatcher { get; private set; }
        public static FileSystemWatcher MapFileWatcher { get; private set; }
        public static ChatHotkeyList chatHotkeyList { get; private set; }
        private static bool isInitialized = false;

        private static void CheckPath(string path)
        {
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
        }

        internal static void EnsureChatHotkeyListLoaded()
        {
            lock (InitLock)
            {
                if (chatHotkeyList == null)
                    chatHotkeyList = new ChatHotkeyList();
            }
        }

        internal static void SetSaveWatcherActive(bool enabled)
        {
            lock (SaveWatcherLock)
            {
                if (SaveFileWatcher != null)
                    SaveFileWatcher.EnableRaisingEvents = enabled;

                if (SaveWatcherTimer != null)
                    SaveWatcherTimer.Change(enabled ? SaveWatcherTimeoutMs : Timeout.Infinite, Timeout.Infinite);
            }
        }

        public static void RunWorkers()
        {
            lock (InitLock)
            {
                if (isInitialized) return;
                isInitialized = true;
            }

            WorkerReset = new ManualResetEvent(false);
            EnsureChatHotkeyListLoaded();
            Commands.StartDetect();
            AutoMouse.CheckOff();

            string path = $"{Globals.DocumentPath}\\CustomMapData";
            CheckPath(path);
            SaveFileWatcher = new FileSystemWatcher(path, "*.txt");
            SaveFileWatcher.Created += Actions.SaveFileWatcher_Created;
            SaveFileWatcher.IncludeSubdirectories = true;
            SaveFileWatcher.EnableRaisingEvents = false;
            SaveFileWatcher.NotifyFilter = NotifyFilters.FileName;

            SaveWatcherTimer = new System.Threading.Timer(Actions.WatcherTimer_Callback, null, Timeout.Infinite, Timeout.Infinite);

            CheckPath(path = $"{Globals.DocumentPath}\\Replay");
            ReplayWatcher = new FileSystemWatcher(path, "*.w3g");
            ReplayWatcher.Created += Actions.ReplayWatcher_Function;
            ReplayWatcher.Changed += Actions.ReplayWatcher_Function;
            ReplayWatcher.IncludeSubdirectories = false;
            ReplayWatcher.EnableRaisingEvents = Settings.IsAutoReplay;

            CheckPath(path = $"{Globals.DocumentPath}\\ScreenShots");
            ScreenShotWatcher = new FileSystemWatcher(path, "*.tga");
            ScreenShotWatcher.Created += Actions.ScreenShotWatcher_Created;
            ScreenShotWatcher.IncludeSubdirectories = false;
            ScreenShotWatcher.EnableRaisingEvents = Settings.IsConvertScreenShot;

            CheckPath(path = $"{Globals.DocumentPath}\\Maps");
            MapFileWatcher = new FileSystemWatcher(path, "*.w3x");
            MapFileWatcher.Created += Actions.MapFileWatcher_Created;
            MapFileWatcher.IncludeSubdirectories = true;
            MapFileWatcher.EnableRaisingEvents = Settings.IsCheatMapCheck;
        }
    }
}
