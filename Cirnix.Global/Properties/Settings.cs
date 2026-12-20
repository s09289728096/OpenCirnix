using System;
using System.Collections.Generic;
using CirnoLib.Settings;

namespace Cirnix.Global
{
    public static class Settings
    {
        // useCache: false avoids CirnoLib's unlocked Dictionary cache and pre-write poisoning.
        // Settings.cs owns the single thread-safe typed cache, publishing ONLY after Registry write succeeds.
        private static readonly CryptoRegistryComponent Reg = new CryptoRegistryComponent(@"BlacklightsC\Cirnix", "チルノ⑨", false);
        private static readonly object RegLock = new object();

        private static readonly Dictionary<string, int> IntCache = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, bool> BoolCache = new Dictionary<string, bool>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> FloatCache = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> StringCache = new Dictionary<string, string>(StringComparer.Ordinal);

        private static int GetInt(string name, int defaultValue = 0)
        {
            lock (RegLock)
            {
                if (IntCache.TryGetValue(name, out int cached))
                    return cached;
                int value = Reg.GetInt32(name, defaultValue);
                IntCache[name] = value;
                return value;
            }
        }

        private static void SetInt(string name, int value)
        {
            lock (RegLock)
            {
                if (IntCache.TryGetValue(name, out int cached) && cached == value)
                    return;
                Reg.SetValue(name, value);
                IntCache[name] = value;
            }
        }

        private static bool GetBool(string name, bool defaultValue = false)
        {
            lock (RegLock)
            {
                if (BoolCache.TryGetValue(name, out bool cached))
                    return cached;
                bool value = Reg.GetBoolean(name, defaultValue);
                BoolCache[name] = value;
                return value;
            }
        }

        private static void SetBool(string name, bool value)
        {
            lock (RegLock)
            {
                if (BoolCache.TryGetValue(name, out bool cached) && cached == value)
                    return;
                Reg.SetValue(name, value);
                BoolCache[name] = value;
            }
        }

        private static float GetFloat(string name, float defaultValue = 0f)
        {
            lock (RegLock)
            {
                if (FloatCache.TryGetValue(name, out float cached))
                    return cached;
                float value = Reg.GetSingle(name, defaultValue);
                FloatCache[name] = value;
                return value;
            }
        }

        private static void SetFloat(string name, float value)
        {
            lock (RegLock)
            {
                if (FloatCache.TryGetValue(name, out float cached) && cached.Equals(value))
                    return;
                Reg.SetValue(name, value);
                FloatCache[name] = value;
            }
        }

        private static string GetString(string name, string defaultValue = "")
        {
            lock (RegLock)
            {
                if (StringCache.TryGetValue(name, out string cached))
                    return cached;
                string value = Reg.GetString(name, defaultValue);
                StringCache[name] = value;
                return value;
            }
        }

        private static void SetString(string name, string value)
        {
            string normalized = value ?? string.Empty;
            lock (RegLock)
            {
                if (StringCache.TryGetValue(name, out string cached) && string.Equals(cached, normalized, StringComparison.Ordinal))
                    return;
                Reg.SetValue(name, normalized);
                StringCache[name] = normalized;
            }
        }

        public static void InvalidateCache()
        {
            lock (RegLock)
            {
                IntCache.Clear();
                BoolCache.Clear();
                FloatCache.Clear();
                StringCache.Clear();
            }
        }

        public static void MigrateLegacyBlockKeys()
        {
            lock (RegLock)
            {
                if (IsBlockKeyMigrated) return;

                int legacyType = SmartKeyPreventionType;
                if (legacyType == 1)
                {
                    IsBlockEsc = true;
                    IsBlockSpace = false;
                }
                else if (legacyType == 2)
                {
                    IsBlockEsc = false;
                    IsBlockSpace = true;
                }
                // For legacyType 0/3 (or interrupted retry where SmartKeyPreventionType is already 0),
                // leave existing IsBlockEsc / IsBlockSpace values untouched (default false on fresh install).

                if (legacyType != 0)
                {
                    SmartKeyPreventionType = 0;
                }

                // Write migration marker LAST so partial failure safely retries on next launch.
                IsBlockKeyMigrated = true;
            }
        }

