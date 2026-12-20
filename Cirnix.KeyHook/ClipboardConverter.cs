using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using static Cirnix.Global.Globals;
using static Cirnix.KeyHook.NativeMethods;

namespace Cirnix.KeyHook
{
    public static class ClipboardConverter
    {
        private const uint CF_TEXT = 1;
        private const uint CF_OEMTEXT = 7;
        private const uint CF_UNICODETEXT = 13;
        private const uint CF_LOCALE = 16;

        private const int MaxClipboardBytes = 1024 * 1024;
        private const int MaxWar3Utf8BytesIncludingNull = 0x7F;

        private static volatile bool _isUtf8 = false;
        private static IntPtr _ownerHwnd = IntPtr.Zero;
        private static int _isSelfUpdating = 0;
        private static uint _lastSelfSequence = 0;
        private static volatile bool _hasSelfSequence = false;

        public static bool IsUTF8
        {
            get => _isUtf8;
            set => _isUtf8 = Global.Settings.IsFixClipboard && value;
        }

        public static bool IsBusy = false;
        public static IntPtr ChainedWnd;

        public static void InitializeOwner(IntPtr ownerHwnd)
        {
            _ownerHwnd = ownerHwnd;
        }

        private static IntPtr ResolveOwnerHwnd()
        {
            IntPtr owner = _ownerHwnd;
            return owner != IntPtr.Zero ? owner : GlobalHandle;
        }

        public static bool ShouldSuppressDrawClipboard()
        {
            if (IsBusy || Volatile.Read(ref _isSelfUpdating) != 0)
                return true;
            if (_hasSelfSequence && GetClipboardSequenceNumber() == _lastSelfSequence)
                return true;
            return false;
        }

        public static byte[] EncodeUtf8WithNull(string text, int maxBytesIncludingNull = MaxWar3Utf8BytesIncludingNull)
        {
            if (string.IsNullOrEmpty(text) || maxBytesIncludingNull <= 1)
                return new byte[] { 0 };

            int maxPayloadBytes = maxBytesIncludingNull - 1;
            int totalBytes = Encoding.UTF8.GetByteCount(text);
            int payloadBytes = totalBytes;
            int charCount = text.Length;

            if (totalBytes > maxPayloadBytes)
            {
                payloadBytes = 0;
                charCount = 0;
                while (charCount < text.Length)
                {
                    char c = text[charCount];
                    bool isSurrogatePair = char.IsHighSurrogate(c)
                        && charCount + 1 < text.Length
                        && char.IsLowSurrogate(text[charCount + 1]);
                    int step = isSurrogatePair ? 2 : 1;
                    int nextBytes = isSurrogatePair ? 4 : (c <= 0x7F ? 1 : (c <= 0x7FF ? 2 : 3));
                    if (payloadBytes + nextBytes > maxPayloadBytes)
                        break;
                    payloadBytes += nextBytes;
                    charCount += step;
                }
            }

            byte[] buffer = new byte[payloadBytes + 1];
            if (charCount > 0)
                Encoding.UTF8.GetBytes(text, 0, charCount, buffer, 0);
            buffer[payloadBytes] = 0;
            return buffer;
        }

        /// <summary>
        /// Checks whether the currently open clipboard contains only plain-text
        /// formats (CF_TEXT, CF_OEMTEXT, CF_UNICODETEXT, CF_LOCALE).
        /// Caller must hold OpenClipboard.
        /// </summary>
        private static bool IsPlainTextOnlyClipboardOpen()
        {
            bool hasText = false;
            uint format = EnumClipboardFormats(0);
            while (format != 0)
            {
                switch (format)
                {
                    case CF_TEXT:
                    case CF_UNICODETEXT:
                        hasText = true;
                        break;
                    case CF_OEMTEXT:
                    case CF_LOCALE:
                        break;
                    default:
                        return false;
                }
                format = EnumClipboardFormats(format);
            }
            return hasText;
        }

