using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Cirnix.Global;

using static Cirnix.Global.Globals;
using static Cirnix.Global.NativeMethods;
using static Cirnix.Memory.Component;

namespace Cirnix.Memory
{
    public static class Message
    {
        internal const int ChatBufferCapacity = 0x100;

        private static readonly byte[] MessageSearchPattern = { 0x94, 0x28, 0x49, 0x65, 0x94 };
        private static readonly byte[] MessageAdditionalPattern = { 0x65, 0x9B, 3, 0x36, 0x65 };
        private static readonly byte[] SelectedReceiverPattern = { 0xD3, 0xAF, 0x2A, 0x26, 0xD3 }; // 0x260
        private static readonly byte[] TargetReceiverPattern = { 0xB0, 0x32, 0x5B, 0x2C, 0xB0 }; // 0x2A8
        private static IntPtr _selectedReceiverNode = IntPtr.Zero;
        private static IntPtr _targetReceiverNode = IntPtr.Zero;

        internal static IntPtr CEditBoxOffset = IntPtr.Zero;
        internal static IntPtr MessageOffset = IntPtr.Zero;
        internal static IntPtr SelectedReceiverOffset = IntPtr.Zero;
        internal static IntPtr TargetReceiverOffset = IntPtr.Zero;
        private static byte chatTarget = 0;
        private static ChatMode chatMode = ChatMode.Team;
        private static readonly byte[] Stack = new byte[ChatBufferCapacity];

        [ThreadStatic]
        private static byte[] _messageReadBuffer;

        static Message()
        {
            WarcraftReset += () =>
            {
                _selectedReceiverNode = IntPtr.Zero;
                _targetReceiverNode = IntPtr.Zero;
                CEditBoxOffset = IntPtr.Zero;
                MessageOffset = IntPtr.Zero;
                SelectedReceiverOffset = IntPtr.Zero;
                TargetReceiverOffset = IntPtr.Zero;
            };
        }

