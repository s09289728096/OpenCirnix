using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Cirnix.Forms;
using Cirnix.Forms.Update;

namespace Cirnix
{
    public class Program
    {
        private static readonly object MutexLock = new object();
        private static Mutex _singleInstanceMutex;
        private static bool _ownsMutex;

        /// <summary>
        /// Releases and disposes the single-instance Mutex held by this process.
        /// </summary>
        public static void ReleaseSingleInstanceMutex()
        {
            lock (MutexLock)
            {
                if (_singleInstanceMutex != null)
                {
                    try
                    {
                        if (_ownsMutex)
                            _singleInstanceMutex.ReleaseMutex();
                    }
                    catch (ApplicationException)
                    {
                        // Mutex was not owned by the calling thread.
                    }
                    finally
                    {
                        _ownsMutex = false;
                        _singleInstanceMutex.Dispose();
                        _singleInstanceMutex = null;
                    }
                }
            }
        }

        /// <summary>
        /// Main entry point for OpenCirnix.
        /// </summary>
        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (HasFlag(args, "--smoke-test"))
                    return UpdateForm.RunSmokeTest();

                if (HasFlag(args, "--apply-update"))
                    return UpdateForm.RunApplyUpdateMode(args);
            }

            bool isUpdated = false;
            string cleanupHelperPath = null;
            string cleanupBackupPath = null;

            if (args != null && args.Length > 0)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i];
                    if (string.Equals(arg, "--updated", StringComparison.OrdinalIgnoreCase))
                    {
                        isUpdated = true;
                    }
                    else if (string.Equals(arg, "--cleanup", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        cleanupHelperPath = args[++i];
                    }
                    else if (string.Equals(arg, "--backup", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        cleanupBackupPath = args[++i];
                    }
                }
            }

            if (!TryAcquireSingleInstanceMutex(isUpdated ? TimeSpan.FromSeconds(15) : TimeSpan.Zero))
                return 0;

            try
            {
                if (isUpdated)
                {
                    TryDeleteFileWithRetry(cleanupHelperPath);
                    TryDeleteFileWithRetry(cleanupBackupPath);
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (TrayIcon tray = new TrayIcon())
                {
                    if (isUpdated)
                        UpdateForm.MarkUpdated();

                    Application.Run(tray);
                }

                return 0;
            }
            finally
            {
                ReleaseSingleInstanceMutex();
            }
        }

        private static bool TryAcquireSingleInstanceMutex(TimeSpan waitTimeout)
        {
            lock (MutexLock)
            {
                Mutex mutex = new Mutex(false, "Cirnix");
                bool acquired;
                try
                {
                    acquired = mutex.WaitOne(waitTimeout);
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }

                if (!acquired)
                {
                    mutex.Dispose();
                    return false;
                }

                _singleInstanceMutex = mutex;
                _ownsMutex = true;
                return true;
            }
        }

        private static bool HasFlag(string[] args, string flag)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void TryDeleteFileWithRetry(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            for (int attempt = 1; attempt <= 10; attempt++)
            {
                try
                {
                    if (!File.Exists(path)) return;
                    File.Delete(path);
                    return;
                }
                catch
                {
                    if (attempt < 10)
                        Thread.Sleep(200);
                }
            }
        }
    }
}
