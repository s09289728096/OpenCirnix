using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Cirnix.Global.ServerStatus
{
    public sealed class RoomListEngine
    {
        public static readonly TimeSpan DefaultBotStaleRetentionWindow = TimeSpan.FromSeconds(30);

        private static readonly TimeSpan[] ErrorBackoffSchedule =
        {
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(20),
            TimeSpan.FromSeconds(30)
        };

        private readonly IRoomListProvider _provider;
        private readonly Func<DateTimeOffset> _utcNow;
        private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
        private readonly TimeSpan _botStaleRetentionWindow;

        private readonly SemaphoreSlim _fetchGate = new SemaphoreSlim(1, 1);
        private readonly object _pollLock = new object();
        private readonly Dictionary<string, DateTimeOffset> _lastFreshBotTimes = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        private RoomListSnapshot _latestSnapshot;
        private int _consecutiveFailures;
        private bool _hadFetchFailure;
        private int _pollRefCount;
        private CancellationTokenSource _pollCts;
        private Task _pollTask;

        public event Action<RoomListSnapshot, RoomListDiff> SnapshotUpdated;
        public event Action<Exception, TimeSpan> FetchFailed;

        public IRoomListProvider Provider => _provider;

        public RoomListSnapshot LatestSnapshot => Volatile.Read(ref _latestSnapshot);

        public RoomListEngine(
            IRoomListProvider provider,
            Func<DateTimeOffset> utcNow = null,
            Func<TimeSpan, CancellationToken, Task> delayAsync = null,
            TimeSpan? botStaleRetentionWindow = null)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
            _delayAsync = delayAsync ?? ((delay, ct) => Task.Delay(delay, ct));
            _botStaleRetentionWindow = botStaleRetentionWindow ?? DefaultBotStaleRetentionWindow;
        }

        public void StartPolling()
        {
            lock (_pollLock)
            {
                _pollRefCount++;
                if (_pollTask == null || _pollTask.IsCompleted)
                {
                    CancellationTokenSource cts = new CancellationTokenSource();
                    _pollCts = cts;
                    _pollTask = Task.Run(() => PollLoopAsync(cts));
                }
            }
        }

        public void StopPolling()
        {
            CancellationTokenSource ctsToCancel = null;
            lock (_pollLock)
            {
                if (_pollRefCount > 0)
                    _pollRefCount--;

                if (_pollRefCount == 0 && _pollCts != null)
                {
                    ctsToCancel = _pollCts;
                    _pollCts = null;
                }
            }

            SafeCancel(ctsToCancel);
        }

        public void Shutdown()
        {
            CancellationTokenSource ctsToCancel;
            lock (_pollLock)
            {
                _pollRefCount = 0;
                ctsToCancel = _pollCts;
                _pollCts = null;
            }

            SafeCancel(ctsToCancel);
        }

        public async Task<RoomListSnapshot> GetSnapshotAsync(TimeSpan maxAge, CancellationToken ct = default)
        {
            RoomListSnapshot current = LatestSnapshot;
            if (IsFresh(current, maxAge))
                return current;

            FetchOutcome outcome;
            await _fetchGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                current = LatestSnapshot;
                if (IsFresh(current, maxAge))
                    return current;

                outcome = await FetchCoreUnderGateAsync(ct).ConfigureAwait(false);
            }
            finally
            {
                _fetchGate.Release();
            }

            return PublishOutcome(outcome);
        }

        public async Task<RoomListSnapshot> RefreshNowAsync(CancellationToken ct = default)
        {
            FetchOutcome outcome;
            await _fetchGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                outcome = await FetchCoreUnderGateAsync(ct).ConfigureAwait(false);
            }
            finally
            {
                _fetchGate.Release();
            }

            return PublishOutcome(outcome);
        }

        public static TimeSpan ComputeBackoffDelay(int consecutiveFailures)
        {
            if (consecutiveFailures <= 1)
                return ErrorBackoffSchedule[0];

            int index = consecutiveFailures - 1;
            if (index >= ErrorBackoffSchedule.Length)
                index = ErrorBackoffSchedule.Length - 1;

            return ErrorBackoffSchedule[index];
        }

        public static RoomListDiff ComputeDiff(
            RoomListSnapshot previous,
            RoomListSnapshot current,
            bool isReconnectRecovery = false)
        {
            if (current == null)
                throw new ArgumentNullException(nameof(current));

            if (previous == null)
            {
                return new RoomListDiff(
                    isInitialSnapshot: true,
                    isReconnectRecovery: false,
                    added: current.Rooms,
                    updated: Array.Empty<RoomEntry>(),
                    removed: Array.Empty<RoomEntry>());
            }

            Dictionary<string, RoomEntry> prevByKey = new Dictionary<string, RoomEntry>(
                previous.Rooms.Count,
                StringComparer.Ordinal);
            for (int i = 0; i < previous.Rooms.Count; i++)
            {
                RoomEntry prev = previous.Rooms[i];
                if (prev != null)
                    prevByKey[prev.RoomKey] = prev;
            }

            List<RoomEntry> added = new List<RoomEntry>();
            List<RoomEntry> updated = new List<RoomEntry>();
            List<RoomEntry> removed = new List<RoomEntry>();
            HashSet<string> currKeys = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < current.Rooms.Count; i++)
            {
                RoomEntry curr = current.Rooms[i];
                if (curr == null || !currKeys.Add(curr.RoomKey))
                    continue;

                if (!prevByKey.TryGetValue(curr.RoomKey, out RoomEntry prev))
                {
                    added.Add(curr);
                }
                else if (!prev.ContentEquals(curr))
                {
                    updated.Add(curr);
                }
            }

            foreach (KeyValuePair<string, RoomEntry> kv in prevByKey)
            {
                if (!currKeys.Contains(kv.Key))
                    removed.Add(kv.Value);
            }

            return new RoomListDiff(
                isInitialSnapshot: false,
                isReconnectRecovery: isReconnectRecovery,
                added: added,
                updated: updated,
                removed: removed);
        }

        private readonly struct FetchOutcome
        {
            public readonly RoomListSnapshot Snapshot;
            public readonly RoomListDiff Diff;
            public readonly Exception Failure;
            public readonly TimeSpan RetryDelay;

            public FetchOutcome(RoomListSnapshot snapshot, RoomListDiff diff, Exception failure, TimeSpan retryDelay)
            {
                Snapshot = snapshot;
                Diff = diff;
                Failure = failure;
                RetryDelay = retryDelay;
            }
        }

        private async Task PollLoopAsync(CancellationTokenSource cts)
        {
            CancellationToken ct = cts.Token;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    TimeSpan nextDelay = GetNominalPollInterval();

                    try
                    {
                        FetchOutcome outcome;
                        await _fetchGate.WaitAsync(ct).ConfigureAwait(false);
                        try
                        {
                            outcome = await FetchCoreUnderGateAsync(ct).ConfigureAwait(false);
                        }
                        finally
                        {
                            _fetchGate.Release();
                        }

                        if (outcome.Failure != null)
                        {
                            nextDelay = outcome.RetryDelay;
                            RaiseFetchFailed(outcome.Failure, outcome.RetryDelay);
                        }
                        else
                        {
                            RaiseSnapshotUpdated(outcome.Snapshot, outcome.Diff);
                        }
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        TimeSpan backoff;
                        lock (_pollLock)
                        {
                            if (_consecutiveFailures < int.MaxValue)
                                _consecutiveFailures++;
                            _hadFetchFailure = true;
                            backoff = ComputeBackoffDelay(_consecutiveFailures);
                        }
                        nextDelay = backoff;
                        RaiseFetchFailed(ex, backoff);
                    }

                    try
                    {
                        await _delayAsync(nextDelay, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        break;
                    }
                }
            }
            finally
            {
                lock (_pollLock)
                {
                    if (ReferenceEquals(_pollCts, cts))
                        _pollCts = null;
                }
                cts.Dispose();
            }
        }

        private async Task<FetchOutcome> FetchCoreUnderGateAsync(CancellationToken ct)
        {
            try
            {
                RoomListSnapshot raw = await _provider.FetchAsync(ct).ConfigureAwait(false);
                if (raw == null)
                    throw new InvalidOperationException($"Room list provider '{_provider.ProviderId}' returned a null snapshot.");

                RoomListSnapshot previous = _latestSnapshot;
                RoomListSnapshot published = MergeWithStaleRetention(previous, raw);

                bool isRecovery;
                lock (_pollLock)
                {
                    isRecovery = _hadFetchFailure;
                    _hadFetchFailure = false;
                    _consecutiveFailures = 0;
                }

                RoomListDiff diff = ComputeDiff(previous, published, isRecovery);
                Volatile.Write(ref _latestSnapshot, published);
                return new FetchOutcome(published, diff, null, TimeSpan.Zero);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                TimeSpan retryDelay;
                lock (_pollLock)
                {
                    if (_consecutiveFailures < int.MaxValue)
                        _consecutiveFailures++;
                    _hadFetchFailure = true;
                    retryDelay = ComputeBackoffDelay(_consecutiveFailures);
                }
                return new FetchOutcome(null, null, ex, retryDelay);
            }
        }

        private RoomListSnapshot PublishOutcome(FetchOutcome outcome)
        {
            if (outcome.Failure != null)
            {
                RaiseFetchFailed(outcome.Failure, outcome.RetryDelay);
                throw outcome.Failure;
            }

            RaiseSnapshotUpdated(outcome.Snapshot, outcome.Diff);
            return outcome.Snapshot;
        }

        private RoomListSnapshot MergeWithStaleRetention(RoomListSnapshot previous, RoomListSnapshot raw)
        {
            DateTimeOffset now = raw.FetchedAtUtc;

            Dictionary<string, BotStatus> currentBots = new Dictionary<string, BotStatus>(StringComparer.Ordinal);
            List<BotStatus> mergedBots = new List<BotStatus>();
            Dictionary<string, List<RoomEntry>> rawBotRooms = new Dictionary<string, List<RoomEntry>>(StringComparer.Ordinal);
            List<RoomEntry> rawPvpgnRooms = new List<RoomEntry>();

            for (int i = 0; i < raw.Rooms.Count; i++)
            {
                RoomEntry room = raw.Rooms[i];
                if (room == null) continue;

                if (room.Source == RoomSource.Pvpgn)
                {
                    rawPvpgnRooms.Add(room);
                }
                else
                {
                    if (!rawBotRooms.TryGetValue(room.BotName, out List<RoomEntry> list))
                    {
                        list = new List<RoomEntry>();
                        rawBotRooms[room.BotName] = list;
                    }
                    list.Add(room);
                }
            }

            for (int i = 0; i < raw.Bots.Count; i++)
            {
                BotStatus bot = raw.Bots[i];
                if (bot == null) continue;
                currentBots[bot.Name] = bot;
                if (bot.IsOnline)
                    _lastFreshBotTimes[bot.Name] = now;
            }

            Dictionary<string, List<RoomEntry>> prevBotRooms = new Dictionary<string, List<RoomEntry>>(StringComparer.Ordinal);
            List<RoomEntry> prevPvpgnRooms = new List<RoomEntry>();
            if (previous != null)
            {
                for (int i = 0; i < previous.Rooms.Count; i++)
                {
                    RoomEntry room = previous.Rooms[i];
                    if (room == null) continue;

                    if (room.Source == RoomSource.Pvpgn)
                    {
                        prevPvpgnRooms.Add(room);
                    }
                    else
                    {
                        if (!prevBotRooms.TryGetValue(room.BotName, out List<RoomEntry> list))
                        {
                            list = new List<RoomEntry>();
                            prevBotRooms[room.BotName] = list;
                        }
                        list.Add(room);
                    }
                }
            }

            List<RoomEntry> mergedRooms = new List<RoomEntry>(raw.Rooms.Count + prevPvpgnRooms.Count);
            HashSet<string> emittedBots = new HashSet<string>(StringComparer.Ordinal);
            bool botsStale = raw.BotsStale;

            for (int i = 0; i < raw.Bots.Count; i++)
            {
                BotStatus bot = raw.Bots[i];
                if (bot == null || !emittedBots.Add(bot.Name))
                    continue;

                if (bot.IsOnline)
                {
                    if (rawBotRooms.TryGetValue(bot.Name, out List<RoomEntry> freshRooms))
                        mergedRooms.AddRange(freshRooms);
                    mergedBots.Add(bot);
                }
                else if ((!rawBotRooms.TryGetValue(bot.Name, out List<RoomEntry> offlineFresh) || offlineFresh.Count == 0)
                    && ShouldRetainOfflineBot(bot.Name, prevBotRooms, now, out List<RoomEntry> retained))
                {
                    for (int r = 0; r < retained.Count; r++)
                        mergedRooms.Add(retained[r].WithStale(true));
                    mergedBots.Add(new BotStatus(bot.Name, isOnline: false, gameCount: retained.Count));
                    botsStale = true;
                }
                else
                {
                    if (rawBotRooms.TryGetValue(bot.Name, out List<RoomEntry> offlineRooms))
                        mergedRooms.AddRange(offlineRooms);
                    mergedBots.Add(bot);
                }
            }

            // Retain rooms for bots that temporarily vanished from the payload within the retention window.
            if (previous != null)
            {
                for (int i = 0; i < previous.Bots.Count; i++)
                {
                    BotStatus prevBot = previous.Bots[i];
                    if (prevBot == null || currentBots.ContainsKey(prevBot.Name) || !emittedBots.Add(prevBot.Name))
                        continue;

                    if (ShouldRetainOfflineBot(prevBot.Name, prevBotRooms, now, out List<RoomEntry> retained))
                    {
                        for (int r = 0; r < retained.Count; r++)
                            mergedRooms.Add(retained[r].WithStale(true));
                        mergedBots.Add(new BotStatus(prevBot.Name, isOnline: false, gameCount: retained.Count));
                        botsStale = true;
                    }
                }
            }

            // Append any bot rooms whose bot name wasn't listed in raw.Bots.
            foreach (KeyValuePair<string, List<RoomEntry>> kv in rawBotRooms)
            {
                if (!emittedBots.Contains(kv.Key))
                    mergedRooms.AddRange(kv.Value);
            }

            bool pvpgnStale = raw.PvpgnStale;
            if (raw.PvpgnError)
            {
                pvpgnStale = true;
                for (int i = 0; i < prevPvpgnRooms.Count; i++)
                    mergedRooms.Add(prevPvpgnRooms[i].WithStale(true));
            }
            else
            {
                mergedRooms.AddRange(rawPvpgnRooms);
            }

            return new RoomListSnapshot(
                raw.FetchedAtUtc,
                raw.ServerTimeUtc,
                raw.ProviderId,
                raw.ProviderDisplayName,
                mergedRooms,
                mergedBots,
                pvpgnError: raw.PvpgnError,
                pvpgnStale: pvpgnStale,
                botsStale: botsStale,
                totalOnlineUsers: raw.TotalOnlineUsers);
        }

        private bool ShouldRetainOfflineBot(
            string botName,
            Dictionary<string, List<RoomEntry>> prevBotRooms,
            DateTimeOffset now,
            out List<RoomEntry> retained)
        {
            retained = null;
            if (_botStaleRetentionWindow <= TimeSpan.Zero)
                return false;

            if (!prevBotRooms.TryGetValue(botName, out List<RoomEntry> rooms) || rooms.Count == 0)
                return false;

            if (!_lastFreshBotTimes.TryGetValue(botName, out DateTimeOffset lastFresh))
                return false;

            if ((now - lastFresh) > _botStaleRetentionWindow)
                return false;

            retained = rooms;
            return true;
        }

        private bool IsFresh(RoomListSnapshot snapshot, TimeSpan maxAge)
        {
            if (snapshot == null || maxAge < TimeSpan.Zero)
                return false;

            TimeSpan age = _utcNow() - snapshot.FetchedAtUtc;
            return age <= maxAge;
        }

        private TimeSpan GetNominalPollInterval()
        {
            TimeSpan interval = _provider.RecommendedPollInterval;
            return interval < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : interval;
        }

        private void RaiseSnapshotUpdated(RoomListSnapshot snapshot, RoomListDiff diff)
        {
            Action<RoomListSnapshot, RoomListDiff> handlers = SnapshotUpdated;
            if (handlers == null)
                return;

            Delegate[] list = handlers.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try
                {
                    ((Action<RoomListSnapshot, RoomListDiff>)list[i]).Invoke(snapshot, diff);
                }
                catch (Exception ex)
                {
                    LogManager.Write($"[RoomListService] SnapshotUpdated handler failed: {ex}");
                }
            }
        }

        private void RaiseFetchFailed(Exception error, TimeSpan retryDelay)
        {
            Action<Exception, TimeSpan> handlers = FetchFailed;
            if (handlers == null)
                return;

            Delegate[] list = handlers.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try
                {
                    ((Action<Exception, TimeSpan>)list[i]).Invoke(error, retryDelay);
                }
                catch (Exception ex)
                {
                    LogManager.Write($"[RoomListService] FetchFailed handler failed: {ex}");
                }
            }
        }

        private static void SafeCancel(CancellationTokenSource cts)
        {
            if (cts == null)
                return;

            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already exited and disposed in PollLoopAsync.
            }
        }
    }

    public static class RoomListService
    {
        private static readonly RoomListEngine DefaultEngine = new RoomListEngine(new FateAnotherRoomProvider());

        public static event Action<RoomListSnapshot, RoomListDiff> SnapshotUpdated
        {
            add => DefaultEngine.SnapshotUpdated += value;
            remove => DefaultEngine.SnapshotUpdated -= value;
        }

        public static event Action<Exception, TimeSpan> FetchFailed
        {
            add => DefaultEngine.FetchFailed += value;
            remove => DefaultEngine.FetchFailed -= value;
        }

        public static RoomListSnapshot LatestSnapshot => DefaultEngine.LatestSnapshot;

        public static void StartPolling() => DefaultEngine.StartPolling();

        public static void StopPolling() => DefaultEngine.StopPolling();

        public static void Shutdown() => DefaultEngine.Shutdown();

        public static Task<RoomListSnapshot> GetSnapshotAsync(TimeSpan maxAge, CancellationToken ct = default)
            => DefaultEngine.GetSnapshotAsync(maxAge, ct);

        public static Task<RoomListSnapshot> RefreshNowAsync(CancellationToken ct = default)
            => DefaultEngine.RefreshNowAsync(ct);

        public static RoomListDiff ComputeDiff(
            RoomListSnapshot previous,
            RoomListSnapshot current,
            bool isReconnectRecovery = false)
            => RoomListEngine.ComputeDiff(previous, current, isReconnectRecovery);
    }
}
