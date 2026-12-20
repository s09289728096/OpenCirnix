using System;
using System.Text;

using static Cirnix.Memory.Component;

namespace Cirnix.Memory
{
    public static class MessageFrame
    {
        private static readonly byte[] FrameDefSignature = { 0xCE, 0x78, 0xE1, 0x3A, 0xCE };
        private static readonly byte[] AVCSimpleMessageFrameLineSignature = { 0x33, 0x71, 0x6C, 0x0F, 0x33 };
        private static IntPtr _frameDefNode = IntPtr.Zero;
        private static IntPtr _messageFrameNode = IntPtr.Zero;
        internal static IntPtr TextArrayDoublePointer = IntPtr.Zero;
        internal static IntPtr TextArrayPointer = IntPtr.Zero;

        static MessageFrame()
        {
            WarcraftReset += () =>
            {
                _frameDefNode = IntPtr.Zero;
                _messageFrameNode = IntPtr.Zero;
                TextArrayDoublePointer = IntPtr.Zero;
                TextArrayPointer = IntPtr.Zero;
            };
        }

        private static bool GetFrameDefOffset()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                _frameDefNode = IntPtr.Zero;
                TextArrayDoublePointer = IntPtr.Zero;
                TextArrayPointer = IntPtr.Zero;
                return false;
            }
            if (TryResolveCachedNode(ref _frameDefNode, StormDllOffset + 0x58368, FrameDefSignature))
            {
                IntPtr doublePtr = _frameDefNode + 0x4B4;
                IntPtr arrayPtr = FollowPointer(doublePtr);
                if (arrayPtr == IntPtr.Zero)
                {
                    doublePtr -= 0x240;
                    arrayPtr = FollowPointer(doublePtr);
                }
                if (arrayPtr != IntPtr.Zero)
                {
                    TextArrayDoublePointer = doublePtr;
                    TextArrayPointer = arrayPtr;
                    return true;
                }
            }
            TextArrayDoublePointer = IntPtr.Zero;
            TextArrayPointer = IntPtr.Zero;
            return false;
        }

        private static bool GetMessageFrameOffset()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                _messageFrameNode = IntPtr.Zero;
                TextArrayPointer = IntPtr.Zero;
                return false;
            }
            if (TryResolveCachedNode(ref _messageFrameNode, StormDllOffset + 0x580FC, AVCSimpleMessageFrameLineSignature))
            {
                TextArrayPointer = _messageFrameNode + 0xF8;
                return true;
            }
            TextArrayPointer = IntPtr.Zero;
            return false;
        }

        public static string GetLastLobbyChat()
        {
            if (!GetFrameDefOffset()) return null;
            if (!TryReadInt32(TextArrayDoublePointer - 4, out int rawIndex)) return null;
            int index = rawIndex - 1;
            if (index == 0x7F)
            {
                if (!TryReadInt32(TextArrayDoublePointer + 8, out rawIndex)) return null;
                index = rawIndex - 1;
            }
            else if (index == -1)
            {
                return null;
            }
            if (index < 0 || index > 0x100) return null;

            IntPtr textOffset = FollowPointer(TextArrayPointer + (index * 4));
            if (textOffset == IntPtr.Zero) return null;
            if (!TryReadInt16(textOffset - 8, out short rawLen)) return null;
            int len = rawLen - 9;
            if (len <= 0 || len > MaxReadLength) return null;

            byte[] buffer = new byte[len];
            if (!TryReadBytes(textOffset, buffer, len)) return null;
            return DecodeNullTerminatedUtf8(buffer, 0, len);
        }

        public static string GetLastInGameChat()
        {
            if (!GetMessageFrameOffset()) return null;
            IntPtr textPointer = FollowPointer(TextArrayPointer);
            if (textPointer == IntPtr.Zero) return null;
            textPointer = FollowPointer(textPointer + 0xA4);
            if (textPointer == IntPtr.Zero) return null;

            const int maxLen = 0xA0;
            byte[] buffer = new byte[maxLen];
            if (!TryReadBytes(textPointer, buffer, maxLen)) return null;
            return DecodeNullTerminatedUtf8(buffer, 0, maxLen);
        }

        public static string GetLastChat()
        {
            if (Message.GetSelectedReceiveStatus())
                return GetLastInGameChat();
            else
                return GetLastLobbyChat();
        }

        private static string DecodeNullTerminatedUtf8(byte[] buffer, int offset, int maxLength)
        {
            int len = 0;
            while (len < maxLength && buffer[offset + len] != 0)
                len++;
            if (len == 0) return string.Empty;
            return Encoding.UTF8.GetString(buffer, offset, len);
        }
    }
}
