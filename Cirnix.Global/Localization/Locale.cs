using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace Cirnix.Global
{
    public static class Locale
    {
        public const string DefaultLocaleCode = "zh-TW";
        public static readonly string[] SupportedLocales = { "zh-TW", "zh-CN", "ko-KR" };

        private sealed class LocaleSnapshot
        {
            public readonly string Code;
            public readonly CultureInfo Culture;
            public readonly IReadOnlyDictionary<string, string> Entries;

            public LocaleSnapshot(string code, CultureInfo culture, IReadOnlyDictionary<string, string> entries)
            {
                Code = code;
                Culture = culture;
                Entries = entries;
            }
        }

        private static readonly string OverrideDirectory = Path.Combine(Globals.ResourcePath, "Locales");
        private static readonly object WriteLock = new object();
        private static LocaleSnapshot _snapshot;

        public static event Action LanguageChanged;

        static Locale()
        {
            _snapshot = BuildSnapshot(DefaultLocaleCode);
        }

        public static string CurrentCode => Volatile.Read(ref _snapshot).Code;

        public static CultureInfo CurrentCulture => Volatile.Read(ref _snapshot).Culture;

        public static CultureInfo CurrentLocale {
            get => Volatile.Read(ref _snapshot).Culture;
            set {
                if (value == null) return;
                SetLocale(NormalizeSupportedCode(value.Name) ?? DefaultLocaleCode, persist: true);
            }
        }

        public static void Init()
        {
            string saved = null;
            try
            {
                saved = Settings.Language;
            }
            catch
            {
                saved = null;
            }

            string target = NormalizeSupportedCode(saved) ?? DetectSystemLocale();
            LocaleSnapshot next = BuildSnapshot(target);
            Volatile.Write(ref _snapshot, next);

            try
            {
                MixtapeDeployer.SyncLanguage(target);
            }
            catch
            {
                // Best effort sync during initialization.
            }
        }

        public static bool SetLocale(string code, bool persist = true)
        {
            string canonical = NormalizeSupportedCode(code);
            if (canonical == null) return false;

            Action handlers;
            lock (WriteLock)
            {
                LocaleSnapshot next = BuildSnapshot(canonical);
                Volatile.Write(ref _snapshot, next);

                if (persist)
                {
                    try
                    {
                        Settings.Language = canonical;
                    }
                    catch (Exception ex)
                    {
                        LogManager.Write($"Locale.SetLocale persist failed: {ex.GetType().Name}: {ex.Message}");
                    }
                }

                try
                {
                    MixtapeDeployer.SyncLanguage(canonical);
                }
                catch
                {
                    // Best effort sync to Cirnix.ini.
                }

                handlers = LanguageChanged;
            }

            handlers?.Invoke();
            return true;
        }

        public static string DetectSystemLocale()
        {
            try
            {
                CultureInfo ui = CultureInfo.CurrentUICulture;
                string name = ui?.Name ?? string.Empty;
                if (name.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
                    return "ko-KR";
                if (name.StartsWith("zh-CN", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("zh-SG", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase))
                    return "zh-CN";
                if (name.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("zh-MO", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase))
                    return "zh-TW";
            }
            catch
            {
                // Fall back to DefaultLocaleCode below.
            }
            return DefaultLocaleCode;
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            LocaleSnapshot snap = Volatile.Read(ref _snapshot);
            return snap.Entries.TryGetValue(key, out string value) ? value : key;
        }

        public static string T(string key, params object[] args)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            LocaleSnapshot snap = Volatile.Read(ref _snapshot);
            if (!snap.Entries.TryGetValue(key, out string format))
                return key;

            if (args == null || args.Length == 0)
                return format;

            try
            {
                return string.Format(snap.Culture, format, args);
            }
            catch (FormatException)
            {
                return format;
            }
        }

        /// <summary>
        /// Applies Korean postposition (받침) rules when active locale is ko-KR;
        /// formats cleanly as a quoted name (or empty string) for Chinese locales.
        /// </summary>
        public static string Postposition(string name, string consonant, string vowel, bool includeName = true)
        {
            string safeName = name ?? string.Empty;
            if (!string.Equals(CurrentCode, "ko-KR", StringComparison.Ordinal))
                return includeName ? $"'{safeName}'" : string.Empty;

            if (safeName.Length == 0)
                return $"{(includeName ? "''" : string.Empty)}{consonant}";

            char last = safeName[safeName.Length - 1];
            if (last < 0xAC00 || last > 0xD7A3)
                return $"{(includeName ? $"'{safeName}'" : string.Empty)}({consonant}){vowel}";

            string picked = (last - 0xAC00) % 28 > 0 ? consonant : vowel;
            return $"{(includeName ? $"'{safeName}'" : string.Empty)}{picked}";
        }

        public static string IsKoreanBlock(string name, string firstValue, string secondValue, bool isNameAdd = true)
            => Postposition(name, firstValue, secondValue, isNameAdd);

        private static string NormalizeSupportedCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;
            string trimmed = code.Trim();
            for (int i = 0; i < SupportedLocales.Length; i++)
            {
                if (string.Equals(SupportedLocales[i], trimmed, StringComparison.OrdinalIgnoreCase))
                    return SupportedLocales[i];
            }
            return null;
        }

        private static LocaleSnapshot BuildSnapshot(string canonicalCode)
        {
            Dictionary<string, string> merged = new Dictionary<string, string>(StringComparer.Ordinal);

            // Base layer: zh-TW guarantees every known key resolves cleanly.
            OverlayEmbeddedResource(merged, DefaultLocaleCode);

            if (!string.Equals(canonicalCode, DefaultLocaleCode, StringComparison.Ordinal))
                OverlayEmbeddedResource(merged, canonicalCode);

            // Optional user override file in %APPDATA%\Cirnix\Locales\{code}.json.
            OverlayUserOverride(merged, canonicalCode);

            CultureInfo culture;
            try
            {
                culture = CultureInfo.GetCultureInfo(canonicalCode);
            }
            catch
            {
                culture = CultureInfo.GetCultureInfo(DefaultLocaleCode);
            }

            return new LocaleSnapshot(canonicalCode, culture, new ReadOnlyDictionary<string, string>(merged));
        }

        private static void OverlayEmbeddedResource(Dictionary<string, string> target, string code)
        {
            string resourceName = $"Cirnix.Global.Localization.Resources.{code}.json";
            Assembly asm = typeof(Locale).Assembly;
            try
            {
                using (Stream stream = asm.GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return;
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                    {
                        MergeJson(target, reader.ReadToEnd());
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.Write($"Locale failed reading embedded '{resourceName}': {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void OverlayUserOverride(Dictionary<string, string> target, string code)
        {
            try
            {
                string overridePath = Path.Combine(OverrideDirectory, $"{code}.json");
                if (!File.Exists(overridePath)) return;
                string json = File.ReadAllText(overridePath, Encoding.UTF8);
                MergeJson(target, json);
            }
            catch (Exception ex)
            {
                LogManager.Write($"Locale failed reading override for '{code}': {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void MergeJson(Dictionary<string, string> target, string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return;
            Dictionary<string, string> parsed = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
            if (parsed == null) return;
            foreach (KeyValuePair<string, string> kv in parsed)
            {
                if (!string.IsNullOrEmpty(kv.Key) && kv.Value != null)
                    target[kv.Key] = kv.Value;
            }
        }
    }
}
