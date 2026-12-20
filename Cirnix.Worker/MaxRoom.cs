using System.Threading;

using Cirnix.Global;
using Cirnix.Global.Properties;

using static Cirnix.Global.SoundManager;
using static Cirnix.Memory.Message;
using static Cirnix.Memory.States;

namespace Cirnix.Worker
{
    internal static class MaxRoom
    {
        private static readonly object Sync = new object();
        private static readonly Timer Timer;
        private static readonly HangWatchdog Worker;
        private static int MaxCount;

        internal static bool IsRunning { get; private set; }

        static MaxRoom()
        {
            Worker = new HangWatchdog(0, 0, 0);
            Worker.Condition = () => IsRunning && TryGetPlayerCount(out int count) && MaxCount <= count;
            Worker.Actions += Actions;

            Timer = new Timer(state => Worker.Check());
        }

        internal static void RunWorkerAsync(int count)
        {
            if (count <= 0) return;
            lock (Sync)
            {
                if (IsRunning) return;
                MaxCount = count;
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
            MaxCount = 0;
        }

        private static void Actions()
        {
            try
            {
                int triggeredCount;
                lock (Sync)
                {
                    if (!IsRunning) return;
                    // Capture count BEFORE CancelAsync resets MaxCount to 0.
                    triggeredCount = MaxCount;
                    CancelAsyncLocked();
                }

                SendMsg(true, Locale.T("Worker.MaxRoom.Triggered", triggeredCount));
                Play(Resources.max);
            }
            catch
            {
                SendMsg(true, Locale.T("Worker.Error.Exception"));
            }
        }
    }
}