        public static bool IsPlainTextOnlyClipboard()
        {
            IntPtr owner = ResolveOwnerHwnd();
            if (!OpenClipboard(owner)) return false;
            try
            {
                return IsPlainTextOnlyClipboardOpen();
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static string GetUTF8Text()
        {
            if (!IsClipboardFormatAvailable(CF_TEXT))
                return null;

            IntPtr owner = ResolveOwnerHwnd();
            if (!OpenClipboard(owner))
                return null;

            try
            {
                if (!IsPlainTextOnlyClipboardOpen())
                    return null;

                IntPtr hGlob = GetClipboardData(CF_TEXT);
                if (hGlob == IntPtr.Zero)
                    return null;

                ulong rawSize = GlobalSize(hGlob).ToUInt64();
                if (rawSize == 0)
                    return null;

                int size = (int)Math.Min(rawSize, (ulong)MaxClipboardBytes);
                IntPtr lptstr = GlobalLock(hGlob);
                if (lptstr == IntPtr.Zero)
                    return null;

                try
                {
                    byte[] buffer = new byte[size];
                    Marshal.Copy(lptstr, buffer, 0, size);
                    int nullIdx = Array.IndexOf(buffer, (byte)0);
                    int strLen = nullIdx >= 0 ? nullIdx : size;
                    return strLen == 0 ? string.Empty : Encoding.UTF8.GetString(buffer, 0, strLen);
                }
                finally
                {
                    GlobalUnlock(hGlob);
                }
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static void SetUTF8Text(string text)
        {
            TrySetUTF8Text(text, onlyIfPlainText: false);
        }

        public static bool TrySetUTF8Text(string text, bool onlyIfPlainText = true)
        {
            if (string.IsNullOrEmpty(text))
                return false;

            IntPtr owner = ResolveOwnerHwnd();
            if (owner == IntPtr.Zero)
                return false;

            if (Interlocked.CompareExchange(ref _isSelfUpdating, 1, 0) != 0)
                return false;

            bool previousBusy = IsBusy;
            IsBusy = true;
            try
            {
                if (!OpenClipboard(owner))
                    return false;

                bool didModify = false;
                try
                {
                    if (onlyIfPlainText && !IsPlainTextOnlyClipboardOpen())
                        return false;

                    if (!EmptyClipboard())
                        return false;
                    didModify = true;

                    // Preserve full Unicode text in CF_UNICODETEXT alongside truncated UTF-8 CF_TEXT for WC3.
                    int utf16PayloadBytes = Encoding.Unicode.GetByteCount(text);
                    byte[] utf16Bytes = new byte[utf16PayloadBytes + 2];
                    Encoding.Unicode.GetBytes(text, 0, text.Length, utf16Bytes, 0);
                    if (!TrySetGlobalData(CF_UNICODETEXT, utf16Bytes))
                        return false;

                    byte[] utf8Bytes = EncodeUtf8WithNull(text, MaxWar3Utf8BytesIncludingNull);
                    return TrySetGlobalData(CF_TEXT, utf8Bytes);
                }
                finally
                {
                    CloseClipboard();
                    if (didModify)
                    {
                        _lastSelfSequence = GetClipboardSequenceNumber();
                        _hasSelfSequence = true;
                    }
                }
            }
            finally
            {
                IsBusy = previousBusy;
                Volatile.Write(ref _isSelfUpdating, 0);
            }
        }

        private static bool TrySetGlobalData(uint format, byte[] data)
        {
            IntPtr hMem = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)data.Length);
            if (hMem == IntPtr.Zero)
                return false;

            bool locked = false;
            bool transferred = false;
            try
            {
                IntPtr ptr = GlobalLock(hMem);
                if (ptr == IntPtr.Zero)
                    return false;
                locked = true;
                Marshal.Copy(data, 0, ptr, data.Length);
                GlobalUnlock(hMem);
                locked = false;

                if (SetClipboardData(format, hMem) != IntPtr.Zero)
                {
                    transferred = true;
                    return true;
                }
                return false;
            }
            finally
            {
                if (locked)
                    GlobalUnlock(hMem);
                if (!transferred)
                    GlobalFree(hMem);
            }
        }

        public static void FixStart()
        {
            IntPtr owner = ResolveOwnerHwnd();
            if (owner == IntPtr.Zero) return;
            ChainedWnd = SetClipboardViewer(owner);
        }

        public static void FixEnd()
        {
            IntPtr owner = ResolveOwnerHwnd();
            IntPtr next = ChainedWnd;
            ChainedWnd = IntPtr.Zero;
            if (owner != IntPtr.Zero && next != IntPtr.Zero)
                ChangeClipboardChain(owner, next);
        }
    }
}