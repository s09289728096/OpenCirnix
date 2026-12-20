using System.Threading;

using Cirnix.Global;
using Cirnix.Global.Properties;

using static Cirnix.Global.SoundManager;
using static Cirnix.Memory.Message;
using static Cirnix.Memory.States;

namespace Cirnix.Worker
{
    internal static class MinRoom
    {
        private static readonly object Sync = new object();
        private static readonly Timer Timer;
        private static readonly HangWatchdog Worker;
        private static int MinCount;

        internal static bool IsRunning { get; private set; }

        static MinRoom()
        {
            Worker = new HangWatchdog(0, 0, 0);
            Worker.Condition = () => IsRunning && TryGetPlayerCount(out int count) && count <= MinCount;
            Worker.Actions += Actions;

            Timer = new Timer(state => Worker.Check());
        }

        internal static void RunWorkerAsync(int count)
        {
            if (count <= 0) return;
            lock (Sync)
            {
                if (IsRunning) return;
                MinCount = count;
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
            MinCount = 0;
        }

        private static void Actions()
        {
            try
            {
                int triggeredCount;
                lock (Sync)
                {
                    if (!IsRunning) return;
                    // Capture count BEFORE CancelAsync resets MinCount to 0.
                    triggeredCount = MinCount;
                    CancelAsyncLocked();
                }

                SendMsg(true, Locale.T("Worker.MinRoom.Triggered", triggeredCount));
                Play(Resources.max);
            }
            catch
            {
                SendMsg(true, Locale.T("Worker.Error.Exception"));
            }
        }
    }
}
