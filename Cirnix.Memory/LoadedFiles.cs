using System;
using System.IO;
using System.Text;

using static Cirnix.Memory.Component;

namespace Cirnix.Memory
{

    public static class LoadedFiles
    {
        private const int SlotCount = 14;
        private const int SlotStride = 0x268;
        private const int PatternToPathOffset = 0x10;
        private const int MaxPathBytes = 0x100;
        private const int BatchSize = 0x2058; // (13 * 0x268) + 0x10 + 0x100 = 8280 bytes

        private static readonly byte[] SearchPattern = { 0x53, 0x8E, 0x3F, 0x7F, 0x53 };
        private static readonly byte[] FileLoadedPattern = { 0x68, 2, 4 };
        private static IntPtr _nodeOffset = IntPtr.Zero;
        internal static IntPtr Offset = IntPtr.Zero;

        [ThreadStatic]
        private static byte[] _batchBuffer;

        [ThreadStatic]
        private static byte[] _slotBuffer;

        static LoadedFiles()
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
            if (TryResolveCachedNode(ref _nodeOffset, StormDllOffset + 0x5817C, SearchPattern))
            {
                IntPtr candidate = _nodeOffset + 0xA0;
                if (TryReadInt32(candidate, out _))
                {
                    Offset = candidate;
                    return true;
                }
                _nodeOffset = IntPtr.Zero;
            }
            Offset = IntPtr.Zero;
            return false;
        }

        public static bool IsLoadedMap(out string MapPath)
        {
            MapPath = string.Empty;
            if (!GetOffset()) return false;
            MapPath = LoadedMap;
            return !string.IsNullOrEmpty(MapPath);
        }

        public static string LoadedMap
        {
            get
            {
                IntPtr baseOffset = Offset;
                if (baseOffset == IntPtr.Zero) return string.Empty;

                byte[] batch = _batchBuffer;
                if (batch == null || batch.Length < BatchSize)
                {
                    batch = new byte[BatchSize];
                    _batchBuffer = batch;
                }

                // Single batched RPM spanning all 14 slots starting at Offset - 0x10
                if (TryReadBytes(baseOffset - PatternToPathOffset, batch, BatchSize))
                    return ParseLoadedMapBatch(batch, BatchSize);

                // Fallback: per-slot RPM if batched read fails across an unmapped page boundary
                return ReadLoadedMapPerSlot(baseOffset);
            }
        }

        public static string ParseLoadedMapBatch(byte[] batch, int length)
        {
            if (batch == null || length <= 0) return string.Empty;
            int limit = Math.Min(batch.Length, length);

            for (int slot = 0; slot < SlotCount; slot++)
            {
                int slotStart = slot * SlotStride;
                int pathStart = slotStart + PatternToPathOffset;
                if (pathStart >= limit) break;
                if (batch[slotStart] != FileLoadedPattern[0]
                    || batch[slotStart + 1] != FileLoadedPattern[1]
                    || batch[slotStart + 2] != FileLoadedPattern[2])
                    continue;

                int available = Math.Min(MaxPathBytes, limit - pathStart);
                string filePath = DecodeMapPath(batch, pathStart, available);
                if (filePath != null) return filePath;
            }
            return string.Empty;
        }

        private static string ReadLoadedMapPerSlot(IntPtr baseOffset)
        {
            byte[] slotBuf = _slotBuffer;
            if (slotBuf == null || slotBuf.Length < MaxPathBytes)
            {
                slotBuf = new byte[MaxPathBytes];
                _slotBuffer = slotBuf;
            }

            for (int slot = 0; slot < SlotCount; slot++)
            {
                IntPtr pathAddr = baseOffset + (slot * SlotStride);
                if (!TryReadBytes(pathAddr - PatternToPathOffset, slotBuf, 3))
                    continue;
                if (slotBuf[0] != FileLoadedPattern[0]
                    || slotBuf[1] != FileLoadedPattern[1]
                    || slotBuf[2] != FileLoadedPattern[2])
                    continue;
                if (!TryReadBytes(pathAddr, slotBuf, MaxPathBytes))
                    continue;

                string filePath = DecodeMapPath(slotBuf, 0, MaxPathBytes);
                if (filePath != null) return filePath;
            }
            return string.Empty;
        }

        private static string DecodeMapPath(byte[] buffer, int offset, int maxLength)
        {
            int strLen = 0;
            while (strLen < maxLength && buffer[offset + strLen] != 0)
                strLen++;
            if (strLen == 0) return null;

            string filePath = Encoding.UTF8.GetString(buffer, offset, strLen);
            string ext;
            try
            {
                ext = Path.GetExtension(filePath);
            }
            catch
            {
                return null;
            }
            if (!string.Equals(ext, ".w3x", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(ext, ".w3m", StringComparison.OrdinalIgnoreCase))
                return null;
            return filePath;
        }
    }
}
