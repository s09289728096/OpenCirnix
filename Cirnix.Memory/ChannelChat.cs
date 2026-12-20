using System;
using System.Text;

using static Cirnix.Memory.Component;

namespace Cirnix.Memory
{

    public static class ChannelChat
    {
        private const int ChannelNameMaxBytes = 0x20;
        private const int ProbeSize = 64;
        private const string ReplacementChar = "\uFFFD";

        private static readonly byte[] ChannelSignature = { 0x1A, 0x27, 0xBA, 0x66, 0x1A };
        private static readonly byte[] MessageSignature = { 0x16, 0x3C, 0x47, 0x5B, 0x16 };
        internal static IntPtr ChannelOffset = IntPtr.Zero;
        internal static IntPtr MessageOffset = IntPtr.Zero;

        private static readonly object _cursorLock = new object();
        private static byte[] _snapshot;
        private static byte[] _probeBuffer;
        private static byte[] _smallBuffer;
        private static int _snapshotLen;
        private static int _emittedLen;
        private static IntPtr _lastMessageOffset = IntPtr.Zero;
        private static string _lastChannelName = string.Empty;

        static ChannelChat()
        {
            WarcraftReset += ResetCursor;
        }

        public static void ResetCursor()
        {
            lock (_cursorLock)
            {
                _snapshotLen = 0;
                _emittedLen = 0;
                _lastMessageOffset = IntPtr.Zero;
                _lastChannelName = string.Empty;
            }
        }

        private static string SearchChannelOffset()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                ChannelOffset = IntPtr.Zero;
                return null;
            }
            if (!TryResolveCachedNode(ref ChannelOffset, StormDllOffset + 0x58098, ChannelSignature))
                return null;

            byte[] buffer = new byte[ChannelNameMaxBytes];
            if (!TryReadBytes(ChannelOffset + 0x384, buffer, ChannelNameMaxBytes))
                return null;

