using System;

using static Cirnix.Memory.Component;

namespace Cirnix.Memory
{
    public static class ControlDelay
    {
        private static readonly byte[] SearchPattern = { 0xC0, 0xD6, 0xDB, 0x68, 0xC0 };
        private static IntPtr _nodeOffset = IntPtr.Zero;
        internal static IntPtr Offset = IntPtr.Zero;

        static ControlDelay()
        {
            WarcraftReset += () =>
            {
                _nodeOffset = IntPtr.Zero;
                Offset = IntPtr.Zero;
            };
        }

        private static bool GetOffset()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                _nodeOffset = IntPtr.Zero;
                Offset = IntPtr.Zero;
                return false;
            }
            if (TryResolveCachedNode(ref _nodeOffset, StormDllOffset + 0x58330, SearchPattern))
            {
                Offset = _nodeOffset + 0x2F0;
                return true;
            }
            Offset = IntPtr.Zero;
            return false;
        }

        public static int GameDelay
        {
            get
            {
                if (!GetOffset() || Offset == IntPtr.Zero)
                    return -1;
                if (TryReadInt32(Offset, out int num) && num >= 0 && num <= 0x230)
                    return num;
                return -1;
            }
            set
            {
                if (!GetOffset() || Offset == IntPtr.Zero) return;
                byte[] bytes = BitConverter.GetBytes(value);
                for (int i = 0; i <= 0x440; i += 0x220)
                    for (int j = 0; j <= 4; j += 4)
                        Patch(Offset + i + j, bytes);
            }
        }
    }
}
