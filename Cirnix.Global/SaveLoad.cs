using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;
using static Cirnix.Global.Globals;

namespace Cirnix.Global
{
    public class SaveLoad
    {
        private const int IoBufferSize = 16384;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly JsonSerializer Serializer = new JsonSerializer();

        private static string ResolvePath(string name)
            => Path.IsPathRooted(name) ? name : Path.Combine(ResourcePath, name);

        public static void RootCheck(string str)
        {
            string path = ResolvePath(str);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            if (!File.Exists(path))
            {
                using (File.Create(path)) { }
            }
        }

        public static bool TryLoad<T>(string name, out T result, out bool fileMissing)
        {
            result = default;
            fileMissing = false;

            if (string.IsNullOrWhiteSpace(name))
            {
                fileMissing = true;
                return false;
            }

            string path = ResolvePath(name);
            if (!File.Exists(path))
            {
                fileMissing = true;
                return false;
            }

            try
            {
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, IoBufferSize, FileOptions.SequentialScan))
                {
                    if (file.Length == 0)
                        return false;

                    using (GZipStream gzipStream = new GZipStream(file, CompressionMode.Decompress))
                    using (StreamReader reader = new StreamReader(gzipStream, Utf8NoBom, true, IoBufferSize))
                    using (JsonTextReader jsonReader = new JsonTextReader(reader))
                    {
                        result = Serializer.Deserialize<T>(jsonReader);
                        return true;
                    }
                }
            }
            catch
            {
                result = default;
                return false;
            }
        }

        public static T Load<T>(string name)
        {
            return TryLoad(name, out T result, out _) ? result : default;
        }

        public static void Save(string name, object obj)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("File name cannot be empty.", nameof(name));

            string path = ResolvePath(name);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string tmpPath = $"{path}.{Guid.NewGuid():N}.tmp";
            bool committed = false;
            try
            {
                using (FileStream fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, IoBufferSize))
                using (GZipStream gzipStream = new GZipStream(fs, CompressionMode.Compress))
                using (StreamWriter writer = new StreamWriter(gzipStream, Utf8NoBom, IoBufferSize))
                using (JsonTextWriter jsonWriter = new JsonTextWriter(writer))
                {
                    Serializer.Serialize(jsonWriter, obj);
                    jsonWriter.Flush();
                    writer.Flush();
                }

                // Target swap executes strictly AFTER GZipStream and FileStream are closed & flushed.
                if (File.Exists(path))
                    File.Replace(tmpPath, path, null, true);
                else
                    File.Move(tmpPath, path);

                committed = true;
            }
            finally
            {
                if (!committed)
                {
                    try
                    {
                        if (File.Exists(tmpPath)) File.Delete(tmpPath);
                    }
                    catch { }
                }
            }
        }
    }
}