        public static int GlobalDelay {
            get => GetInt(nameof(GlobalDelay), 500);
            set => SetInt(nameof(GlobalDelay), value);
        }
        public static string MapType {
            get => GetString(nameof(MapType), "Eden RPG");
            set => SetString(nameof(MapType), value);
        }
        public static string HeroType {
            get => GetString(nameof(HeroType), "미지정");
            set => SetString(nameof(HeroType), value);
        }
        public static string CommandPreset1 {
            get => GetString(nameof(CommandPreset1), "-시야 150");
            set => SetString(nameof(CommandPreset1), value);
        }
        public static string CommandPreset2 {
            get => GetString(nameof(CommandPreset2), "-시야 150");
            set => SetString(nameof(CommandPreset2), value);
        }
        public static string CommandPreset3 {
            get => GetString(nameof(CommandPreset3), "-시야 150");
            set => SetString(nameof(CommandPreset3), value);
        }
        public static int SelectedCommand {
            get => GetInt(nameof(SelectedCommand), 1);
            set => SetInt(nameof(SelectedCommand), value);
        }
        public static int GameDelay {
            get => GetInt(nameof(GameDelay), 15);
            set => SetInt(nameof(GameDelay), value);
        }
        public static bool IsAutoHp {
            get => GetBool(nameof(IsAutoHp));
            set => SetBool(nameof(IsAutoHp), value);
        }
        public static string SaveFilePath {
            get => GetString(nameof(SaveFilePath), "\\Grabiti\'s RPG Creator\\Eden RPG∫Eden RPG∫낙원 RPG");
            set => SetString(nameof(SaveFilePath), value);
        }
        public static bool IsAutoReplay {
            get => GetBool(nameof(IsAutoReplay), true);
            set => SetBool(nameof(IsAutoReplay), value);
        }
        public static float StartSpeed {
            get => GetFloat(nameof(StartSpeed), 0.01f);
            set => SetFloat(nameof(StartSpeed), value);
        }
        public static float CameraDistance {
            get => GetFloat(nameof(CameraDistance), 1650);
            set => SetFloat(nameof(CameraDistance), value);
        }
        public static float CameraAngleX {
            get => GetFloat(nameof(CameraAngleX), 90);
            set => SetFloat(nameof(CameraAngleX), value);
        }
        public static float CameraAngleY {
            get => GetFloat(nameof(CameraAngleY), 304);
            set => SetFloat(nameof(CameraAngleY), value);
        }
        public static int KeyMap7 {
            get => GetInt(nameof(KeyMap7));
            set => SetInt(nameof(KeyMap7), value);
        }
        public static int KeyMap8 {
            get => GetInt(nameof(KeyMap8));
            set => SetInt(nameof(KeyMap8), value);
        }
        public static int KeyMap4 {
            get => GetInt(nameof(KeyMap4));
            set => SetInt(nameof(KeyMap4), value);
        }
        public static int KeyMap5 {
            get => GetInt(nameof(KeyMap5));
            set => SetInt(nameof(KeyMap5), value);
        }
        public static int KeyMap1 {
            get => GetInt(nameof(KeyMap1));
            set => SetInt(nameof(KeyMap1), value);
        }
        public static int KeyMap2 {
            get => GetInt(nameof(KeyMap2));
            set => SetInt(nameof(KeyMap2), value);
        }
        public static int SmartKeyFlag {
            get => GetInt(nameof(SmartKeyFlag));
            set => SetInt(nameof(SmartKeyFlag), value);
        }
        public static bool IsKeyRemapped {
            get => GetBool(nameof(IsKeyRemapped));
            set => SetBool(nameof(IsKeyRemapped), value);
        }
        public static bool NoSavedReplaySave {
            get => GetBool(nameof(NoSavedReplaySave));
            set => SetBool(nameof(NoSavedReplaySave), value);
        }
        public static bool IsConvertScreenShot {
            get => GetBool(nameof(IsConvertScreenShot), true);
            set => SetBool(nameof(IsConvertScreenShot), value);
        }
        public static string ConvertExtention {
            get => GetString(nameof(ConvertExtention), "png");
            set => SetString(nameof(ConvertExtention), value);
        }
        public static bool IsOriginalRemove {
            get => GetBool(nameof(IsOriginalRemove), true);
            set => SetBool(nameof(IsOriginalRemove), value);
        }
        public static bool IsGrabitiSaveAutoAdd {
            get => GetBool(nameof(IsGrabitiSaveAutoAdd), true);
            set => SetBool(nameof(IsGrabitiSaveAutoAdd), value);
        }
        public static bool IsCommandHide {
            get => GetBool(nameof(IsCommandHide));
            set => SetBool(nameof(IsCommandHide), value);
        }
        public static bool IsFixClipboard {
            get => GetBool(nameof(IsFixClipboard));
            set => SetBool(nameof(IsFixClipboard), value);
        }
        public static int ChannelChatBGColor {
            get => GetInt(nameof(ChannelChatBGColor), -12566464);
            set => SetInt(nameof(ChannelChatBGColor), value);
        }
        public static bool IsChannelChatDetect {
            get => GetBool(nameof(IsChannelChatDetect));
            set => SetBool(nameof(IsChannelChatDetect), value);
        }
        public static bool IsMemoryOptimize {
            get => GetBool(nameof(IsMemoryOptimize));
            set => SetBool(nameof(IsMemoryOptimize), value);
        }
        public static int MemoryOptimizeCoolDown {
            get => GetInt(nameof(MemoryOptimizeCoolDown), 10);
            set => SetInt(nameof(MemoryOptimizeCoolDown), value);
        }
        public static bool IsOptimizeAfterEndGame {
            get => GetBool(nameof(IsOptimizeAfterEndGame), true);
            set => SetBool(nameof(IsOptimizeAfterEndGame), value);
        }
        public static bool IsSmartKeyClickPrevention {
            get => GetBool(nameof(IsSmartKeyClickPrevention));
            set => SetBool(nameof(IsSmartKeyClickPrevention), value);
        }
        public static bool IsCheatMapCheck {
            get => GetBool(nameof(IsCheatMapCheck));
            set => SetBool(nameof(IsCheatMapCheck), value);
        }
        public static bool IsAutoLoad {
            get => GetBool(nameof(IsAutoLoad));
            set => SetBool(nameof(IsAutoLoad), value);
        }
        public static string InstallPath {
            get => GetString(nameof(InstallPath));
            set => SetString(nameof(InstallPath), value);
        }
        public static string HotkeyChat {
            get => GetString(nameof(HotkeyChat), "∫0∫False∫∫0∫False∫∫0∫False∫∫0∫False∫∫0∫False∫∫0∫False∫∫0∫False∫∫0∫False∫∫0∫False∫ ∫0∫False");
            set => SetString(nameof(HotkeyChat), value);
        }
        public static bool IsAutoFrequency {
            get => GetBool(nameof(IsAutoFrequency), true);
            set => SetBool(nameof(IsAutoFrequency), value);
        }
        public static int ChatFrequency {
            get => GetInt(nameof(ChatFrequency));
            set => SetInt(nameof(ChatFrequency), value);
        }
        public static int SmartKeyPreventionType {
            get => GetInt(nameof(SmartKeyPreventionType), 3);
            set => SetInt(nameof(SmartKeyPreventionType), value);
        }
        public static string AutoMouse {
            get => GetString(nameof(AutoMouse), "100∫0∫0∫False");
            set => SetString(nameof(AutoMouse), value);
        }
        public static bool BetaUser {
            get => GetBool(nameof(BetaUser));
            set => SetBool(nameof(BetaUser), value);
        }
        public static string Language {
            get => GetString(nameof(Language), string.Empty);
            set => SetString(nameof(Language), value);
        }
        public static bool IsBlockEsc {
            get => GetBool(nameof(IsBlockEsc), false);
            set => SetBool(nameof(IsBlockEsc), value);
        }
        public static bool IsBlockSpace {
            get => GetBool(nameof(IsBlockSpace), false);
            set => SetBool(nameof(IsBlockSpace), value);
        }
        public static bool IsBlockKeyMigrated {
            get => GetBool(nameof(IsBlockKeyMigrated), false);
            set => SetBool(nameof(IsBlockKeyMigrated), value);
        }
    }
}
