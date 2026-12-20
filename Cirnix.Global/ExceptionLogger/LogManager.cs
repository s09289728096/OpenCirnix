using System;
using System.IO;
using System.Text;

namespace Cirnix.Global
{
    public static class LogManager
    {
        private static readonly object _logLock = new object();

        private static string GetLogPath()
        {
            try
            {
                if (!string.IsNullOrEmpty(Globals.ResourcePath))
                {
                    if (!Directory.Exists(Globals.ResourcePath))
                        Directory.CreateDirectory(Globals.ResourcePath);
                    return Path.Combine(Globals.ResourcePath, "CirnixError.log");
                }
            }
            catch { }
            return "CirnixError.log";
        }

        public static void Write(string pContent)
        {
            Write(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), pContent);
        }

        public static void Write(string pDate, string pContent)
        {
            lock (_logLock)
            {
                try
                {
                    using (StreamWriter writer = new StreamWriter(GetLogPath(), true, Encoding.UTF8))
                    {
                        writer.WriteLine(pDate);
                        writer.WriteLine(pContent);
                    }
                }
                catch { }
            }
        }
    }
}
