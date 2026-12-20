using System;
using System.Threading;

using Cirnix.Global;
using Cirnix.Global.Properties;

using static Cirnix.Global.NativeMethods;
using static Cirnix.Global.SoundManager;
using static Cirnix.Memory.Component;
using static Cirnix.Memory.Message;
using static Cirnix.Memory.States;

namespace Cirnix.Worker
{
    internal static class AutoStarter
    {
        private static readonly object Sync = new object();
        private static readonly Timer Timer;
        private static readonly HangWatchdog Worker;
        private static int RequireCount;
        private static int _countdownActive;

        internal static bool IsRunning { get; private set; }

        static AutoStarter()
        {
            Worker = new HangWatchdog(0, 0, 0);
            Worker.Condition = () => IsRunning && TryGetPlayerCount(out int count) && RequireCount <= count;
            Worker.Actions += Actions;

            Timer = new Timer(state => Worker.Check());
        }

        internal static void RunWorkerAsync(int count)
        {
            if (count <= 0) return;
            lock (Sync)
            {
                if (IsRunning) return;
                RequireCount = count;
                IsRunning = true;
            }
            Timer.Change(0, 500);
            Worker.Check();
        }

        internal static void CancelAsync()
        {
            lock (Sync)
            {
                if (!IsRunning) return;
                CancelAsyncLocked();
            }
        }

        private static void CancelAsyncLocked()
        {
            Worker.Reset();
            Timer.Change(Timeout.Infinite, Timeout.Infinite);
            IsRunning = false;
            RequireCount = 0;
        }

        private static void Actions()
        {
            if (Interlocked.CompareExchange(ref _countdownActive, 1, 0) != 0)
                return;

            try
            {
                int target;
                lock (Sync)
                {
                    if (!IsRunning) return;
                    // Capture target count BEFORE CancelAsync zeroes RequireCount.
                    target = RequireCount;
                    CancelAsyncLocked();
                }

                if (target <= 0) return;

                Play(Resources.max);
                for (int i = 10; i > 0; i--)
                {
                    // On transient RPM read failure (!readOk), do NOT mis-abort countdown or start early.
                    bool readOk = TryGetPlayerCount(out int count);
                    if (readOk && target > count)
                    {
                        SendMsg(true, Locale.T("Worker.AutoStart.Aborted"));
                        return;
                    }
                    SendMsg(true, Locale.T("Worker.AutoStart.Countdown", i));
                    Thread.Sleep(1000);
                }

                // Never start the game unless final player count read succeeds and meets target.
                if (!TryGetPlayerCount(out int finalCount) || target > finalCount)
                {
                    SendMsg(true, Locale.T("Worker.AutoStart.Aborted"));
                    return;
                }

                IntPtr hwnd = Warcraft3Info.MainWindowHandle;
                if (hwnd == IntPtr.Zero) return;

                PostMessage(hwnd, 0x100, 18, 0);
                PostMessage(hwnd, 0x100, 83, 0);
                PostMessage(hwnd, 0x101, 18, 0);
                PostMessage(hwnd, 0x101, 83, 0);
            }
            catch
            {
                SendMsg(true, Locale.T("Worker.Error.Exception"));
            }
            finally
            {
                Volatile.Write(ref _countdownActive, 0);
            }
        }
    }
}
