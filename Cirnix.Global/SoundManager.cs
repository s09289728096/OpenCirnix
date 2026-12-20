using System;
using System.IO;
using NAudio.Wave;

namespace Cirnix.Global
{
    public static class SoundManager
    {
        private sealed class CachedPcm
        {
            public readonly byte[] SourceMp3;
            public readonly byte[] PcmBytes;
            public readonly WaveFormat Format;

            public CachedPcm(byte[] sourceMp3, byte[] pcmBytes, WaveFormat format)
            {
                SourceMp3 = sourceMp3;
                PcmBytes = pcmBytes;
                Format = format;
            }
        }

        private static readonly object CacheLock = new object();
        private static CachedPcm _maxSoundCache;

        private static CachedPcm DecodeMp3(byte[] mp3Bytes)
        {
            using (MemoryStream ms = new MemoryStream(mp3Bytes, false))
            using (Mp3FileReader reader = new Mp3FileReader(ms))
            using (MemoryStream pcmStream = new MemoryStream())
            {
                byte[] buffer = new byte[16384];
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                {
                    pcmStream.Write(buffer, 0, read);
                }
                return new CachedPcm(mp3Bytes, pcmStream.ToArray(), reader.WaveFormat);
            }
        }

        private static CachedPcm GetMaxSoundCache()
        {
            CachedPcm cached = _maxSoundCache;
            if (cached != null) return cached;

            lock (CacheLock)
            {
                if (_maxSoundCache == null)
                {
                    byte[] raw = Properties.Resources.max;
                    _maxSoundCache = DecodeMp3(raw);
                }
                return _maxSoundCache;
            }
        }

        private static bool ByteArraysEqual(byte[] a, byte[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            int len = a.Length;
            if (len > 0 && (a[0] != b[0] || a[len - 1] != b[len - 1] || a[len >> 1] != b[len >> 1]))
                return false;
            for (int i = 0; i < len; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        public static void PlayMax()
        {
            CachedPcm cached = GetMaxSoundCache();
            PlayPcm(cached.PcmBytes, cached.Format);
        }

        public static void Play(byte[] data)
        {
            if (data == null || data.Length == 0) return;

            CachedPcm cached = GetMaxSoundCache();
            if (ByteArraysEqual(data, cached.SourceMp3))
            {
                PlayPcm(cached.PcmBytes, cached.Format);
                return;
            }

            CachedPcm decoded = DecodeMp3(data);
            PlayPcm(decoded.PcmBytes, decoded.Format);
        }

        private static void PlayPcm(byte[] pcmBytes, WaveFormat format)
        {
            MemoryStream ms = new MemoryStream(pcmBytes, false);
            RawSourceWaveStream stream = new RawSourceWaveStream(ms, format);
            WaveOutEvent output = new WaveOutEvent();
            output.PlaybackStopped += (sender, e) =>
            {
                try { output.Dispose(); } catch { }
                try { stream.Dispose(); } catch { }
                try { ms.Dispose(); } catch { }
            };
            try
            {
                output.Init(stream);
                output.Play();
            }
            catch
            {
                output.Dispose();
                stream.Dispose();
                ms.Dispose();
                throw;
            }
        }
    }
}