        internal static bool GetOffset()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                CEditBoxOffset = IntPtr.Zero;
                return false;
            }
            return TryResolveCachedNode(ref CEditBoxOffset, StormDllOffset + 0x58280, MessageSearchPattern);
        }

        public static string GetMessage()
        {
            if (!GetOffset())
            {
                CEditBoxOffset = IntPtr.Zero;
                return null;
            }

            byte[] buffer = _messageReadBuffer;
            if (buffer == null || buffer.Length < ChatBufferCapacity)
            {
                buffer = new byte[ChatBufferCapacity];
                _messageReadBuffer = buffer;
            }

            IntPtr addr = CEditBoxOffset + 0x88 + (Settings.IsAutoFrequency ? 0 : 0x110 * Settings.ChatFrequency);
            MessageOffset = addr;
            if (TryReadBytes(addr, buffer, ChatBufferCapacity))
                return ConvertToString(buffer);

            CEditBoxOffset = IntPtr.Zero;
            return null;
        }

        /// <summary>
        /// Decodes a WC3 chat buffer while preserving leading-NUL command detection
        /// (Commands.cs relies on byte[0] == '\0' followed by command text).
        /// Returns null when the buffer is empty ([0] == 0 and [1] == 0).
        /// </summary>
        internal static string ConvertToString(byte[] buffer)
        {
            if (buffer == null || buffer.Length == 0) return null;
            if (buffer.Length == 1)
                return buffer[0] == 0 ? null : Encoding.UTF8.GetString(buffer, 0, 1);

            int length = buffer.Length - 1;
            for (int i = 1; i < buffer.Length; i++)
            {
                if (buffer[i] != 0) continue;
                length = i;
                if (length == 1 && buffer[0] == 0) return null;
                break;
            }
            return Encoding.UTF8.GetString(buffer, 0, length);
        }

        internal static byte[] EncodeNullTerminatedUtf8(string text, int maxBytesIncludingNull)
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

        public static async Task DetectChatFrequency()
        {
            if (!GetOffset()) return;
            long expectedGen = Warcraft3Info.Generation;
            byte[] bytes = EncodeNullTerminatedUtf8(
                $"\x1{Theme.MsgTitleColor}{Theme.MsgTitle} {Theme.MsgColor}{Locale.T("Memory.Message.DetectingChatFrequency")}",
                ChatBufferCapacity);

            IntPtr baseEdit = CEditBoxOffset + 0x88;
            for (int i = 0; i < 20; i++)
                TryWriteBytes(baseEdit + 0x110 * i, bytes, bytes.Length);

            ApplyChat(false);
            await Task.Delay(200).ConfigureAwait(false);

            if (!Warcraft3Info.IsAttached || Warcraft3Info.Generation != expectedGen || CEditBoxOffset == IntPtr.Zero) return;
            baseEdit = CEditBoxOffset + 0x88;
            byte[] zero = { 0 };
            for (int i = 0; i < 20; i++)
            {
                if (TryReadByte(baseEdit + 0x110 * i, out byte first) && first == 0)
                {
                    Settings.ChatFrequency = i;
                    for (int j = 0; j < 20; j++)
                        TryWriteBytes(baseEdit + 0x110 * j, zero, 1);
                    return;
                }
            }
        }

        public static bool GetSelectedReceiveStatus()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                _selectedReceiverNode = IntPtr.Zero;
                SelectedReceiverOffset = IntPtr.Zero;
                return false;
            }
            if (TryResolveCachedNode(ref _selectedReceiverNode, StormDllOffset + 0x5837C, SelectedReceiverPattern))
            {
                IntPtr candidate = _selectedReceiverNode + 0x260;
                if (TryReadInt32(candidate, out _))
                {
                    SelectedReceiverOffset = candidate;
                    return true;
                }
                _selectedReceiverNode = IntPtr.Zero;
            }
            SelectedReceiverOffset = IntPtr.Zero;
            return false;
        }

        public static bool GetTargetReceiveStatus()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                _targetReceiverNode = IntPtr.Zero;
                TargetReceiverOffset = IntPtr.Zero;
                return false;
            }
            if (TryResolveCachedNode(ref _targetReceiverNode, StormDllOffset + 0x582F0, TargetReceiverPattern))
            {
                IntPtr candidate = _targetReceiverNode + 0x2A8;
                if (TryReadInt32(candidate, out _))
                {
                    TargetReceiverOffset = candidate;
                    return true;
                }
                _targetReceiverNode = IntPtr.Zero;
            }
            TargetReceiverOffset = IntPtr.Zero;
            return false;
        }

        public static void SetEmpty()
        {
            IntPtr target = Settings.IsAutoFrequency
                ? MessageOffset
                : (CEditBoxOffset != IntPtr.Zero ? CEditBoxOffset + 0x88 + 0x110 * Settings.ChatFrequency : IntPtr.Zero);
            if (target == IntPtr.Zero) return;
            DirectPatch(target, 0);
        }

        public static bool TryParseReceiverState(byte[] buffer, int length, out int type, out int target)
        {
            type = 0;
            target = -1;
            if (buffer == null || length < 8 || buffer.Length < 8)
                return false;
            type = BitConverter.ToInt32(buffer, 0);
            target = BitConverter.ToInt32(buffer, 4);
            return true;
        }

        public static void CheckErrorChat()
        {
            IntPtr receiver = SelectedReceiverOffset;
            if (receiver == IntPtr.Zero) return;
            byte[] buffer = new byte[8];
            if (!TryReadBytes(receiver, buffer, 8)) return;
            if (!TryParseReceiverState(buffer, 8, out int type, out int target)) return;
            if (type != 0 || target != 0xF) return;
            TryWriteBytes(receiver, new byte[] { 0x01 }, 1);
            TryWriteBytes(receiver + 4, new byte[] { 0x00 }, 1);
        }

        public static void MessageHideAll(bool isHide)
        {
            if (!GetSelectedReceiveStatus() || SelectedReceiverOffset == IntPtr.Zero) return;
            if (isHide)
            {
                if (chatMode == ChatMode.Private) return;
                if (!DirectBring(SelectedReceiverOffset, 8, out byte[] buffer) || buffer == null || buffer.Length < 8)
                    return;
                chatMode = (ChatMode)buffer[0];
                chatTarget = buffer[4];
                buffer[0] = 0;
                buffer[4] = 0x7F;
                DirectPatch(SelectedReceiverOffset, buffer);
            }
            else
            {
                byte[] buffer = new byte[8];
                buffer[0] = (byte)chatMode;
                buffer[4] = chatTarget;
                DirectPatch(SelectedReceiverOffset, buffer);
            }
        }

        public static void MessageHide()
        {
            if (!GetTargetReceiveStatus() || TargetReceiverOffset == IntPtr.Zero) return;
            DirectPatch(TargetReceiverOffset, new byte[] { 0x7F, 0, 0, 0 });
        }

        [Obsolete]
        public static void MessageStack(bool IsPush)
        {
            if (CEditBoxOffset == IntPtr.Zero)
            {
                CEditBoxOffset = SearchAddress(MessageAdditionalPattern);
                MessageOffset = CEditBoxOffset != IntPtr.Zero ? CEditBoxOffset + 0x88 : IntPtr.Zero;
            }
            if (CEditBoxOffset == IntPtr.Zero) return;
            IntPtr addr = Settings.IsAutoFrequency ? MessageOffset : CEditBoxOffset + 0x88 + 0x110 * Settings.ChatFrequency;
            if (addr == IntPtr.Zero) return;
            if (IsPush)
            {
                TryReadBytes(addr, Stack, ChatBufferCapacity);
            }
            else
            {
                TryWriteBytes(addr, Stack, ChatBufferCapacity);
                Array.Clear(Stack, 0, Stack.Length);
            }
        }

        internal static void ApplyChat(bool TryHide)
        {
            IntPtr hWnd = Warcraft3Info.MainWindowHandle;
            if (hWnd == IntPtr.Zero) return;

            if (!States.IsChatBoxOpen)
            {
                PostMessage(hWnd, 0x100, 13, 0);
                PostMessage(hWnd, 0x101, 13, 0);
                if (TryHide) Thread.Sleep(50);
            }
            if (TryHide) MessageHide();
            PostMessage(hWnd, 0x100, 13, 0);
            PostMessage(hWnd, 0x101, 13, 0);
            Thread.Sleep(50);
            if (States.IsChatBoxOpen)
            {
                PostMessage(hWnd, 0x100, 13, 0);
                PostMessage(hWnd, 0x101, 13, 0);
            }
        }

        private static void MessageCut(string pMessage, bool IsHide)
        {
            if (string.IsNullOrEmpty(pMessage)) return;
            if (CEditBoxOffset == IntPtr.Zero)
            {
                CEditBoxOffset = SearchAddress(MessageAdditionalPattern);
                MessageOffset = CEditBoxOffset != IntPtr.Zero ? CEditBoxOffset + 0x88 : IntPtr.Zero;
            }
            if (CEditBoxOffset == IntPtr.Zero) return;

            byte[] bytes = EncodeNullTerminatedUtf8(pMessage, ChatBufferCapacity);
            switch (pMessage[0])
            {
                case '!':
                    UserState = CommandTag.Default;
                    bytes[0] = 0;
                    break;
                case '-':
                    UserState = CommandTag.Chat;
                    break;
            }

            IntPtr addr = Settings.IsAutoFrequency
                ? MessageOffset
                : CEditBoxOffset + 0x88 + 0x110 * Settings.ChatFrequency;
            if (addr == IntPtr.Zero) return;

            if (!TryWriteBytes(addr, bytes, bytes.Length))
                return;

            if (bytes[0] != 0)
                ApplyChat(IsHide && Settings.IsCommandHide);
        }

        public static bool SendMsg(bool UseTitle, params string[] args)
        {
            if (args == null || args.Length == 0) return false;
            if (args.Length == 1)
            {
                Thread.Sleep(100);
                return SendInstantMsg(UseTitle, args[0]);
            }
            else return SendMsg(UseTitle, args, 100);
        }

        public static bool SendMsg(bool UseTitle, string[] args, int delay, bool IsHide = true)
        {
            if (!Warcraft3Info.IsAttached || args == null) return false;
            foreach (var arg in args)
            {
                if (delay > 0) Thread.Sleep(delay);
                if (!string.IsNullOrEmpty(arg))
                    MessageCut((UseTitle ? $"\x1{Theme.MsgTitleColor}{Theme.MsgTitle} {Theme.MsgColor}" : string.Empty) + arg, IsHide);
            }
            return true;
        }

        public static bool SendInstantMsg(bool UseTitle, string arg, bool IsHide = true)
        {
            if (!Warcraft3Info.IsAttached || string.IsNullOrEmpty(arg)) return false;
            MessageCut((UseTitle ? $"\x1{Theme.MsgTitleColor}{Theme.MsgTitle} {Theme.MsgColor}" : string.Empty) + arg, IsHide);
            return true;
        }
    }
}