            int len = FindNullTerminator(buffer, 0, ChannelNameMaxBytes);
            if (len == 0) return string.Empty;
            return Encoding.UTF8.GetString(buffer, 0, len);
        }

        private static int SearchMessageOffset()
        {
            if (StormDllOffset == IntPtr.Zero)
            {
                MessageOffset = IntPtr.Zero;
                ResetCursor();
                return -1;
            }
            if (!TryResolveCachedNode(ref MessageOffset, StormDllOffset + 0x58088, MessageSignature))
            {
                ResetCursor();
                return -1;
            }
            if (TryReadInt32(MessageOffset + 0x18, out int rawLen))
            {
                if (rawLen <= 0) return 0;
                return rawLen > MaxReadLength ? MaxReadLength : rawLen;
            }
            ResetCursor();
            MessageOffset = IntPtr.Zero;
            return -1;
        }

        public static string GetChannelName()
        {
            string text = SearchChannelOffset();
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.IndexOf('\uFFFD') >= 0 ? text.Replace(ReplacementChar, string.Empty) : text;
        }

        public static string GetChannelChat()
        {
            if (States.CurrentMusicState != MusicState.BattleNet) return null;

            string channelName = GetChannelName();
            int length = SearchMessageOffset();
            if (length < 0) return string.Empty;

            IntPtr msgNode = MessageOffset;
            if (msgNode == IntPtr.Zero) return string.Empty;
            IntPtr textAddr = msgNode + 0x88;

            lock (_cursorLock)
            {
                if (length == 0)
                {
                    _snapshotLen = 0;
                    _emittedLen = 0;
                    _lastMessageOffset = msgNode;
                    _lastChannelName = channelName;
                    return string.Empty;
                }

                if (_snapshot == null || _snapshot.Length < MaxReadLength)
                    _snapshot = new byte[MaxReadLength];

                bool forceResync =
                    msgNode != _lastMessageOffset
                    || !string.Equals(channelName, _lastChannelName, StringComparison.Ordinal)
                    || length < _snapshotLen;

                // Small buffers: 1 exact RPM catches any equal-length replacement anywhere in the buffer.
                if (!forceResync && length <= 256)
                {
                    if (_smallBuffer == null || _smallBuffer.Length < 256)
                        _smallBuffer = new byte[256];
                    if (!TryReadBytes(textAddr, _smallBuffer, length))
                        return string.Empty;

                    int contentLen = FindNullTerminator(_smallBuffer, 0, length);
                    if (contentLen == _snapshotLen && RegionsEqual(_smallBuffer, 0, _snapshot, 0, contentLen))
                        return string.Empty;

                    if (contentLen > _snapshotLen && RegionsEqual(_smallBuffer, 0, _snapshot, 0, _snapshotLen))
                    {
                        Buffer.BlockCopy(_smallBuffer, _snapshotLen, _snapshot, _snapshotLen, contentLen - _snapshotLen);
                        return EmitFrom(_emittedLen, contentLen, msgNode, channelName);
                    }

                    // Equal-length edit, shrink, or replacement: full resync.
                    Buffer.BlockCopy(_smallBuffer, 0, _snapshot, 0, contentLen);
                    return EmitFrom(0, contentLen, msgNode, channelName);
                }

                // Large buffers: probe prefix, midpoint, and tail of previous snapshot to detect replacement/switch.
                if (!forceResync && _snapshotLen > 0)
                {
                    if (_probeBuffer == null || _probeBuffer.Length < ProbeSize)
                        _probeBuffer = new byte[ProbeSize];

                    int prefixLen = Math.Min(_snapshotLen, ProbeSize);
                    if (!ProbeMatches(textAddr, 0, prefixLen))
                    {
                        forceResync = true;
                    }
                    else
                    {
                        if (_snapshotLen > ProbeSize * 2)
                        {
                            int midOffset = (_snapshotLen - ProbeSize) / 2;
                            if (!ProbeMatches(textAddr, midOffset, ProbeSize))
                                forceResync = true;
                        }
                        if (!forceResync && _snapshotLen > ProbeSize)
                        {
                            int tailOffset = _snapshotLen - ProbeSize;
                            if (!ProbeMatches(textAddr, tailOffset, ProbeSize))
                                forceResync = true;
                        }
                    }
                }

                if (forceResync)
                {
                    if (!TryReadBytes(textAddr, _snapshot, length))
                        return string.Empty;
                    int contentLen = FindNullTerminator(_snapshot, 0, length);
                    return EmitFrom(0, contentLen, msgNode, channelName);
                }

                // Pure append delta read
                int deltaCount = length - _snapshotLen;
                if (deltaCount <= 0)
                    return string.Empty;

                if (!TryReadBytes(textAddr + _snapshotLen, _snapshot, _snapshotLen, deltaCount))
                    return string.Empty;

                int validDelta = FindNullTerminator(_snapshot, _snapshotLen, deltaCount);
                int newContentLen = _snapshotLen + validDelta;
                if (newContentLen == _snapshotLen && _emittedLen == _snapshotLen)
                    return string.Empty;

                return EmitFrom(_emittedLen, newContentLen, msgNode, channelName);
            }
        }

        private static bool ProbeMatches(IntPtr textAddr, int offset, int count)
        {
            if (!TryReadBytes(textAddr + offset, _probeBuffer, count))
                return false;
            return RegionsEqual(_probeBuffer, 0, _snapshot, offset, count);
        }

        private static string EmitFrom(int startOffset, int contentLen, IntPtr msgNode, string channelName)
        {
            _snapshotLen = contentLen;
            _lastMessageOffset = msgNode;
            _lastChannelName = channelName;

            if (contentLen <= startOffset)
            {
                _emittedLen = contentLen;
                return string.Empty;
            }

            int completeBytes = GetCompleteUtf8Length(_snapshot, startOffset, contentLen - startOffset);
            int completeEnd = startOffset + completeBytes;
            _emittedLen = completeEnd;
            if (completeBytes <= 0)
                return string.Empty;
            return Encoding.UTF8.GetString(_snapshot, startOffset, completeBytes);
        }

        private static int FindNullTerminator(byte[] buffer, int offset, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (buffer[offset + i] == 0)
                    return i;
            }
            return count;
        }

        private static bool RegionsEqual(byte[] a, int offsetA, byte[] b, int offsetB, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (a[offsetA + i] != b[offsetB + i])
                    return false;
            }
            return true;
        }

        public static int GetCompleteUtf8Length(byte[] buffer, int offset, int count)
        {
            if (buffer == null || count <= 0) return 0;
            int end = offset + count;
            int scanLimit = Math.Max(offset, end - 3);
            for (int i = end - 1; i >= scanLimit; i--)
            {
                byte b = buffer[i];
                if ((b & 0x80) == 0)
                    return count;
                if ((b & 0xC0) == 0xC0)
                {
                    int expectedLen;
                    if ((b & 0xE0) == 0xC0) expectedLen = 2;
                    else if ((b & 0xF0) == 0xE0) expectedLen = 3;
                    else if ((b & 0xF8) == 0xF0) expectedLen = 4;
                    else return count;

                    int available = end - i;
                    return available < expectedLen ? (i - offset) : count;
                }
            }
            return count;
        }
    }
}
