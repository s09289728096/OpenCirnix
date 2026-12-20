using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Cirnix.Global.ServerStatus
{
    public enum RoomSource
    {
        Bot,
        Pvpgn
    }

    public enum RoomPhase
    {
        Lobby,
        Full,
        Loading,
        Playing,
        Unknown
    }

    public sealed class RoomPlayer
    {
        public string Name { get; }
        public bool IsObserver { get; }
        public bool IsReconnecting { get; }
        public string DisplayName { get; }

        public RoomPlayer(string name, bool isObserver = false, bool isReconnecting = false)
        {
            Name = name ?? string.Empty;
            IsObserver = isObserver;
            IsReconnecting = isReconnecting;
            DisplayName = FormatDisplayName(Name, IsObserver, IsReconnecting);
        }

        private static string FormatDisplayName(string name, bool isObserver, bool isReconnecting)
        {
            if (!isObserver && !isReconnecting)
                return name;

            string display = name;
            if (isObserver)
                display = display.Length > 0 ? display + " (OB)" : "(OB)";
            if (isReconnecting)
                display = display.Length > 0 ? display + " [RC]" : "[RC]";
            return display;
        }

        public bool ContentEquals(RoomPlayer other)
        {
            if (ReferenceEquals(this, other)) return true;
            if (ReferenceEquals(other, null)) return false;
            return string.Equals(Name, other.Name, StringComparison.Ordinal)
                && IsObserver == other.IsObserver
                && IsReconnecting == other.IsReconnecting;
        }

        public override string ToString() => DisplayName;
    }

    public sealed class BotStatus
    {
        public string Name { get; }
        public bool IsOnline { get; }
        public int GameCount { get; }

        public BotStatus(string name, bool isOnline, int gameCount)
        {
            Name = name ?? string.Empty;
            IsOnline = isOnline;
            GameCount = gameCount < 0 ? 0 : gameCount;
        }
    }

    public sealed class RoomEntry
    {
        private static readonly char[] PathSeparators = { '\\', '/' };
        private static readonly IReadOnlyList<RoomPlayer> EmptyPlayers = Array.Empty<RoomPlayer>();

        public string RoomKey { get; }
        public bool HasWeakIdentity { get; }
        public RoomSource Source { get; }
        public string BotName { get; }
        public string RoomId { get; }
        public string Name { get; }
        public string MapFileName { get; }
        public string MapNameWithoutExtension { get; }
        public RoomPhase Phase { get; }
        public bool IsJoinable => Phase == RoomPhase.Lobby;
        public int CurrentPlayers { get; }
        public int? MaxPlayers { get; }
        public int OpenSlots { get; }
        public IReadOnlyList<RoomPlayer> Players { get; }
        public bool HasPlayerRoster => Source == RoomSource.Bot;
        public DateTimeOffset? CreatedAtUtc { get; }
        public DateTimeOffset? StartedAtUtc { get; }
        public string HostDisplay { get; }
        public bool IsStale { get; }

        public RoomEntry(
            string roomKey,
            RoomSource source,
            string botName,
            string roomId,
            string name,
            string mapFileName,
            RoomPhase phase,
            int currentPlayers,
            int? maxPlayers,
            int openSlots,
            IReadOnlyList<RoomPlayer> players,
            DateTimeOffset? createdAtUtc,
            DateTimeOffset? startedAtUtc,
            string hostDisplay,
            bool hasWeakIdentity = false,
            bool isStale = false)
        {
            RoomKey = roomKey ?? string.Empty;
            HasWeakIdentity = hasWeakIdentity;
            Source = source;
            BotName = botName ?? string.Empty;
            RoomId = roomId ?? string.Empty;
            Name = name ?? string.Empty;
            MapFileName = ExtractMapFileName(mapFileName);
            MapNameWithoutExtension = StripExtension(MapFileName);
            Phase = phase;
            CurrentPlayers = currentPlayers < 0 ? 0 : currentPlayers;
            MaxPlayers = maxPlayers;
            OpenSlots = openSlots < 0 ? 0 : openSlots;
            Players = FreezePlayers(players);
            CreatedAtUtc = createdAtUtc;
            StartedAtUtc = startedAtUtc;
            HostDisplay = !string.IsNullOrEmpty(hostDisplay)
                ? hostDisplay
                : ComputeHostDisplay(source, BotName, Players);
            IsStale = isStale;
        }

        public TimeSpan? GetElapsedTime(DateTimeOffset referenceUtc)
        {
            if (Phase != RoomPhase.Playing || !StartedAtUtc.HasValue)
                return null;

            TimeSpan elapsed = referenceUtc - StartedAtUtc.Value;
            return elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
        }

        public RoomEntry WithStale(bool isStale)
        {
            if (IsStale == isStale)
                return this;

            return new RoomEntry(
                RoomKey,
                Source,
                BotName,
                RoomId,
                Name,
                MapFileName,
                Phase,
                CurrentPlayers,
                MaxPlayers,
                OpenSlots,
                Players,
                CreatedAtUtc,
                StartedAtUtc,
                HostDisplay,
                HasWeakIdentity,
                isStale);
        }

        public bool ContentEquals(RoomEntry other)
        {
            if (ReferenceEquals(this, other)) return true;
            if (ReferenceEquals(other, null)) return false;

            if (Source != other.Source
                || HasWeakIdentity != other.HasWeakIdentity
                || Phase != other.Phase
                || CurrentPlayers != other.CurrentPlayers
                || MaxPlayers != other.MaxPlayers
                || OpenSlots != other.OpenSlots
                || CreatedAtUtc != other.CreatedAtUtc
                || StartedAtUtc != other.StartedAtUtc
                || !string.Equals(RoomKey, other.RoomKey, StringComparison.Ordinal)
                || !string.Equals(BotName, other.BotName, StringComparison.Ordinal)
                || !string.Equals(RoomId, other.RoomId, StringComparison.Ordinal)
                || !string.Equals(Name, other.Name, StringComparison.Ordinal)
                || !string.Equals(MapFileName, other.MapFileName, StringComparison.Ordinal)
                || !string.Equals(HostDisplay, other.HostDisplay, StringComparison.Ordinal))
            {
                return false;
            }

            if (Players.Count != other.Players.Count)
                return false;

            for (int i = 0; i < Players.Count; i++)
            {
                if (!Players[i].ContentEquals(other.Players[i]))
                    return false;
            }

            return true;
        }

        public static string ExtractMapFileName(string rawMap)
        {
            if (string.IsNullOrWhiteSpace(rawMap))
                return string.Empty;

            string trimmed = rawMap.Trim();
            int sepIndex = trimmed.LastIndexOfAny(PathSeparators);
            return sepIndex >= 0 ? trimmed.Substring(sepIndex + 1) : trimmed;
        }

        public static string StripExtension(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
                return string.Empty;

            int dotIndex = fileName.LastIndexOf('.');
            return dotIndex > 0 ? fileName.Substring(0, dotIndex) : fileName;
        }

        public static string ComputeHostDisplay(RoomSource source, string botName, IReadOnlyList<RoomPlayer> players)
        {
            if (players != null && players.Count > 0)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    RoomPlayer p = players[i];
                    if (p != null && !p.IsObserver && !string.IsNullOrEmpty(p.Name))
                        return p.Name;
                }

                for (int i = 0; i < players.Count; i++)
                {
                    RoomPlayer p = players[i];
                    if (p != null && !string.IsNullOrEmpty(p.Name))
                        return p.Name;
                }
            }

            if (source == RoomSource.Bot && !string.IsNullOrEmpty(botName))
                return botName;

            return source == RoomSource.Pvpgn ? "PvPGN" : string.Empty;
        }

        private static IReadOnlyList<RoomPlayer> FreezePlayers(IReadOnlyList<RoomPlayer> players)
        {
            if (players == null || players.Count == 0)
                return EmptyPlayers;

            if (players is ReadOnlyCollection<RoomPlayer>)
                return players;

            RoomPlayer[] copy = new RoomPlayer[players.Count];
            for (int i = 0; i < players.Count; i++)
                copy[i] = players[i];
            return new ReadOnlyCollection<RoomPlayer>(copy);
        }
    }

    public sealed class RoomListSnapshot
    {
        private static readonly IReadOnlyList<RoomEntry> EmptyRooms = Array.Empty<RoomEntry>();
        private static readonly IReadOnlyList<BotStatus> EmptyBots = Array.Empty<BotStatus>();

        public DateTimeOffset FetchedAtUtc { get; }
        public DateTimeOffset ServerTimeUtc { get; }
        public string ProviderId { get; }
        public string ProviderDisplayName { get; }
        public IReadOnlyList<RoomEntry> Rooms { get; }
        public IReadOnlyList<BotStatus> Bots { get; }
        public bool PvpgnError { get; }
        public bool PvpgnStale { get; }
        public bool BotsStale { get; }
        public int? TotalOnlineUsers { get; }

        public RoomListSnapshot(
            DateTimeOffset fetchedAtUtc,
            DateTimeOffset serverTimeUtc,
            string providerId,
            string providerDisplayName,
            IReadOnlyList<RoomEntry> rooms,
            IReadOnlyList<BotStatus> bots,
            bool pvpgnError = false,
            bool pvpgnStale = false,
            bool botsStale = false,
            int? totalOnlineUsers = null)
        {
            FetchedAtUtc = fetchedAtUtc;
            ServerTimeUtc = serverTimeUtc;
            ProviderId = providerId ?? string.Empty;
            ProviderDisplayName = providerDisplayName ?? string.Empty;
            Rooms = FreezeList(rooms, EmptyRooms);
            Bots = FreezeList(bots, EmptyBots);
            PvpgnError = pvpgnError;
            PvpgnStale = pvpgnStale;
            BotsStale = botsStale;
            TotalOnlineUsers = totalOnlineUsers;
        }

        public RoomListSnapshot WithFetchedAt(DateTimeOffset fetchedAtUtc)
        {
            return new RoomListSnapshot(
                fetchedAtUtc,
                ServerTimeUtc,
                ProviderId,
                ProviderDisplayName,
                Rooms,
                Bots,
                PvpgnError,
                PvpgnStale,
                BotsStale,
                TotalOnlineUsers);
        }

        private static IReadOnlyList<T> FreezeList<T>(IReadOnlyList<T> items, IReadOnlyList<T> empty)
        {
            if (items == null || items.Count == 0)
                return empty;

            if (items is ReadOnlyCollection<T>)
                return items;

            T[] copy = new T[items.Count];
            for (int i = 0; i < items.Count; i++)
                copy[i] = items[i];
            return new ReadOnlyCollection<T>(copy);
        }
    }

    public sealed class RoomListDiff
    {
        private static readonly IReadOnlyList<RoomEntry> EmptyRooms = Array.Empty<RoomEntry>();

        public bool IsInitialSnapshot { get; }
        public bool IsReconnectRecovery { get; }
        public IReadOnlyList<RoomEntry> Added { get; }
        public IReadOnlyList<RoomEntry> Updated { get; }
        public IReadOnlyList<RoomEntry> Removed { get; }
        public bool HasChanges => Added.Count > 0 || Updated.Count > 0 || Removed.Count > 0;

        public RoomListDiff(
            bool isInitialSnapshot,
            bool isReconnectRecovery,
            IReadOnlyList<RoomEntry> added,
            IReadOnlyList<RoomEntry> updated,
            IReadOnlyList<RoomEntry> removed)
        {
            IsInitialSnapshot = isInitialSnapshot;
            IsReconnectRecovery = isReconnectRecovery;
            Added = FreezeRooms(added);
            Updated = FreezeRooms(updated);
            Removed = FreezeRooms(removed);
        }

        private static IReadOnlyList<RoomEntry> FreezeRooms(IReadOnlyList<RoomEntry> items)
        {
            if (items == null || items.Count == 0)
                return EmptyRooms;

            if (items is ReadOnlyCollection<RoomEntry>)
                return items;

            RoomEntry[] copy = new RoomEntry[items.Count];
            for (int i = 0; i < items.Count; i++)
                copy[i] = items[i];
            return new ReadOnlyCollection<RoomEntry>(copy);
        }
    }
}
