using System.Threading;

using Cirnix.Global;

using static Cirnix.Memory.Message;

namespace Cirnix.Worker
{
    internal static class AutoRG
    {
        private static readonly object Sync = new object();
        private static readonly Timer Timer;
        private static readonly HangWatchdog Worker;
        private static int AutoRGCount = 0;
        private static int LoopedCount = 0;

        internal static bool IsRunning { get; private set; }

        static AutoRG()
        {
            Worker = new HangWatchdog(0, 0, 10);
            Worker.Condition = () => IsRunning;
            Worker.Actions += Actions;

            Timer = new Timer(state => Worker.Check());
        }

        internal static void RunWorkerAsync(int count)
        {
            if (count == 0) return;
            lock (Sync)
            {
                if (IsRunning) return;
                AutoRGCount = count;
                LoopedCount = 0;
                IsRunning = true;
            }
            Timer.Change(0, 1000);
            Actions();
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
            AutoRGCount = 0;
            LoopedCount = 0;
        }

        private static void Actions()
        {
            int target;
            int current;
            bool finished = false;
            lock (Sync)
            {
                if (!IsRunning) return;
                target = AutoRGCount;
                if (target > 0)
                {
                    current = ++LoopedCount;
                    if (current >= target)
                    {
                        CancelAsyncLocked();
                        finished = true;
                    }
                }
                else
                {
                    current = 0;
                }
            }

            SendMsg(false, "/rg");
            if (target > 0)
            {
                SendMsg(true, Locale.T("Worker.AutoRG.Looping", current));
                if (finished)
                    SendMsg(true, Locale.T("Worker.AutoRG.AutoStopped"));
            }
        }
    }
}
