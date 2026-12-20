using System;
using System.IO;
using CirnoLib.MPQ.Struct;

namespace Cirnix.Global
{
    /// <summary>
    /// Process-wide coordinator serializing all CirnoLib.MPQ W3MArchive operations
    /// because CirnoLib.MPQ.CompressLib.ZLibHelper holds static shared Inflater/Deflater instances.
    /// </summary>
    public static class MpqAccessCoordinator
    {
        private const int StreamBufferSize = 65536;
        private static readonly object SyncRoot = new object();

        public static T Run<T>(Func<T> action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            lock (SyncRoot)
            {
                return action();
            }
        }

        public static void Run(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            lock (SyncRoot)
            {
                action();
            }
        }

        public static byte[] ExtractFile(string mpqPath, string innerPath)
        {
            if (string.IsNullOrWhiteSpace(mpqPath) || string.IsNullOrWhiteSpace(innerPath))
                return null;

            return ExtractFirstExisting(mpqPath, out _, innerPath);
        }

        public static byte[] ExtractFirstExisting(string mpqPath, params string[] innerPaths)
        {
            return ExtractFirstExisting(mpqPath, out _, innerPaths);
        }

        public static byte[] ExtractFirstExisting(string mpqPath, out string matchedPath, params string[] innerPaths)
        {
            matchedPath = null;
            if (string.IsNullOrWhiteSpace(mpqPath) || innerPaths == null || innerPaths.Length == 0)
                return null;

            string localMatched = null;
            byte[] extracted = Run(() =>
            {
                using (FileStream fs = new FileStream(
                    mpqPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite,
                    StreamBufferSize,
                    FileOptions.RandomAccess))
                using (W3MArchive archive = new W3MArchive(fs, true))
                {
                    for (int i = 0; i < innerPaths.Length; i++)
                    {
                        string candidate = innerPaths[i];
                        if (string.IsNullOrEmpty(candidate)) continue;

                        MPQFile file = archive.Find(candidate);
                        if (file == null) continue;

                        try
                        {
                            byte[] data = file.File;
                            if (data == null) continue;
                            byte[] copy = new byte[data.Length];
                            if (data.Length > 0)
                                Buffer.BlockCopy(data, 0, copy, 0, data.Length);
                            localMatched = candidate;
                            return copy;
                        }
                        finally
                        {
                            file.Dispose();
                        }
                    }
                    return null;
                }
            });

            matchedPath = localMatched;
            return extracted;
        }
    }
}
