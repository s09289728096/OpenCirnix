using System;
using System.Runtime.InteropServices;
using static Cirnix.KeyHook.Component;

namespace Cirnix.KeyHook
{
    internal static class NativeMethods
    {
        internal const uint GMEM_MOVEABLE = 0x0002;
        internal const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        internal const uint WINEVENT_OUTOFCONTEXT = 0x0000;

        internal delegate void WinEventDelegate
        (
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime
        );

        [DllImport("user32")]
        internal static extern IntPtr CallNextHookEx
        (
            IntPtr hhk,
            int nCode,
            int wParam,
            ref KBDLLHOOKSTRUCT lParam
        );

        [DllImport("user32", SetLastError = true)]
        internal static extern IntPtr SetWindowsHookEx
        (
            int idHook,
            LowLevelKeyboardProc lpfn,
            IntPtr hMod,
            uint dwThreadId
        );

        [DllImport("user32", SetLastError = true)]
        internal static extern IntPtr SetWinEventHook
        (
            uint eventMin,
            uint eventMax,
            IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc,
            uint idProcess,
            uint idThread,
            uint dwFlags
        );

        [DllImport("user32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnhookWinEvent
        (
            IntPtr hWinEventHook
        );

        [DllImport("user32")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("kernel32", CharSet = CharSet.Auto, SetLastError = true)]
        internal static extern IntPtr GetModuleHandle
        (
            string lpModuleName
        );

        [DllImport("user32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnhookWindowsHookEx
        (
            IntPtr hhk
        );

        [DllImport("user32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsClipboardFormatAvailable
        (
            uint format
        );

        [DllImport("user32", SetLastError = true)]
        internal static extern uint EnumClipboardFormats
        (
            uint format
        );

        [DllImport("user32", SetLastError = true)]
        internal static extern IntPtr GetClipboardData
        (
            uint uFormat
        );

        [DllImport("user32", SetLastError = true)]
        internal static extern IntPtr SetClipboardData
        (
            uint uFormat,
            IntPtr hMem
        );

        [DllImport("user32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenClipboard
        (
            IntPtr hWndNewOwner
        );

        [DllImport("user32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EmptyClipboard();

        [DllImport("user32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseClipboard();

        [DllImport("user32")]
        internal static extern uint GetClipboardSequenceNumber();

        [DllImport("kernel32", SetLastError = true)]
        internal static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32", SetLastError = true)]
        internal static extern IntPtr GlobalFree(IntPtr hMem);

        [DllImport("kernel32", SetLastError = true)]
        internal static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32", SetLastError = true)]
        internal static extern UIntPtr GlobalSize(IntPtr hMem);

        [DllImport("user32", CharSet = CharSet.Auto)]
        internal static extern IntPtr SetClipboardViewer(IntPtr hWndNewViewer);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ChangeClipboardChain(IntPtr hWndRemove, IntPtr hWndNewNext);
    }
}
