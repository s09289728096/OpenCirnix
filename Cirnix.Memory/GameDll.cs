using System;

using static Cirnix.Global.NativeMethods;
using static Cirnix.Memory.Component;

namespace Cirnix.Memory
{
    public static class GameDll
    {
        public static bool HPView {
            get {
                if (GameDllOffset == IntPtr.Zero) return false;
                return TryReadByte(GameDllOffset + 0xAAF3C2, out byte val) && val == 0;
            }
            set {
                if (GameDllOffset == IntPtr.Zero) return;
                Patch(GameDllOffset + 0xAAF3C2, value ? new byte[] { 0 } : new byte[] { 0x20 });
            }
        }

        public static float StartDelay {
            get {
                if (GameDllOffset == IntPtr.Zero) return -1f;
                return TryReadSingle(GameDllOffset + 0x324146, out float val) ? val : -1f;
            }
            set {
                if (GameDllOffset == IntPtr.Zero) return;
                Patch(GameDllOffset + 0x324146, BitConverter.GetBytes(value));
            }
        }

        public static float RefreshCooldown {
            get {
                if (GameDllOffset == IntPtr.Zero) return -1f;
                return TryReadSingle(GameDllOffset + 0x310C07, out float val) ? val : -1f;
            }
            set {
                if (GameDllOffset == IntPtr.Zero) return;
                Patch(GameDllOffset + 0x310C07, BitConverter.GetBytes(value));
            }
        }

        public static bool ColorfulChat {
            get {
                if (GameDllOffset == IntPtr.Zero) return false;
                return TryReadByte(GameDllOffset + 0x1518C0, out byte val) && val == 0xE9;
            }
            set {
                if (GameDllOffset == IntPtr.Zero) return;
                Patch(GameDllOffset + 0x1518C0, value ? new byte[] { 0xE9, 0x9B, 0x00, 0x00, 0x00, 0x90, 0x90, 0x90, 0x90 }
                                                      : new byte[] { 0x83, 0xF8, 0x03, 0x0F, 0x87, 0x97, 0x00, 0x00, 0x00 });
                Patch(GameDllOffset + 0x1D00E0, value ? new byte[] { 0x44, 0x24, 0x18, 0x5E, 0x5B, 0x5D, 0xC2, 0x18, 0x00 }
                                                      : new byte[] { 0xC6, 0x5E, 0x5B, 0x5D, 0xC2, 0x18, 0x00, 0xCC, 0xCC });
            }
        }

        #region [    Camera Settings    ]
        public static void CameraInit()
        {
            if (!Message.GetSelectedReceiveStatus()) return;
            IntPtr hWnd = Warcraft3Info.MainWindowHandle;
            if (hWnd == IntPtr.Zero) return;
            PostMessage(hWnd, 0x100, 27, 0);
            PostMessage(hWnd, 0x101, 27, 0);
            PostMessage(hWnd, 0x100, 46, 0);
            PostMessage(hWnd, 0x101, 46, 0);
        }
        public static float CameraDistance {
            get {
                if (GameDllOffset == IntPtr.Zero) return -1f;
                return TryReadSingle(GameDllOffset + 0xA8F300, out float val) ? val : -1f;
            }
            set {
                if (GameDllOffset == IntPtr.Zero) return;
                Patch(GameDllOffset + 0xA8F300, BitConverter.GetBytes(value));
            }
        }
        public static float CameraAngleX {
            get {
                if (GameDllOffset == IntPtr.Zero) return -1f;
                return TryReadSingle(GameDllOffset + 0xA8F2D0, out float val) ? val : -1f;
            }
            set {
                if (GameDllOffset == IntPtr.Zero) return;
                Patch(GameDllOffset + 0xA8F2D0, BitConverter.GetBytes(value));
            }
        }
        public static float CameraAngleY {
            get {
                if (GameDllOffset == IntPtr.Zero) return -1f;
                return TryReadSingle(GameDllOffset + 0xA8F2F0, out float val) ? val : -1f;
            }
            set {
                if (GameDllOffset == IntPtr.Zero) return;
                Patch(GameDllOffset + 0xA8F2F0, BitConverter.GetBytes(value));
            }
        }
        #endregion
    }
}