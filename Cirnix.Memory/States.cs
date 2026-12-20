using System;

using static Cirnix.Memory.Component;
using static Cirnix.Memory.Message;

namespace Cirnix.Memory
{

    public static class States
    {
        private static readonly byte[] ChatStartPattern = { 0x6D, 0x6F };
        private static readonly byte[] OsTcpSearchPattern = { 0x4C, 0x7F, 0x65, 7, 0x4C };
        internal static IntPtr OsTcpOffset = IntPtr.Zero;

        static States()
        {
            WarcraftReset += () => OsTcpOffset = IntPtr.Zero;
        }

        public static bool IsLobbyList
        {
            get
            {
                if (CEditBoxOffset == IntPtr.Zero) return false;
                if (!TryReadInt16(CEditBoxOffset + 0x6E6, out short marker)) return false;
                // Little-endian { 0x6D, 0x6F } == 0x6F6D
                return marker == (ChatStartPattern[0] | (ChatStartPattern[1] << 8));
            }
        }

        public static bool TryIsChatBoxOpen(out bool isOpen)
        {
            isOpen = false;
            if (GameDllOffset == IntPtr.Zero) return false;
            if (!TryReadByte(GameDllOffset + 0xD04FEC, out byte value)) return false;
            isOpen = value != 0;
            return true;
        }

        public static bool IsChatBoxOpen => TryIsChatBoxOpen(out bool isOpen) && isOpen;

        public static MusicState CurrentMusicState
        {
            get
            {
                if (GameDllOffset == IntPtr.Zero) return MusicState.None;
                if (!TryReadInt64(GameDllOffset + 0xD32318, out long packed))
                    return MusicState.None;
                int a = unchecked((int)packed);
                int b = unchecked((int)(packed >> 32));
                if (a == 2 && b == 2) return MusicState.Offline;
                if (a == 16 && b == 10) return MusicState.BattleNet;
                if (a == 4 && b == 4) return MusicState.InGameDefault;
                if (a == 1 && b == 1) return MusicState.InGameCustom;
                if (a == 0 && b == 0) return MusicState.Stopped;
                return MusicState.None;
            }
        }

        public static bool IsInGame
        {
            get
            {
                MusicState state = CurrentMusicState;
                return state == MusicState.InGameDefault || state == MusicState.InGameCustom || state == MusicState.Stopped;
            }
        }

        /// <summary>
        /// Returns true ONLY when Warcraft III is attached, memory read succeeds,
        /// and music/game state is confirmed active gameplay (excluding Stopped,
        /// unknown/None, lobby, channel, and loading states).
        /// </summary>
        public static bool IsConfirmedInActiveGame()
        {
            if (!Warcraft3Info.IsAttached || GameDllOffset == IntPtr.Zero)
                return false;
            MusicState state = CurrentMusicState;
            return state == MusicState.InGameDefault || state == MusicState.InGameCustom;
        }

        private static bool GetOsTcpOffset()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                OsTcpOffset = IntPtr.Zero;
                return false;
            }
            return TryResolveCachedNode(ref OsTcpOffset, StormDllOffset + 0x58160, OsTcpSearchPattern);
        }

        public static bool TryGetPlayerCount(out int count)
        {
            count = -1;
            if (!GetOsTcpOffset()) return false;
            if (!TryReadInt32(OsTcpOffset + 0x340, out int raw) || raw < 0)
                return false;
            count = raw;
            return true;
        }

        public static int PlayerCount => TryGetPlayerCount(out int count) ? count : -1;

        public static bool IsHostPlayer
        {
            get
            {
                if (!GetOsTcpOffset()) return false;
                return TryReadInt32(OsTcpOffset + 0x214, out int value) && value == 2;
            }
        }
    }
}
