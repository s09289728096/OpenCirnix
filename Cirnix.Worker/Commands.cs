using System;
using System.Threading;
using System.Threading.Tasks;

using Cirnix.Global;

using static Cirnix.Global.Globals;
using static Cirnix.Memory.Message;

namespace Cirnix.Worker
{
    internal static class Commands
    {
        private const int IdleBackoffMs = 1000;
        private const int AttachedPollMs = 150;

        private static readonly object Sync = new object();
        private static CancellationTokenSource _cts;
        private static Task _loopTask;
        private static bool _isStopped;

        internal static bool IsRunning
        {
            get
            {
                lock (Sync)
                    return _loopTask != null && !_loopTask.IsCompleted && !_isStopped;
            }
        }

        internal static void StartDetect() => RunWorkerAsync();

        internal static void RunWorkerAsync()
        {
            CancellationToken token;
            lock (Sync)
            {
                if (_loopTask != null && !_loopTask.IsCompleted)
                    return;

                _cts?.Dispose();
                _cts = new CancellationTokenSource();
                _isStopped = false;
                token = _cts.Token;
                _loopTask = Task.Run(() => RunLoopAsync(token));
            }
        }

        internal static void CancelAsync() => Stop();

        internal static void Stop()
        {
            CancellationTokenSource toCancel;
            lock (Sync)
            {
                _isStopped = true;
                toCancel = _cts;
                _cts = null;
            }

            if (toCancel != null)
            {
                try { toCancel.Cancel(); } catch (ObjectDisposedException) { }
                toCancel.Dispose();
            }
        }

        private static async Task RunLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                int delayMs = AttachedPollMs;
                try
                {
                    bool war3NotAttached = await Actions.ProcessCheck().ConfigureAwait(false);
                    if (war3NotAttached)
                    {
                        delayMs = IdleBackoffMs;
                    }
                    else
                    {
                        await ProcessChatCommandAsync().ConfigureAwait(false);
                        delayMs = AttachedPollMs;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    LogManager.Write($"Commands loop error: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                    ExceptionSender.ExceptionSendAsync(ex);
                    delayMs = IdleBackoffMs;
                }

                lock (Sync)
                {
                    if (_isStopped || ct.IsCancellationRequested)
                        break;
                }

                try
                {
                    await Task.Delay(delayMs, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        private static async Task ProcessChatCommandAsync()
        {
            string prefix = GetMessage();
            if (string.IsNullOrEmpty(prefix))
                return;

            switch (prefix[0])
            {
                case '!':
                    UserState = CommandTag.Default;
                    return;
                case '-':
                    UserState = CommandTag.Chat;
                    return;
                case '\0':
                    if (UserState == CommandTag.None)
                        return;

                    CommandTag activeTag = UserState;
                    UserState = CommandTag.None;
                    if (prefix.Length > 1)
                    {
                        string rawCommand = prefix.Substring(1);
                        await commandList.ExecuteAsync(rawCommand, activeTag).ConfigureAwait(false);
                    }
                    return;
                default:
                    UserState = CommandTag.None;
                    return;
            }
        }
    }
}
