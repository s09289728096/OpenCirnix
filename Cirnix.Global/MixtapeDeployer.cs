using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Cirnix.Global
{
    public enum MixDeployStatus
    {
        UpToDate,
        Installed,
        Upgraded,
        CustomSkipped,
        NoInstallPath,
        Failed
    }

    public static class MixtapeDeployer
    {
        public const string IniSection = "Cirnix";
        public const string IniFileName = "Cirnix.ini";
        public const string MixFileName = "Cirnix.mix";
        public const string KeyManaBar = "Mana Bar";
        public const string KeyShowAsMs = "Show AS & MS in Number";
        public const string KeyLanguage = "Language";

        /// <summary>
        /// Verified SHA-256 hashes of all known legacy Cirnix.mix revisions from git history.
        /// Unknown/custom Cirnix.mix binaries are never overwritten automatically.
        /// </summary>
        private static readonly HashSet<string> LegacyMixHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "63cbd4776802bc8a0ccf396c5659963dd393be7339268c63a143bb1b637fbdd4",
            "fd3ab0d15e5c93cbd5e320e50633d488fca970f866ab58d8fb3351cc7a142063",
            "0f4cab4b32545f3a638bac7ba196d55377d34cfa30c71505961769047d4c8b29",
            "439816a2b84f27e015b531900fd5d65c08f95c89f8b7f018f4a97ee655806e5f",
            "5e373c0442be978023f564e657744396cb6d476eb74f8cf6b6e7de689360cb2c",
            "7cd2459ead7b56d4d88ba3c3c9e2dcc755981e0b9c51f969138556bcc3d2b772",
            "d91d83360d4fedf89c5ca7e5152f3a3f0f2e824f2d708961b4a71d08781a214e",
            "e340c295c4cf9b3ab4e9f60dd4954475b204f1267b209afe6b15f78c51fe1f41",
            "2c1dc346eb6c6f26d2d4934fee92bfa5590d345021cc2e92e0b53b414bddb47d",
            "510153efc8c4dac8c88b51749efee0fb054b41579d6e48715069d372f033b58d",
            "850d314f8a86e3d22009b1e8908434df791c6e22f30678bff57f1e305609e935"
        };

        private static readonly char[] HexChars = "0123456789abcdef".ToCharArray();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool WritePrivateProfileStringW(
            string lpAppName,
            string lpKeyName,
            string lpString,
            string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetPrivateProfileIntW(
            string lpAppName,
            string lpKeyName,
            int nDefault,
            string lpFileName);

        public static IReadOnlyCollection<string> KnownLegacyHashes => LegacyMixHashes;

        public static bool IsKnownLegacyHash(string sha256Hex)
            => !string.IsNullOrWhiteSpace(sha256Hex) && LegacyMixHashes.Contains(sha256Hex.Trim());

        public static string GetIniPath(string installPath)
            => string.IsNullOrWhiteSpace(installPath) ? null : Path.Combine(installPath, IniFileName);

        public static string GetMixPath(string installPath)
            => string.IsNullOrWhiteSpace(installPath) ? null : Path.Combine(installPath, MixFileName);

        public static string GetEmbeddedMixSha256()
        {
            byte[] embedded = Properties.Resources.Cirnix;
            return embedded != null ? ComputeSha256Hex(embedded) : string.Empty;
        }

        public static MixDeployStatus EnsureMixInstalled(string installPath, bool defaultShowAsMs = false)
        {
            if (string.IsNullOrWhiteSpace(installPath) || !Directory.Exists(installPath))
                return MixDeployStatus.NoInstallPath;

            try
            {
                byte[] embedded = Properties.Resources.Cirnix;
                if (embedded == null || embedded.Length == 0)
                    return MixDeployStatus.Failed;

                string embeddedHash = ComputeSha256Hex(embedded);
                string mixPath = GetMixPath(installPath);
                string iniPath = GetIniPath(installPath);

                if (!File.Exists(mixPath))
                {
                    WriteFileAtomic(mixPath, embedded);
                    EnsureIniDefaults(iniPath, defaultShowAsMs);
                    SyncLanguage(installPath, Locale.CurrentCode);
                    return MixDeployStatus.Installed;
                }

                string installedHash = ComputeFileSha256Hex(mixPath);
                if (string.Equals(installedHash, embeddedHash, StringComparison.OrdinalIgnoreCase))
                {
                    if (!File.Exists(iniPath))
                        EnsureIniDefaults(iniPath, defaultShowAsMs);
                    SyncLanguage(installPath, Locale.CurrentCode);
                    return MixDeployStatus.UpToDate;
                }

                if (LegacyMixHashes.Contains(installedHash))
                {
                    WriteFileAtomic(mixPath, embedded);
                    if (!File.Exists(iniPath))
                        EnsureIniDefaults(iniPath, defaultShowAsMs);
                    // Preserve existing Mana Bar / Show AS & MS values in Cirnix.ini; only sync Language.
                    SyncLanguage(installPath, Locale.CurrentCode);
                    return MixDeployStatus.Upgraded;
                }

                return MixDeployStatus.CustomSkipped;
            }
            catch (Exception ex)
            {
                LogManager.Write($"MixtapeDeployer.EnsureMixInstalled failed: {ex.GetType().Name}: {ex.Message}");
                return MixDeployStatus.Failed;
            }
        }

        public static void SyncLanguage(string localeCode)
        {
            string installPath = Settings.InstallPath;
            if (!string.IsNullOrWhiteSpace(installPath))
                SyncLanguage(installPath, localeCode);
        }

        public static void SyncLanguage(string installPath, string localeCode)
        {
            if (string.IsNullOrWhiteSpace(installPath) || !Directory.Exists(installPath))
                return;

            string iniPath = GetIniPath(installPath);
            string canonical = NormalizeLocaleCode(localeCode);
            try
            {
                WritePrivateProfileStringW(IniSection, KeyLanguage, canonical, iniPath);
            }
            catch (Exception ex)
            {
                LogManager.Write($"MixtapeDeployer.SyncLanguage failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        public static bool ReadIniBool(string installPath, string key)
        {
            if (string.IsNullOrWhiteSpace(installPath) || string.IsNullOrWhiteSpace(key))
                return false;

            string iniPath = GetIniPath(installPath);
            if (!File.Exists(iniPath)) return false;
            return GetPrivateProfileIntW(IniSection, key, 0, iniPath) == 1;
        }

        public static void WriteIniBool(string installPath, string key, bool value)
        {
            if (string.IsNullOrWhiteSpace(installPath) || string.IsNullOrWhiteSpace(key) || !Directory.Exists(installPath))
                return;

            WritePrivateProfileStringW(IniSection, key, value ? "1" : "0", GetIniPath(installPath));
        }

        private static void EnsureIniDefaults(string iniPath, bool defaultShowAsMs)
        {
            if (!File.Exists(iniPath))
            {
                WritePrivateProfileStringW(IniSection, KeyManaBar, "0", iniPath);
                WritePrivateProfileStringW(IniSection, KeyShowAsMs, defaultShowAsMs ? "1" : "0", iniPath);
            }
        }

        private static string NormalizeLocaleCode(string code)
        {
            if (string.Equals(code, "zh-CN", StringComparison.OrdinalIgnoreCase)) return "zh-CN";
            if (string.Equals(code, "ko-KR", StringComparison.OrdinalIgnoreCase)) return "ko-KR";
            return Locale.DefaultLocaleCode;
        }

        private static void WriteFileAtomic(string targetPath, byte[] bytes)
        {
            string tmpPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
            bool committed = false;
            try
            {
                using (FileStream fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }

                if (File.Exists(targetPath))
                    File.Replace(tmpPath, targetPath, null, true);
                else
                    File.Move(tmpPath, targetPath);

                committed = true;
            }
            finally
            {
                if (!committed)
                {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                }
            }
        }

        private static string ComputeFileSha256Hex(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, FileOptions.SequentialScan))
            using (SHA256 sha = SHA256.Create())
            {
                return ToHex(sha.ComputeHash(fs));
            }
        }

        private static string ComputeSha256Hex(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return ToHex(sha.ComputeHash(bytes));
            }
        }

        private static string ToHex(byte[] hash)
        {
            char[] chars = new char[hash.Length * 2];
            int j = 0;
            for (int i = 0; i < hash.Length; i++)
            {
                byte b = hash[i];
                chars[j++] = HexChars[b >> 4];
                chars[j++] = HexChars[b & 0x0F];
            }
            return new string(chars);
        }
    }
}
