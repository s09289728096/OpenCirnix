using Cirnix.Global;
using CirnoLib.Format.BLPLib;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Cirnix.Forms.ServerStatus
{
    internal sealed class MapThumbnailResult
    {
        public bool MapExists { get; }
        public string Title { get; }
        public Bitmap Image { get; }

        public MapThumbnailResult(bool mapExists, string title, Bitmap image)
        {
            MapExists = mapExists;
            Title = title ?? string.Empty;
            Image = image;
        }
    }

    internal sealed class MapThumbnailCache : IDisposable
    {
        private const int DefaultMaxCacheEntries = 64;
        private const int MaxHeaderScanBytes = 512;
        private static readonly TimeSpan IndexRefreshCooldown = TimeSpan.FromSeconds(30);
        private static readonly string[] PreviewCandidates =
        {
            "war3mapPreview.tga",
            "war3mapPreview.blp",
            "war3mapMap.blp",
            "war3mapMap.tga"
        };

        internal static readonly MapThumbnailCache Shared = new MapThumbnailCache(DefaultMaxCacheEntries);

        private readonly int _maxEntries;
        private readonly object _indexLock = new object();
        private readonly object _cacheLock = new object();
        private readonly Dictionary<CacheKey, LinkedListNode<CacheNode>> _cacheMap;
        private readonly LinkedList<CacheNode> _lruList;

        private MapIndexSnapshot _indexSnapshot;
        private Task<MapIndexSnapshot> _indexingTask;
        private string _lastRequestedInstallPath;
        private bool _disposed;

        private readonly struct CacheKey : IEquatable<CacheKey>
        {
            public readonly string NormalizedPath;
            public readonly long FileLength;
            public readonly long LastWriteTimeUtcTicks;

            public CacheKey(string normalizedPath, long fileLength, long lastWriteTimeUtcTicks)
            {
                NormalizedPath = normalizedPath ?? string.Empty;
                FileLength = fileLength;
                LastWriteTimeUtcTicks = lastWriteTimeUtcTicks;
            }

            public bool Equals(CacheKey other)
            {
                return FileLength == other.FileLength
                    && LastWriteTimeUtcTicks == other.LastWriteTimeUtcTicks
                    && string.Equals(NormalizedPath, other.NormalizedPath, StringComparison.OrdinalIgnoreCase);
            }

            public override bool Equals(object obj)
            {
                return obj is CacheKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(NormalizedPath);
                    hash = (hash * 397) ^ FileLength.GetHashCode();
                    hash = (hash * 397) ^ LastWriteTimeUtcTicks.GetHashCode();
                    return hash;
                }
            }
        }

        private sealed class CacheNode
        {
            public readonly CacheKey Key;
            public readonly string Title;
            public readonly byte[] PngBytes;

            public CacheNode(CacheKey key, string title, byte[] pngBytes)
            {
                Key = key;
                Title = title ?? string.Empty;
                PngBytes = pngBytes;
            }
        }

        private sealed class MapIndexSnapshot
        {
            public readonly string InstallPath;
            public readonly DateTimeOffset IndexedAtUtc;
            public readonly Dictionary<string, List<string>> FilesByName;

            public MapIndexSnapshot(
                string installPath,
                DateTimeOffset indexedAtUtc,
                Dictionary<string, List<string>> filesByName)
            {
                InstallPath = installPath ?? string.Empty;
                IndexedAtUtc = indexedAtUtc;
                FilesByName = filesByName;
            }
        }

        public MapThumbnailCache(int maxEntries = DefaultMaxCacheEntries)
        {
            _maxEntries = maxEntries < 1 ? DefaultMaxCacheEntries : maxEntries;
            _cacheMap = new Dictionary<CacheKey, LinkedListNode<CacheNode>>(_maxEntries);
            _lruList = new LinkedList<CacheNode>();
        }

        public void StartIndexing()
        {
            if (_disposed)
                return;

            EnsureIndexTask(GetNormalizedInstallPath(), forceReindex: false);
        }

        public void InvalidateIndex()
        {
            if (_disposed)
                return;

            ClearThumbnailCache();
            EnsureIndexTask(GetNormalizedInstallPath(), forceReindex: true);
        }

        public bool? TryGetMapExists(string mapFileName)
        {
            if (_disposed || string.IsNullOrWhiteSpace(mapFileName))
                return false;

            string currentInstallPath = GetNormalizedInstallPath();
            MapIndexSnapshot snapshot = Volatile.Read(ref _indexSnapshot);
            if (snapshot == null || !string.Equals(snapshot.InstallPath, currentInstallPath, StringComparison.OrdinalIgnoreCase))
            {
                EnsureIndexTask(currentInstallPath, forceReindex: snapshot != null);
                return null;
            }

            if (snapshot.FilesByName.TryGetValue(mapFileName.Trim(), out List<string> paths))
            {
                for (int i = 0; i < paths.Count; i++)
                {
                    if (File.Exists(paths[i]))
                        return true;
                }
            }

            return false;
        }

        public async Task<MapThumbnailResult> GetThumbnailAsync(string mapFileName, CancellationToken ct = default)
        {
            if (_disposed)
                return new MapThumbnailResult(false, string.Empty, null);

            if (string.IsNullOrWhiteSpace(mapFileName))
                return new MapThumbnailResult(false, string.Empty, null);

            ct.ThrowIfCancellationRequested();

            string trimmedName = mapFileName.Trim();
            string currentInstallPath = GetNormalizedInstallPath();
            Task<MapIndexSnapshot> indexTask = EnsureIndexTask(currentInstallPath, forceReindex: false);

            MapIndexSnapshot snapshot = await AwaitWithCancellation(indexTask, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            List<string> candidates = null;
            snapshot?.FilesByName.TryGetValue(trimmedName, out candidates);

            if (candidates == null || candidates.Count == 0)
            {
                // Throttled background refresh so newly downloaded maps are picked up on next selection.
                if (snapshot != null && (DateTimeOffset.UtcNow - snapshot.IndexedAtUtc) >= IndexRefreshCooldown)
                {
                    _ = EnsureIndexTask(currentInstallPath, forceReindex: true);
                }
                return new MapThumbnailResult(false, string.Empty, null);
            }

            string[] candidateSnapshot = candidates.ToArray();
            return await Task.Run(() => LoadFromCandidates(candidateSnapshot, ct), ct).ConfigureAwait(false);
        }

        public void Dispose()
        {
            _disposed = true;
            ClearThumbnailCache();
            lock (_indexLock)
            {
                _indexSnapshot = null;
                _indexingTask = null;
            }
        }

        private MapThumbnailResult LoadFromCandidates(string[] candidates, CancellationToken ct)
        {
            bool anyExisting = false;
            string fallbackTitle = string.Empty;

            for (int i = 0; i < candidates.Length; i++)
            {
                ct.ThrowIfCancellationRequested();

                string path = candidates[i];
                if (string.IsNullOrWhiteSpace(path))
                    continue;

                FileInfo info;
                try
                {
                    info = new FileInfo(path);
                    if (!info.Exists || info.Length <= 0)
                        continue;
                }
                catch
                {
                    continue;
                }

                anyExisting = true;
                CacheKey cacheKey = new CacheKey(info.FullName, info.Length, info.LastWriteTimeUtc.Ticks);

                if (TryGetCached(cacheKey, out string cachedTitle, out byte[] cachedPng))
                {
                    ct.ThrowIfCancellationRequested();
                    Bitmap bmp = DecodeBitmapFromPngBytes(cachedPng);
                    return new MapThumbnailResult(true, cachedTitle, bmp);
                }

                string title = TryReadMapTitle(info.FullName, out bool headerIoFailure);
                if (headerIoFailure)
                {
                    // File is likely locked (e.g., download in progress); try next candidate without negative caching.
                    continue;
                }

                if (string.IsNullOrEmpty(fallbackTitle) && !string.IsNullOrEmpty(title))
                    fallbackTitle = title;

                byte[] extractedBytes;
                string matchedPath;
                try
                {
                    extractedBytes = MpqAccessCoordinator.ExtractFirstExisting(
                        info.FullName,
                        out matchedPath,
                        PreviewCandidates);
                }
                catch (IOException)
                {
                    // Transient lock during map download: do not cache a failure.
                    continue;
                }
                catch (UnauthorizedAccessException)
                {
                    continue;
                }
                catch (Exception ex)
                {
                    LogManager.Write($"[MapThumbnailCache] Extract failed for '{info.FullName}': {ex.Message}");
                    continue;
                }

                ct.ThrowIfCancellationRequested();

                byte[] pngBytes = null;
                if (extractedBytes != null && extractedBytes.Length > 0)
                {
                    pngBytes = DecodeToPngBytes(extractedBytes, matchedPath, info.FullName);
                }

                ct.ThrowIfCancellationRequested();

                PutCached(cacheKey, title, pngBytes);
                Bitmap freshBitmap = DecodeBitmapFromPngBytes(pngBytes);
                return new MapThumbnailResult(true, title, freshBitmap);
            }

            return new MapThumbnailResult(anyExisting, fallbackTitle, null);
        }

        private static byte[] DecodeToPngBytes(byte[] rawBytes, string matchedPath, string mapPath)
        {
            if (rawBytes == null || rawBytes.Length == 0)
                return null;

            bool isTga = matchedPath != null && matchedPath.EndsWith(".tga", StringComparison.OrdinalIgnoreCase);
            bool isBlp = matchedPath != null && matchedPath.EndsWith(".blp", StringComparison.OrdinalIgnoreCase);

            try
            {
                if (isTga)
                {
                    using (Bitmap bmp = TgaReader.Load(rawBytes))
                    {
                        return EncodeBitmapToPngBytes(bmp);
                    }
                }

                if (isBlp)
                {
                    return DecodeBlpToPngBytes(rawBytes);
                }

                // Fallback based on BLP signature if matched path extension is unrecognized.
                if (rawBytes.Length >= 4
                    && rawBytes[0] == (byte)'B'
                    && rawBytes[1] == (byte)'L'
                    && rawBytes[2] == (byte)'P')
                {
                    return DecodeBlpToPngBytes(rawBytes);
                }

                using (Bitmap bmp = TgaReader.Load(rawBytes))
                {
                    return EncodeBitmapToPngBytes(bmp);
                }
            }
            catch (Exception ex)
            {
                LogManager.Write($"[MapThumbnailCache] Decode failed for '{mapPath}' ({matchedPath}): {ex.Message}");
                return null;
            }
        }

        private static byte[] DecodeBlpToPngBytes(byte[] rawBytes)
        {
            BlpTexture blp = new BlpTexture(rawBytes);
            if (blp.Mipmaps == null || blp.Mipmaps.Length == 0 || blp.Mipmaps[0] == null)
                return null;

            using (Stream mipStream = blp.Mipmaps[0].CreateStream())
            {
                if (mipStream == null)
                    return null;
                using (Bitmap bmp = new Bitmap(mipStream))
                {
                    return EncodeBitmapToPngBytes(bmp);
                }
            }
        }

        private static byte[] EncodeBitmapToPngBytes(Bitmap bmp)
        {
            if (bmp == null)
                return null;

            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        private static Bitmap DecodeBitmapFromPngBytes(byte[] pngBytes)
        {
            if (pngBytes == null || pngBytes.Length == 0)
                return null;

            using (MemoryStream ms = new MemoryStream(pngBytes, false))
            using (Image tmp = Image.FromStream(ms))
            {
                // Copy into an independent Bitmap so the MemoryStream can be disposed immediately.
                return new Bitmap(tmp);
            }
        }

        private static string TryReadMapTitle(string mapPath, out bool ioFailure)
        {
            ioFailure = false;
            try
            {
                byte[] header = new byte[MaxHeaderScanBytes];
                int totalRead = 0;
                using (FileStream fs = new FileStream(
                    mapPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite,
                    MaxHeaderScanBytes,
                    FileOptions.SequentialScan))
                {
                    while (totalRead < header.Length)
                    {
                        int read = fs.Read(header, totalRead, header.Length - totalRead);
                        if (read <= 0)
                            break;
                        totalRead += read;
                    }
                }

                // Standard WC3 HM3W header: magic (4 bytes) + unknown int32 (4 bytes) + NUL-terminated UTF-8 name.
                if (totalRead < 9
                    || header[0] != (byte)'H'
                    || header[1] != (byte)'M'
                    || header[2] != (byte)'3'
                    || header[3] != (byte)'W')
                {
                    return string.Empty;
                }

                int end = 8;
                while (end < totalRead && header[end] != 0)
                    end++;

                return end > 8 ? Encoding.UTF8.GetString(header, 8, end - 8) : string.Empty;
            }
            catch (IOException)
            {
                ioFailure = true;
                return string.Empty;
            }
            catch (UnauthorizedAccessException)
            {
                ioFailure = true;
                return string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private Task<MapIndexSnapshot> EnsureIndexTask(string currentInstallPath, bool forceReindex)
        {
            bool installPathChanged = false;
            Task<MapIndexSnapshot> taskToReturn;

            lock (_indexLock)
            {
                bool pathMismatch = !string.Equals(_lastRequestedInstallPath ?? string.Empty, currentInstallPath, StringComparison.OrdinalIgnoreCase);
                if (pathMismatch)
                {
                    installPathChanged = _indexSnapshot != null;
                    _lastRequestedInstallPath = currentInstallPath;
                }

                bool hasMatchingSnapshot = _indexSnapshot != null
                    && string.Equals(_indexSnapshot.InstallPath, currentInstallPath, StringComparison.OrdinalIgnoreCase);

                if (!forceReindex && !pathMismatch)
                {
                    if (_indexingTask != null && !_indexingTask.IsCompleted)
                        return _indexingTask;
                    if (hasMatchingSnapshot)
                        return Task.FromResult(_indexSnapshot);
                }

                if (_indexingTask != null && !_indexingTask.IsCompleted && !pathMismatch)
                    return _indexingTask;

                string capturedInstallPath = currentInstallPath;
                taskToReturn = Task.Run(() => BuildAndPublishIndex(capturedInstallPath));
                _indexingTask = taskToReturn;
            }

            if (installPathChanged)
                ClearThumbnailCache();

            return taskToReturn;
        }

        private MapIndexSnapshot BuildAndPublishIndex(string installPath)
        {
            Dictionary<string, List<string>> filesByName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string docMapsDir = Path.Combine(Globals.DocumentPath, "Maps");
            ScanDirectoryTree(docMapsDir, filesByName, seenPaths);

            if (!string.IsNullOrEmpty(installPath))
            {
                string installMapsDir = Path.Combine(installPath, "Maps");
                if (!string.Equals(docMapsDir, installMapsDir, StringComparison.OrdinalIgnoreCase))
                {
                    ScanDirectoryTree(installMapsDir, filesByName, seenPaths);
                }
            }

            MapIndexSnapshot snapshot = new MapIndexSnapshot(installPath, DateTimeOffset.UtcNow, filesByName);

            lock (_indexLock)
            {
                if (string.Equals(_lastRequestedInstallPath ?? string.Empty, installPath, StringComparison.OrdinalIgnoreCase))
                {
                    Volatile.Write(ref _indexSnapshot, snapshot);
                }
            }

            return snapshot;
        }

        private static void ScanDirectoryTree(
            string rootDir,
            Dictionary<string, List<string>> filesByName,
            HashSet<string> seenPaths)
        {
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir))
                return;

            Stack<string> pendingDirs = new Stack<string>();
            HashSet<string> visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            pendingDirs.Push(rootDir);

            while (pendingDirs.Count > 0)
            {
                string currentDir = pendingDirs.Pop();
                if (!visitedDirs.Add(currentDir))
                    continue;

                try
                {
                    string[] files = Directory.GetFiles(currentDir);
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < files.Length; i++)
                    {
                        string filePath = files[i];
                        if (!IsWarcraftMapFile(filePath) || !seenPaths.Add(filePath))
                            continue;

                        string fileName = Path.GetFileName(filePath);
                        if (string.IsNullOrEmpty(fileName))
                            continue;

                        if (!filesByName.TryGetValue(fileName, out List<string> list))
                        {
                            list = new List<string>(1);
                            filesByName[fileName] = list;
                        }
                        list.Add(filePath);
                    }
                }
                catch
                {
                    // Skip unreadable directory entries safely.
                }

                try
                {
                    string[] subDirs = Directory.GetDirectories(currentDir);
                    Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

                    for (int i = subDirs.Length - 1; i >= 0; i--)
                    {
                        string subDir = subDirs[i];
                        try
                        {
                            if ((File.GetAttributes(subDir) & FileAttributes.ReparsePoint) != 0)
                                continue;
                        }
                        catch
                        {
                            continue;
                        }
                        pendingDirs.Push(subDir);
                    }
                }
                catch
                {
                    // Skip unreadable subdirectory listings safely.
                }
            }
        }

        private static bool IsWarcraftMapFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            return path.EndsWith(".w3x", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".w3m", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetNormalizedInstallPath()
        {
            try
            {
                string installPath = Settings.InstallPath;
                return string.IsNullOrWhiteSpace(installPath) ? string.Empty : installPath.Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private bool TryGetCached(CacheKey key, out string title, out byte[] pngBytes)
        {
            lock (_cacheLock)
            {
                if (_cacheMap.TryGetValue(key, out LinkedListNode<CacheNode> node))
                {
                    _lruList.Remove(node);
                    _lruList.AddFirst(node);
                    title = node.Value.Title;
                    pngBytes = node.Value.PngBytes;
                    return true;
                }
            }

            title = string.Empty;
            pngBytes = null;
            return false;
        }

        private void PutCached(CacheKey key, string title, byte[] pngBytes)
        {
            if (_disposed)
                return;

            lock (_cacheLock)
            {
                if (_cacheMap.TryGetValue(key, out LinkedListNode<CacheNode> existing))
                {
                    _lruList.Remove(existing);
                    _cacheMap.Remove(key);
                }

                while (_lruList.Count >= _maxEntries)
                {
                    LinkedListNode<CacheNode> oldest = _lruList.Last;
                    if (oldest == null)
                        break;
                    _lruList.RemoveLast();
                    _cacheMap.Remove(oldest.Value.Key);
                }

                LinkedListNode<CacheNode> node = new LinkedListNode<CacheNode>(new CacheNode(key, title, pngBytes));
                _lruList.AddFirst(node);
                _cacheMap[key] = node;
            }
        }

        private void ClearThumbnailCache()
        {
            lock (_cacheLock)
            {
                _cacheMap.Clear();
                _lruList.Clear();
            }
        }

        private static async Task<T> AwaitWithCancellation<T>(Task<T> task, CancellationToken ct)
        {
            if (task.IsCompleted || !ct.CanBeCanceled)
                return await task.ConfigureAwait(false);

            TaskCompletionSource<bool> cancelTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ct.Register(() => cancelTcs.TrySetResult(true)))
            {
                Task completed = await Task.WhenAny(task, cancelTcs.Task).ConfigureAwait(false);
                if (completed != task)
                    throw new OperationCanceledException(ct);
            }

            return await task.ConfigureAwait(false);
        }
    }
}
