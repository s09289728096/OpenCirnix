using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Cirnix.Forms.Update;
using Cirnix.Global;
using Cirnix.Global.ServerStatus;
using Cirnix.KeyHook;
using Cirnix.Memory;
using Cirnix.Worker;
using Newtonsoft.Json;

namespace Cirnix.Tests
{
    internal static class RegressionTests
    {
        private const uint PROCESS_ACCESS_PRIMARY = 0x0438; // VM_OPERATION | VM_READ | VM_WRITE | QUERY_INFORMATION
        private const uint MEM_COMMIT = 0x1000;
        private const uint MEM_RESERVE = 0x2000;
        private const uint MEM_RELEASE = 0x8000;
        private const uint PAGE_READWRITE = 0x04;
        private const uint GR_GDIOBJECTS = 0;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAlloc(IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool VirtualFree(IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

        [DllImport("user32.dll")]
        private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);

        public static void RegisterTests(Action<string, Action> add)
        {
            // Req 1: i18n
            add("Req1_LocaleJson_Parity_KeysPlaceholdersNonEmpty", TestLocaleJsonParity);
            add("Req1_Locale_SwitchFallbackAndPostposition", TestLocaleSwitchAndPostposition);
            add("Req1_SaveCategoryResolver_DualDirectoryPreserved", TestSaveCategoryResolverDualDirs);
            add("Req1_OptionForm_SevenTabsBoundsAndBlockCheckboxes", TestOptionFormSevenTabsAndBlockCheckboxes);

            // Req 2: RoomList & MPQ Coordinator
            add("Req2_FateAnotherRoomProvider_ParseJson_Comprehensive", TestFateAnotherParseJson);
            add("Req2_RoomListEngine_DiffBackoffAndStaleRetention", TestRoomListEngineDiffBackoffAndStale);
            add("Req2_MpqAccessCoordinator_ParallelSerialization", TestMpqAccessCoordinatorSerialization);
            add("Req2_FateAnotherRoomProvider_LiveHttpsProbe", TestFateAnotherLiveHttpsProbe);

            // Req 4: Independent ESC/Space
            add("Req4_IndependentBlockEscSpace_MatrixAndFailOpen", TestIndependentBlockEscSpaceMatrix);
            add("Req4_BlockKey_ConflictProtection", TestBlockKeyConflictProtection);

            // Req 3: Bugfixes B1-B30 & P1-P12
            add("Req3_B1_SaveLoad_BoundarySizesAndCorruptDistinction", TestSaveLoadBoundaryAndCorrupt);
            add("Req3_B2_ClipboardConverter_EncodeAndSetter", TestClipboardConverterEncodeAndSetter);
            add("Req3_B3_B4_P3_Memory_LifecycleTryReadSearchLoadedMap", TestMemoryLifecycleTryReadSearchLoadedMap);
            add("Req3_B5_B6_Message_Utf8NullLeadingNullReceiverState", TestMessageUtf8NullAndReceiverState);
            add("Req3_B14_HotKey_SmartKeyNoneBitwiseUnregister", TestHotKeySmartKeyState);
            add("Req3_B15_B16_P5_Globals_SaveCodesAndCheatScanParity", TestGlobalsSaveCodesAndCheatParity);
            add("Req3_B18_P2_TgaReader_OrientationsRleOverflowGdiLeak", TestTgaReaderComprehensiveAndGdiLeak);
            add("Req3_B24_BanList_Utf8BoundsAndMatching", TestBanListUtf8BoundsAndMatching);
            add("Req3_B28_P9_SetRTBText_ColorsNewAppendMiddleNewline", TestSetRTBTextComprehensive);
            add("Req3_P1_P12_ReadFileAndCryptographyVectors", TestReadFileAndCryptographyVectors);

            // Req 5: Updater & AppVersion
            add("Req5_AppVersion_ParseAndOrderingMatrix", TestAppVersionParseAndOrdering);
            add("Req5_Release_ExactAssetSelection", TestReleaseExactAssetSelection);
            add("Req5_ReleaseChecker_ParseReleasesJson", TestReleaseCheckerParseReleasesJson);
            add("Req5_UpdateForm_Sha256SumsAndApplyUpdateCoreUnicode", TestUpdateFormSha256AndApplyUpdateCore);
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{message} (expected: '{expected}', actual: '{actual}')");
        }

        private static string CreateTempDir(string prefix)
        {
            string dir = Path.Combine(Path.GetTempPath(), $"{prefix}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void SafeDeleteDir(string dir)
        {
            try
            {
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch { }
        }

        #region Req 1: i18n
        private static void TestLocaleJsonParity()
        {
            Assembly asm = typeof(Locale).Assembly;
            string[] codes = { "zh-TW", "zh-CN", "ko-KR" };
            var dicts = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            Regex placeholderRegex = new Regex(@"\{([0-3])\}", RegexOptions.Compiled);

            foreach (string code in codes)
            {
                string resName = $"Cirnix.Global.Localization.Resources.{code}.json";
                using (Stream stream = asm.GetManifestResourceStream(resName))
                {
                    AssertTrue(stream != null, $"Missing embedded resource: {resName}");
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                    {
                        string json = reader.ReadToEnd();
                        var parsed = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
                        AssertTrue(parsed != null && parsed.Count > 100, $"Invalid or empty locale JSON: {code}");
                        foreach (var kv in parsed)
                        {
                            AssertTrue(!string.IsNullOrWhiteSpace(kv.Value), $"Empty value for key '{kv.Key}' in {code}");
                        }
                        dicts[code] = parsed;
                    }
                }
            }

            var baseDict = dicts["zh-TW"];
            foreach (string code in new[] { "zh-CN", "ko-KR" })
            {
                var other = dicts[code];
                var missing = baseDict.Keys.Where(k => !other.ContainsKey(k)).ToList();
                var extra = other.Keys.Where(k => !baseDict.ContainsKey(k)).ToList();
                AssertTrue(missing.Count == 0, $"{code} missing keys: {string.Join(", ", missing.Take(5))}");
                AssertTrue(extra.Count == 0, $"{code} extra keys: {string.Join(", ", extra.Take(5))}");

                foreach (string key in baseDict.Keys)
                {
                    string basePh = string.Join(",", placeholderRegex.Matches(baseDict[key]).Cast<Match>().Select(m => m.Value).Distinct().OrderBy(x => x));
                    string otherPh = string.Join(",", placeholderRegex.Matches(other[key]).Cast<Match>().Select(m => m.Value).Distinct().OrderBy(x => x));
                    AssertEqual(basePh, otherPh, $"Placeholder mismatch for '{key}' in {code}");
                }
            }
        }

        private static void TestLocaleSwitchAndPostposition()
        {
            string origCode = Locale.CurrentCode;
            try
            {
                foreach (string code in new[] { "zh-TW", "zh-CN", "ko-KR" })
                {
                    AssertTrue(Locale.SetLocale(code, persist: false), $"SetLocale('{code}') failed");
                    AssertEqual(code, Locale.CurrentCode, "CurrentCode mismatch");
                    string opt = Locale.T("Main.BtnOption");
                    AssertTrue(!string.IsNullOrWhiteSpace(opt) && opt != "Main.BtnOption", $"Missing Main.BtnOption in {code}");
                }

                AssertTrue(!Locale.SetLocale("fr-FR", persist: false), "Invalid locale should return false");
                AssertEqual("ko-KR", Locale.CurrentCode, "Invalid locale fallback changed CurrentCode unexpectedly");

                // Korean 받침 rules under ko-KR
                AssertEqual("'에덴'을", Locale.Postposition("에덴", "을", "를"), "Consonant batchim failed");
                AssertEqual("'카르마'를", Locale.Postposition("카르마", "을", "를"), "Vowel batchim failed");
                AssertEqual("'ABC'(을)를", Locale.Postposition("ABC", "을", "를"), "Non-Hangul batchim failed");
                AssertEqual("을", Locale.Postposition("에덴", "을", "를", includeName: false), "includeName=false failed");

                // Chinese formatting under zh-TW & zh-CN
                AssertTrue(Locale.SetLocale("zh-TW", persist: false), "SetLocale zh-TW failed");
                AssertEqual("'에덴'", Locale.Postposition("에덴", "을", "를"), "zh-TW Postposition failed");
                AssertEqual(string.Empty, Locale.Postposition("에덴", "을", "를", includeName: false), "zh-TW includeName=false failed");

                AssertTrue(Locale.SetLocale("zh-CN", persist: false), "SetLocale zh-CN failed");
                AssertEqual("'카르마'", Locale.Postposition("카르마", "을", "를"), "zh-CN Postposition failed");
            }
            finally
            {
                Locale.SetLocale(origCode, persist: false);
            }
        }

        private static void TestSaveCategoryResolverDualDirs()
        {
            string tempDir = CreateTempDir("cirnix_savecat");
            try
            {
                string korDir = Path.Combine(tempDir, SaveCategoryResolver.DefaultKoreanCategory);
                string chsDir = Path.Combine(tempDir, SaveCategoryResolver.DefaultChineseCategory);
                Directory.CreateDirectory(korDir);
                Directory.CreateDirectory(chsDir);

                File.WriteAllText(Path.Combine(korDir, "k.txt"), "kor");
                File.WriteAllText(Path.Combine(chsDir, "c.txt"), "chs");

                string resolved = SaveCategoryResolver.ResolveDefaultPhysicalCategory(tempDir, SaveCategoryResolver.DefaultKoreanCategory);
                AssertEqual(SaveCategoryResolver.DefaultKoreanCategory, resolved, "Should preserve persisted Korean category when both exist");

                string resolvedDefault = SaveCategoryResolver.ResolveDefaultPhysicalCategory(tempDir, null);
                AssertEqual(SaveCategoryResolver.DefaultChineseCategory, resolvedDefault, "Should fall back to Chinese default when neither persisted");

                AssertTrue(Directory.Exists(korDir) && File.Exists(Path.Combine(korDir, "k.txt")), "Korean dir must not be merged/deleted");
                AssertTrue(Directory.Exists(chsDir) && File.Exists(Path.Combine(chsDir, "c.txt")), "Chinese dir must not be merged/deleted");
            }
            finally
            {
                SafeDeleteDir(tempDir);
            }
        }

        private static void TestOptionFormSevenTabsAndBlockCheckboxes()
        {
            string origCode = Locale.CurrentCode;
            string[] savedCode = Globals.Code;
            HotkeyList savedHotkeys = Globals.hotkeyList;
            CommandList savedCommands = Globals.commandList;
            SaveFilePath savedPaths = Globals.saveFilePath;
            string[] savedCat = Globals.Category;

            if (Globals.Code == null) Globals.Code = new string[24];
            if (Globals.hotkeyList == null) Globals.hotkeyList = new HotkeyList();
            if (Globals.commandList == null) Globals.commandList = new CommandList();
            if (Globals.saveFilePath == null) Globals.saveFilePath = new SaveFilePath();
            if (Globals.Category == null) Globals.Category = new[] { "Eden RPG", "未指定", string.Empty };

            MethodInfo ensureChat = typeof(MainWorker).GetMethod("EnsureChatHotkeyListLoaded", BindingFlags.Static | BindingFlags.NonPublic);
            AssertTrue(ensureChat != null, "MainWorker.EnsureChatHotkeyListLoaded not found");
            ensureChat.Invoke(null, null);

            Type optionType = typeof(Cirnix.Forms.Component).Assembly.GetType("Cirnix.Forms.OptionForm");
            AssertTrue(optionType != null, "OptionForm type not found");

            Form optionForm = null;
            try
            {
                optionForm = (Form)Activator.CreateInstance(optionType, nonPublic: true);
                IntPtr formHandle = optionForm.Handle;
                AssertTrue(formHandle != IntPtr.Zero, "OptionForm handle creation failed");

                FieldInfo tabField = optionType.GetField("MainTabControl", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo cmdHideTextField = optionType.GetField("CommandHideText", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo escField = optionType.GetField("CB_BlockEsc", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo spaceField = optionType.GetField("CB_BlockSpace", BindingFlags.Instance | BindingFlags.NonPublic);

                TabControl tabControl = tabField?.GetValue(optionForm) as TabControl;
                Control cmdHideText = cmdHideTextField?.GetValue(optionForm) as Control;
                CheckBox cbEsc = escField?.GetValue(optionForm) as CheckBox;
                CheckBox cbSpace = spaceField?.GetValue(optionForm) as CheckBox;

                AssertTrue(tabControl != null, "MainTabControl not found");
                AssertTrue(cmdHideText != null, "CommandHideText not found");
                AssertTrue(cbEsc != null && cbSpace != null, "CB_BlockEsc or CB_BlockSpace missing");
                AssertTrue(!ReferenceEquals(cbEsc, cbSpace), "CB_BlockEsc and CB_BlockSpace must be independent CheckBoxes");
                AssertEqual(7, tabControl.TabCount, "MainTabControl must have 7 tabs");

                IntPtr tabHandle = tabControl.Handle;
                AssertTrue(tabHandle != IntPtr.Zero, "MainTabControl handle creation failed");

                foreach (string locale in new[] { "zh-TW", "zh-CN", "ko-KR" })
                {
                    AssertTrue(Locale.SetLocale(locale, persist: false), $"SetLocale('{locale}') failed");
                    MethodInfo applyLocale = optionType.GetMethod("ApplyLocale", BindingFlags.Instance | BindingFlags.Public);
                    AssertTrue(applyLocale != null, "OptionForm.ApplyLocale not found");
                    applyLocale.Invoke(optionForm, null);
                    optionForm.PerformLayout();
                    tabControl.PerformLayout();

                    Rectangle lastTabRect = tabControl.GetTabRect(6);
                    int tabsRight = tabControl.Left + lastTabRect.Right;
                    AssertTrue(
                        tabsRight < cmdHideText.Left,
                        $"Tab 6 overlaps CommandHideText in {locale}: tabsRight={tabsRight}, CommandHideText.Left={cmdHideText.Left}");
                }
            }
            finally
            {
                if (optionForm != null && !optionForm.IsDisposed)
                {
                    optionForm.Dispose();
                }
                Locale.SetLocale(origCode, persist: false);
                Globals.Code = savedCode;
                Globals.hotkeyList = savedHotkeys;
                Globals.commandList = savedCommands;
                Globals.saveFilePath = savedPaths;
                Globals.Category = savedCat;
            }
        }
        #endregion

        #region Req 2: RoomList & MpqAccessCoordinator
        private static void TestFateAnotherParseJson()
        {
            FateAnotherRoomProvider provider = new FateAnotherRoomProvider();
            DateTimeOffset fetchedAt = new DateTimeOffset(2026, 12, 20, 6, 0, 0, TimeSpan.Zero);

            string json = @"{
                ""server_time"": 1797746400,
                ""pvpgn_error"": true,
                ""bots"": [
                    {
                        ""bot"": ""FA-Bot1"",
                        ""online"": true,
                        ""games"": [
                            {
                                ""name"": ""Fate/Another #1"",
                                ""map"": ""Maps\\Download\\bad|map?.w3x"",
                                ""phase"": ""lobby"",
                                ""created_at"": 1797746300,
                                ""started_at"": null,
                                ""open_slots"": 3,
                                ""players"": [
                                    { ""name"": ""Alice"", ""observer"": false, ""reconnecting"": false },
                                    { ""name"": ""Bob"", ""observer"": true, ""reconnecting"": true }
                                ]
                            },
                            {
                                ""name"": ""Fate/Another #1"",
                                ""map"": ""Maps\\Download\\bad|map?.w3x"",
                                ""phase"": ""lobby"",
                                ""created_at"": 1797746300,
                                ""started_at"": null,
                                ""open_slots"": 0,
                                ""players"": [
                                    { ""name"": ""Charlie"", ""observer"": false, ""reconnecting"": false }
                                ]
                            },
                            {
                                ""name"": ""LoadingRoom"",
                                ""map"": ""fate.w3x"",
                                ""phase"": ""loading"",
                                ""created_at"": 1797746200,
                                ""open_slots"": 0,
                                ""players"": []
                            },
                            {
                                ""name"": ""PlayingRoom"",
                                ""map"": ""fate.w3x"",
                                ""phase"": ""playing"",
                                ""created_at"": 1797746000,
                                ""started_at"": 1797746100,
                                ""open_slots"": 0,
                                ""players"": null
                            }
                        ]
                    }
                ],
                ""pvpgn"": [
                    { ""room_id"": 101, ""room_name"": ""PvPGN Int Room"", ""player_count"": 5 },
                    { ""room_id"": ""202"", ""room_name"": ""PvPGN Str Room"", ""player_count"": ""7"" }
                ]
            }";

            RoomListSnapshot snap = provider.ParseJson(json, fetchedAt);
            AssertTrue(snap.PvpgnError, "PvpgnError should be true");
            AssertEqual(6, snap.Rooms.Count, "Expected 6 parsed rooms");

            RoomEntry lobby = snap.Rooms[0];
            AssertEqual(RoomPhase.Lobby, lobby.Phase, "Room 0 phase");
            AssertTrue(lobby.IsJoinable, "Lobby room must be joinable");
            AssertEqual("bad|map?.w3x", lobby.MapFileName, "Invalid chars map filename mismatch");
            AssertEqual("bad|map?", lobby.MapNameWithoutExtension, "StripExtension failed on invalid path chars");
            AssertEqual("Alice", lobby.Players[0].DisplayName, "Player 0 DisplayName");
            AssertEqual("Bob (OB) [RC]", lobby.Players[1].DisplayName, "OB+RC DisplayName");

            RoomEntry fullDup = snap.Rooms[1];
            AssertEqual(RoomPhase.Full, fullDup.Phase, "open_slots==0 && nonOb>0 should be Full");
            AssertTrue(fullDup.RoomKey != lobby.RoomKey && fullDup.RoomKey.Contains("#dup2"), "Collision disambiguation failed");

            AssertEqual(RoomPhase.Loading, snap.Rooms[2].Phase, "Loading phase");
            AssertEqual(0, snap.Rooms[2].CurrentPlayers, "Empty players count");
            AssertEqual(RoomPhase.Playing, snap.Rooms[3].Phase, "Playing phase");
            AssertEqual(TimeSpan.FromSeconds(300), snap.Rooms[3].GetElapsedTime(snap.ServerTimeUtc).Value, "Playing elapsed time mismatch");

            AssertEqual(RoomSource.Pvpgn, snap.Rooms[4].Source, "PvPGN int room source");
            AssertEqual(5, snap.Rooms[4].CurrentPlayers, "PvPGN int player count");
            AssertEqual("202", snap.Rooms[5].RoomId, "PvPGN string room_id");
            AssertEqual(7, snap.Rooms[5].CurrentPlayers, "PvPGN string player_count");

            // Null arrays should parse cleanly
            RoomListSnapshot nullSnap = provider.ParseJson(@"{ ""server_time"": 1797746400, ""bots"": null, ""pvpgn"": null }", fetchedAt);
            AssertEqual(0, nullSnap.Rooms.Count, "Null arrays should yield 0 rooms");

            // Malformed JSON should throw
            bool threw = false;
            try { provider.ParseJson("{not valid json", fetchedAt); }
            catch (Exception) { threw = true; }
            AssertTrue(threw, "Malformed JSON must throw");
        }

        private sealed class ScriptedRoomProvider : IRoomListProvider
        {
            private readonly Queue<Func<RoomListSnapshot>> _responses = new Queue<Func<RoomListSnapshot>>();
            public string ProviderId => "mock";
            public string DisplayName => "Mock";
            public TimeSpan RecommendedPollInterval => TimeSpan.FromSeconds(5);

            public void Enqueue(Func<RoomListSnapshot> fn) => _responses.Enqueue(fn);

            public Task<RoomListSnapshot> FetchAsync(CancellationToken ct = default)
            {
                if (_responses.Count == 0)
                    throw new InvalidOperationException("No more scripted responses");
                return Task.FromResult(_responses.Dequeue()());
            }
        }

        private static void TestRoomListEngineDiffBackoffAndStale()
        {
            // Backoff schedule: 5 -> 10 -> 20 -> 30 -> 30
            AssertEqual(TimeSpan.FromSeconds(5), RoomListEngine.ComputeBackoffDelay(1), "Backoff 1");
            AssertEqual(TimeSpan.FromSeconds(10), RoomListEngine.ComputeBackoffDelay(2), "Backoff 2");
            AssertEqual(TimeSpan.FromSeconds(20), RoomListEngine.ComputeBackoffDelay(3), "Backoff 3");
            AssertEqual(TimeSpan.FromSeconds(30), RoomListEngine.ComputeBackoffDelay(4), "Backoff 4");
            AssertEqual(TimeSpan.FromSeconds(30), RoomListEngine.ComputeBackoffDelay(10), "Backoff cap");

            DateTimeOffset now = new DateTimeOffset(2026, 12, 20, 6, 0, 0, TimeSpan.Zero);
            var provider = new ScriptedRoomProvider();

            var botRoom1 = new RoomEntry("bot:mock:BotA:100:Game1", RoomSource.Bot, "BotA", "", "Game1", "m.w3x", RoomPhase.Lobby, 1, 8, 7, new[] { new RoomPlayer("P1") }, now, null, "P1");
            var pvRoom1 = new RoomEntry("pvpgn:mock:99", RoomSource.Pvpgn, "", "99", "PvRoom", "", RoomPhase.Lobby, 3, null, 0, Array.Empty<RoomPlayer>(), null, null, "PvPGN");

            // 1. Initial snapshot
            provider.Enqueue(() => new RoomListSnapshot(now, now, "mock", "Mock", new[] { botRoom1, pvRoom1 }, new[] { new BotStatus("BotA", true, 1) }));
            // 2. PvPGN error + BotA temporarily offline within retention window -> must retain stale rooms & produce ZERO Added/Removed!
            provider.Enqueue(() => new RoomListSnapshot(now.AddSeconds(5), now.AddSeconds(5), "mock", "Mock", Array.Empty<RoomEntry>(), new[] { new BotStatus("BotA", false, 0) }, pvpgnError: true));
            // 3. Recovery + genuine new room added
            var botRoom2 = new RoomEntry("bot:mock:BotA:200:Game2", RoomSource.Bot, "BotA", "", "Game2", "m.w3x", RoomPhase.Lobby, 1, 8, 7, new[] { new RoomPlayer("P2") }, now.AddSeconds(10), null, "P2");
            provider.Enqueue(() => new RoomListSnapshot(now.AddSeconds(10), now.AddSeconds(10), "mock", "Mock", new[] { botRoom1, botRoom2, pvRoom1 }, new[] { new BotStatus("BotA", true, 2) }));

            var diffs = new List<RoomListDiff>();
            var engine = new RoomListEngine(provider, () => now);
            engine.SnapshotUpdated += (_, diff) => diffs.Add(diff);

            engine.RefreshNowAsync().GetAwaiter().GetResult();
            AssertTrue(diffs[0].IsInitialSnapshot, "First diff must be IsInitialSnapshot");
            AssertEqual(2, diffs[0].Added.Count, "First diff added count");

            RoomListSnapshot staleSnap = engine.RefreshNowAsync().GetAwaiter().GetResult();
            AssertTrue(staleSnap.PvpgnStale && staleSnap.BotsStale, "Stale flags must be true");
            AssertEqual(2, staleSnap.Rooms.Count, "Both rooms retained as stale");
            AssertEqual(0, diffs[1].Added.Count, "No false Added during transient error");
            AssertEqual(0, diffs[1].Removed.Count, "No false Removed during transient error");

            RoomListSnapshot recovered = engine.RefreshNowAsync().GetAwaiter().GetResult();
            AssertEqual(3, recovered.Rooms.Count, "Recovered rooms count");
            AssertEqual(1, diffs[2].Added.Count, "Only genuine new Game2 added");
            AssertEqual("Game2", diffs[2].Added[0].Name, "Added room name");
            AssertEqual(0, diffs[2].Removed.Count, "Zero removed on recovery");

            // Check ComputeDiff IsReconnectRecovery flag
            RoomListDiff recDiff = RoomListEngine.ComputeDiff(staleSnap, recovered, isReconnectRecovery: true);
            AssertTrue(recDiff.IsReconnectRecovery, "IsReconnectRecovery flag failed");
        }

        private static void TestMpqAccessCoordinatorSerialization()
        {
            int active = 0;
            int maxObserved = 0;
            Task[] tasks = new Task[8];
            for (int i = 0; i < tasks.Length; i++)
            {
                tasks[i] = Task.Run(() =>
                {
                    for (int j = 0; j < 10; j++)
                    {
                        MpqAccessCoordinator.Run(() =>
                        {
                            int cur = Interlocked.Increment(ref active);
                            if (cur > maxObserved)
                                Interlocked.Exchange(ref maxObserved, cur);
                            Thread.Sleep(2);
                            Interlocked.Decrement(ref active);
                        });
                    }
                });
            }
            Task.WaitAll(tasks);
            AssertEqual(1, maxObserved, "MpqAccessCoordinator failed mutual exclusion");
        }

        private static void TestFateAnotherLiveHttpsProbe()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var provider = new FateAnotherRoomProvider())
            {
                RoomListSnapshot snap = provider.FetchAsync().GetAwaiter().GetResult();
                AssertTrue(snap != null, "Live snapshot was null");
                AssertEqual(FateAnotherRoomProvider.DefaultProviderId, snap.ProviderId, "ProviderId mismatch");
                AssertTrue(snap.ServerTimeUtc.Year >= 2025, "Unexpected live server_time");
                AssertTrue(snap.Bots != null, "Live bots array null");
            }
        }
        #endregion

        #region Req 4: Independent ESC/Space & Conflict Protection
        private static void TestIndependentBlockEscSpaceMatrix()
        {
            HotkeyList saved = Globals.hotkeyList;
            try
            {
                HotkeyList list = new HotkeyList();
                Globals.hotkeyList = list;
                int esc = (int)Keys.Escape;
                int spc = (int)Keys.Space;

                // 1. Off / Off
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(esc, true, true, true, false), "Off: ESC should pass");
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(spc, true, true, true, false), "Off: Space should pass");

                // 2. ESC only
                AssertTrue(list.SetBlockedKey(Keys.Escape, true, out _), "Enable ESC failed");
                AssertEqual(1, KeyboardHooker.SimulateDispatchForTest(esc, true, true, true, false), "ESC-only: ESC should block");
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(spc, true, true, true, false), "ESC-only: Space should pass");

                // 3. Both
                AssertTrue(list.SetBlockedKey(Keys.Space, true, out _), "Enable Space failed");
                AssertEqual(1, KeyboardHooker.SimulateDispatchForTest(esc, true, true, true, false), "Both: ESC should block");
                AssertEqual(1, KeyboardHooker.SimulateDispatchForTest(spc, true, true, true, false), "Both: Space should block");

                // Chat open -> fail-open pass both
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(esc, true, true, true, true), "ChatOpen: ESC must pass");
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(spc, true, true, true, true), "ChatOpen: Space must pass");

                // Not in game -> fail-open pass both
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(esc, true, true, false, false), "NotInGame: ESC must pass");
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(spc, true, true, false, false), "NotInGame: Space must pass");

                // Not War3 foreground -> pass both
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(esc, true, false, true, false), "NotFG: ESC must pass");
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(spc, true, false, true, false), "NotFG: Space must pass");

                // 4. Space only (disable ESC)
                AssertTrue(list.SetBlockedKey(Keys.Escape, false, out _), "Disable ESC failed");
                AssertEqual(0, KeyboardHooker.SimulateDispatchForTest(esc, true, true, true, false), "Space-only: ESC should pass");
                AssertEqual(1, KeyboardHooker.SimulateDispatchForTest(spc, true, true, true, false), "Space-only: Space should block");
            }
            finally
            {
                Globals.hotkeyList = saved;
            }
        }

        private static void TestBlockKeyConflictProtection()
        {
            HotkeyOwner[] owners =
            {
                HotkeyOwner.SmartKey,
                HotkeyOwner.KeyRemap,
                HotkeyOwner.ChatHotkey,
                HotkeyOwner.AutoMouse
            };

            foreach (HotkeyOwner expectedOwner in owners)
            {
                HotkeyList list = new HotkeyList();
                Action<Keys> userAction = _ => { };
                list.Register(Keys.Escape, userAction, Keys.F1, recall: false, onlyInGame: true, owner: expectedOwner);
                list.Register(Keys.Space, userAction, Keys.F2, recall: false, onlyInGame: true, owner: expectedOwner);

                AssertTrue(!list.SetBlockedKey(Keys.Escape, true, out HotkeyOwner escConflict), $"Expected ESC conflict for {expectedOwner}");
                AssertEqual(expectedOwner, escConflict, "ESC conflict owner mismatch");
                AssertTrue(!list.SetBlockedKey(Keys.Space, true, out HotkeyOwner spcConflict), $"Expected Space conflict for {expectedOwner}");
                AssertEqual(expectedOwner, spcConflict, "Space conflict owner mismatch");

                HotkeyEntry escEntry = list.GetEntry((int)Keys.Escape);
                AssertTrue(escEntry != null && escEntry.Owner == expectedOwner && escEntry.TargetKey == Keys.F1, "User ESC binding was overwritten");
                HotkeyEntry spcEntry = list.GetEntry((int)Keys.Space);
                AssertTrue(spcEntry != null && spcEntry.Owner == expectedOwner && spcEntry.TargetKey == Keys.F2, "User Space binding was overwritten");
            }
        }
        #endregion

        #region Req 3: Bugfixes B1-B30 & P1-P12
        private static void TestSaveLoadBoundaryAndCorrupt()
        {
            string tempDir = CreateTempDir("cirnix_saveload");
            try
            {
                int[] sizes = { 0, 199, 200, 201, 50000 };
                foreach (int size in sizes)
                {
                    string filePath = Path.Combine(tempDir, $"payload_{size}.gz");
                    string expected = size == 0 ? string.Empty : new string('한', size / 3) + new string('A', size % 3);
                    SaveLoad.Save(filePath, expected);

                    AssertTrue(SaveLoad.TryLoad(filePath, out string actual, out bool missing), $"TryLoad failed for size {size}");
                    AssertTrue(!missing, $"fileMissing should be false for size {size}");
                    AssertEqual(expected, actual, $"RoundTrip mismatch for size {size}");
                }

                string missingPath = Path.Combine(tempDir, "does_not_exist.gz");
                AssertTrue(!SaveLoad.TryLoad(missingPath, out string _, out bool isMissing), "Missing file should return false");
                AssertTrue(isMissing, "Missing file must set fileMissing=true");

                string corruptPath = Path.Combine(tempDir, "corrupt.gz");
                byte[] garbage = { 0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02 };
                File.WriteAllBytes(corruptPath, garbage);
                AssertTrue(!SaveLoad.TryLoad(corruptPath, out string _, out bool corruptMissing), "Corrupt file should return false");
                AssertTrue(!corruptMissing, "Corrupt file must set fileMissing=false");
                AssertTrue(File.Exists(corruptPath), "Corrupt file must NOT be deleted on failed load");
            }
            finally
            {
                SafeDeleteDir(tempDir);
            }
        }

        private static void TestClipboardConverterEncodeAndSetter()
        {
            // Verify UTF-8 char-boundary truncation with CJK (3B) + Emoji (4B) + NUL
            string text = "A가나다\U0001F600XYZ"; // 1 + 3 + 3 + 3 + 4 + 3 = 17 UTF-8 bytes
            byte[] buf12 = ClipboardConverter.EncodeUtf8WithNull(text, 12); // max 11 payload bytes -> "A가나다" (10B) + NUL (skipping 4B emoji)
            AssertTrue(buf12.Length <= 12 && buf12[buf12.Length - 1] == 0, "Buffer exceeds limit or lacks NUL");
            AssertEqual("A가나다", Encoding.UTF8.GetString(buf12, 0, buf12.Length - 1), "Char boundary truncation failed before 4-byte emoji");

            byte[] buf6 = ClipboardConverter.EncodeUtf8WithNull("가나다", 6); // max 5 payload bytes -> "가" (3B) + NUL
            AssertEqual("가", Encoding.UTF8.GetString(buf6, 0, buf6.Length - 1), "Char boundary truncation failed on CJK");

            ClipboardConverter.IsUTF8 = false;
            AssertEqual(false, ClipboardConverter.IsUTF8, "IsUTF8 = false setter must be respected");
        }

        private static void TestMemoryLifecycleTryReadSearchLoadedMap()
        {
            AssertTrue(Cirnix.Memory.Component.Warcraft3Info != null, "Warcraft3Info must not be null");
            long genBefore = Cirnix.Memory.Component.Warcraft3Info.Generation;
            Cirnix.Memory.Component.Warcraft3Info.Reset();
            AssertTrue(Cirnix.Memory.Component.Warcraft3Info.Generation > genBefore, "Generation must increment on Reset");

            uint pid = (uint)Process.GetCurrentProcess().Id;
            IntPtr hProc = OpenProcess(PROCESS_ACCESS_PRIMARY, false, pid);
            AssertTrue(hProc != IntPtr.Zero, "OpenProcess failed");
            IntPtr page = VirtualAlloc(IntPtr.Zero, (UIntPtr)4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
            AssertTrue(page != IntPtr.Zero, "VirtualAlloc failed");

            FieldInfo handleField = typeof(Cirnix.Memory.Component.WarcraftInfo).GetField("_handle", BindingFlags.Instance | BindingFlags.NonPublic);
            AssertTrue(handleField != null, "WarcraftInfo._handle not found");
            IntPtr savedHandle = (IntPtr)handleField.GetValue(Cirnix.Memory.Component.Warcraft3Info);

            try
            {
                byte[] sig = Guid.NewGuid().ToByteArray(); // unique 16-byte signature
                byte[] data = new byte[256];
                Buffer.BlockCopy(sig, 0, data, 0, sig.Length);
                BitConverter.GetBytes(0x12345678).CopyTo(data, 64);
                BitConverter.GetBytes(0x0102030405060708L).CopyTo(data, 72);
                Marshal.Copy(data, 0, page, data.Length);

                handleField.SetValue(Cirnix.Memory.Component.Warcraft3Info, hProc);

                AssertTrue(Cirnix.Memory.Component.TryReadInt32(IntPtr.Add(page, 64), out int i32) && i32 == 0x12345678, "TryReadInt32 failed");
                AssertTrue(Cirnix.Memory.Component.TryReadInt64(IntPtr.Add(page, 72), out long i64) && i64 == 0x0102030405060708L, "TryReadInt64 failed");

                byte[] readBuf = new byte[256];
                AssertTrue(Cirnix.Memory.Component.TryReadBytes(page, readBuf, 256) && readBuf.SequenceEqual(data), "TryReadBytes failed");

                // SearchMemoryRegion: present signature (page + 0) vs absent signature must terminate immediately
                IntPtr found = Cirnix.Memory.Component.SearchMemoryRegion(hProc, sig, offset: 0, maxAdd: 0x7FFF0000UL);
                AssertEqual(page, found, "SearchMemoryRegion failed to locate allocated signature");

                byte[] absentSig = { 0xFE, 0xCA, 0xFE, 0xBA, 0xBE, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB };
                // Ensure absentSig doesn't match its own array literal by mutating first byte
                absentSig[0] ^= 0xFF;
                IntPtr notFound = Cirnix.Memory.Component.SearchMemoryRegion(hProc, absentSig, offset: 4, maxAdd: 0x20000000UL);
                AssertEqual(IntPtr.Zero, notFound, "Absent pattern should return IntPtr.Zero");

                // LoadedFiles.ParseLoadedMapBatch across 14 slots
                byte[] batch = new byte[0x2058];
                // Slot 0 invalid pattern
                batch[0] = 0x00;
                // Slot 13 valid pattern {0x68, 2, 4} + map path at +0x10
                int slot13 = 13 * 0x268;
                batch[slot13] = 0x68;
                batch[slot13 + 1] = 2;
                batch[slot13 + 2] = 4;
                byte[] mapUtf8 = Encoding.UTF8.GetBytes(@"Maps\Download\FateAnother.w3x");
                Buffer.BlockCopy(mapUtf8, 0, batch, slot13 + 0x10, mapUtf8.Length);
                AssertEqual(@"Maps\Download\FateAnother.w3x", LoadedFiles.ParseLoadedMapBatch(batch, batch.Length), "LoadedFiles slot 13 parse failed");
            }
            finally
            {
                handleField.SetValue(Cirnix.Memory.Component.Warcraft3Info, savedHandle);
                VirtualFree(page, UIntPtr.Zero, MEM_RELEASE);
                CloseHandle(hProc);
            }
        }

        private static void TestMessageUtf8NullAndReceiverState()
        {
            Type msgType = typeof(Cirnix.Memory.Message);
            MethodInfo encodeMethod = msgType.GetMethod("EncodeNullTerminatedUtf8", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo convertMethod = msgType.GetMethod("ConvertToString", BindingFlags.Static | BindingFlags.NonPublic);
            AssertTrue(encodeMethod != null && convertMethod != null, "Message internal methods not found");

            byte[] encoded = (byte[])encodeMethod.Invoke(null, new object[] { "測試Test\U0001F600", 11 }); // 6+4+4 -> fits "測試Test" (10B) + NUL
            AssertTrue(encoded.Length <= 11 && encoded[encoded.Length - 1] == 0, "EncodeNullTerminatedUtf8 boundary failed");
            AssertEqual("測試Test", Encoding.UTF8.GetString(encoded, 0, encoded.Length - 1), "EncodeNullTerminatedUtf8 text mismatch");

            byte[] leadingNullCmd = Encoding.UTF8.GetBytes("\0!dr\0extra");
            string decoded = (string)convertMethod.Invoke(null, new object[] { leadingNullCmd });
            AssertEqual("\0!dr", decoded, "ConvertToString must preserve leading NUL command");

            string emptyMsg = (string)convertMethod.Invoke(null, new object[] { new byte[] { 0, 0, 65 } });
            AssertEqual(null, emptyMsg, "ConvertToString must return null on double NUL");

            byte[] recvBuf = new byte[8];
            BitConverter.GetBytes(2).CopyTo(recvBuf, 0);
            BitConverter.GetBytes(7).CopyTo(recvBuf, 4);
            AssertTrue(Cirnix.Memory.Message.TryParseReceiverState(recvBuf, 8, out int type, out int target), "TryParseReceiverState failed");
            AssertEqual(2, type, "Receiver type mismatch");
            AssertEqual(7, target, "Receiver target mismatch");
            AssertTrue(!Cirnix.Memory.Message.TryParseReceiverState(recvBuf, 4, out _, out _), "Short buffer must return false");
        }

        private static void TestHotKeySmartKeyState()
        {
            AssertEqual(Hotkey.SmartKey.None, Hotkey.ConvertToSmartKey(Keys.F12), "Unmapped key must convert to SmartKey.None");
            AssertEqual(Hotkey.SmartKey.Q, Hotkey.ConvertToSmartKey(Keys.Q), "Q smartkey enum mismatch");

            HotkeyList savedList = Globals.hotkeyList;
            int origFlag = Settings.SmartKeyFlag;
            try
            {
                Globals.hotkeyList = new HotkeyList();
                // Ensure starting clean in memory/registry, then restore in finally
                Settings.SmartKeyFlag = 0;

                Hotkey.SetSmartKey(Keys.Q, true);
                AssertTrue(Hotkey.isSmartKey(Keys.Q), "Q smartkey should be enabled");
                AssertTrue(Globals.hotkeyList.IsRegistered(Keys.Q), "Q should be registered in hotkeyList");

                // Unregister-before-replace & bitwise clear
                Hotkey.SetSmartKey(Keys.W, true);
                AssertTrue((Settings.SmartKeyFlag & (int)Hotkey.SmartKey.Q) != 0, "Q bit lost when setting W");
                AssertTrue((Settings.SmartKeyFlag & (int)Hotkey.SmartKey.W) != 0, "W bit not set");

                Hotkey.SetSmartKey(Keys.Q, false);
                AssertTrue(!Hotkey.isSmartKey(Keys.Q), "Q smartkey should be disabled");
                AssertTrue(Hotkey.isSmartKey(Keys.W), "W smartkey should remain enabled");
                AssertTrue(!Globals.hotkeyList.IsRegistered(Keys.Q), "Q should be unregistered");
            }
            finally
            {
                Settings.SmartKeyFlag = origFlag;
                Globals.hotkeyList = savedList;
            }
        }

        private static void TestGlobalsSaveCodesAndCheatParity()
        {
            // Malformed / short save-code lines must never throw
            AssertTrue(!Globals.IsGrabitiSaveText(null), "Null lines");
            AssertTrue(!Globals.IsGrabitiSaveText(new[] { "\"Code1", "\"저장코드1" }), "Short Grabiti lines must return false");
            AssertTrue(!Globals.IsTwrSaveText(new[] { "\"로드 코드1" }), "Short TWR lines must return false");
            AssertTrue(Globals.IsGrabitiSaveText(new[] { "\tcall Preload( \"Code1: abc \" )" }), "Valid Grabiti line");
            AssertTrue(Globals.IsTwrSaveText(new[] { "\tcall Preload( \"로드 코드1: xyz\" )" }), "Valid TWR line");

            // Differential parity test: ByteAhoCorasick vs legacy UTF8.GetString + IndexOf
            FieldInfo phasesField = typeof(Globals).GetField("CheatSetPhases", BindingFlags.Static | BindingFlags.NonPublic);
            string[] phrases = (string[])phasesField.GetValue(null);
            AssertEqual(25, phrases.Length, "Expected 25 cheat phrases");

            Func<byte[], bool> legacyScan = bytes =>
            {
                string s = Encoding.UTF8.GetString(bytes);
                foreach (string p in phrases)
                {
                    if (s.IndexOf(p, StringComparison.Ordinal) != -1) return true;
                }
                return false;
            };

            foreach (string phrase in phrases)
            {
                byte[] payload = Encoding.UTF8.GetBytes("header\0\r\n" + phrase + "\ntail");
                AssertEqual(legacyScan(payload), Globals.ScanCheatScriptBytes(payload), $"Parity mismatch on phrase '{phrase}'");
                AssertTrue(Globals.ScanCheatScriptBytes(payload), $"Failed to detect phrase '{phrase}'");
            }

            byte[] clean = Encoding.UTF8.GetBytes("function main takes nothing returns nothing\0\nendfunction\n");
            AssertEqual(legacyScan(clean), Globals.ScanCheatScriptBytes(clean), "Clean script parity mismatch");
            AssertTrue(!Globals.ScanCheatScriptBytes(clean), "Clean script false positive");

            byte[] invalidUtf8 = { 0xFF, 0xFE, 0x80, 0x00, (byte)'a', (byte)'b', 0xC3, 0x28 };
            AssertEqual(legacyScan(invalidUtf8), Globals.ScanCheatScriptBytes(invalidUtf8), "Invalid UTF-8 parity mismatch");
        }

        private static void TestTgaReaderComprehensiveAndGdiLeak()
        {
            byte[] tga1080 = BaselineBenchmarks.CreateSynthetic24BitUncompressedTga(1920, 1080);
            using (Bitmap bmp = TgaReader.Load(tga1080))
            {
                AssertEqual("5a9e76b7f8ff7b0394ee46363c13b446ae5cf6a018ea6ff6a12711dd32e4f252",
                    BaselineBenchmarks.ComputeBitmapPixelSha256(bmp), "1080p 24-bit SHA-256 mismatch");
            }

            byte[] tga512 = BaselineBenchmarks.CreateSynthetic32BitRleTga(512, 512);
            using (Bitmap bmp = TgaReader.Load(tga512))
            {
                AssertEqual("5127e75e8137fa521e7777de31c158af6c95b9ccf87000d440cac48bd4cd258c",
                    BaselineBenchmarks.ComputeBitmapPixelSha256(bmp), "512 RLE SHA-256 mismatch");
            }

            // All 4 imgOrientation flags (bit4: H-flip, bit5: top-left origin)
            foreach (byte flag in new byte[] { 0x00, 0x10, 0x20, 0x30 })
            {
                byte[] orientTga = BaselineBenchmarks.CreateSynthetic24BitUncompressedTga(4, 4);
                orientTga[17] = flag;
                using (Bitmap bmp = TgaReader.Load(orientTga))
                {
                    AssertEqual(4, bmp.Width, $"Width mismatch for flag 0x{flag:X2}");
                    AssertEqual(4, bmp.Height, $"Height mismatch for flag 0x{flag:X2}");
                }
            }

            // Narrow 16x16 RLE must not overflow buffer
            byte[] narrowRle = BaselineBenchmarks.CreateSynthetic32BitRleTga(16, 16);
            using (Bitmap bmp = TgaReader.Load(narrowRle))
            {
                AssertEqual(16, bmp.Width, "Narrow RLE width");
            }

            // Dimension overflow rejection (65535 x 65535 x 4 > int.MaxValue)
            byte[] overflowTga = new byte[18];
            overflowTga[2] = 2;
            overflowTga[12] = 0xFF; overflowTga[13] = 0xFF;
            overflowTga[14] = 0xFF; overflowTga[15] = 0xFF;
            overflowTga[16] = 24;
            bool overflowRejected = false;
            try { using (TgaReader.Load(overflowTga)) { } }
            catch (InvalidDataException) { overflowRejected = true; }
            AssertTrue(overflowRejected, "Dimension overflow must throw InvalidDataException");

            // GDI handle delta == 0 over 50 SaveTo calls
            string tempDir = CreateTempDir("cirnix_tga");
            try
            {
                byte[] smallTga = BaselineBenchmarks.CreateSynthetic32BitRleTga(64, 64);
                string basePath = Path.Combine(tempDir, "shot");
                // Warmup once
                AssertTrue(TgaReader.SaveTo(smallTga, basePath, "png"), "Warmup SaveTo failed");

                IntPtr hSelf = Process.GetCurrentProcess().Handle;
                uint gdiBefore = GetGuiResources(hSelf, GR_GDIOBJECTS);
                for (int i = 0; i < 50; i++)
                {
                    AssertTrue(TgaReader.SaveTo(smallTga, basePath, "png"), $"SaveTo failed on iter {i}");
                }
                uint gdiAfter = GetGuiResources(hSelf, GR_GDIOBJECTS);
                AssertEqual(gdiBefore, gdiAfter, "GDI object handle leak detected in TgaReader.SaveTo");
            }
            finally
            {
                SafeDeleteDir(tempDir);
            }
        }

        private static void TestBanListUtf8BoundsAndMatching()
        {
            Type banType = typeof(Cirnix.Memory.BanList);
            MethodInfo strMethod = banType.GetMethod("StringFromArray", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo areaMethod = banType.GetMethod("CheckArea", BindingFlags.Static | BindingFlags.NonPublic);
            AssertTrue(strMethod != null && areaMethod != null, "BanList internal methods not found");

            try
            {
                byte[] buf = new byte[300];
                // Valid entry at offset 0 (4x 0xFF header, IP at +92, UTF-8 CJK name at +125)
                buf[0] = buf[1] = buf[2] = buf[3] = 0xFF;
                byte[] cjk = Encoding.UTF8.GetBytes("測試유저");
                Buffer.BlockCopy(cjk, 0, buf, 125, cjk.Length);

                // Boundary marker at len - 141 (must NOT overrun/be included)
                int badOffset = buf.Length - 141;
                buf[badOffset] = buf[badOffset + 1] = buf[badOffset + 2] = buf[badOffset + 3] = 0xFF;

                var entries = (List<byte[]>)areaMethod.Invoke(null, new object[] { buf, buf.Length });
                AssertEqual(1, entries.Count, "CheckArea should find exactly 1 valid entry and skip trailing boundary");

                string decoded = (string)strMethod.Invoke(null, new object[] { entries[0], 125 });
                AssertEqual("測試유저", decoded, "BanList UTF-8 CJK name decoding failed");

                Cirnix.Memory.BanList.ReplaceAll(new[]
                {
                    new BanlistModel { ID = "TestPlayer", IP = "192.168.1.", Reason = "Troll" }
                });
                AssertTrue(Cirnix.Memory.BanList.Matching("10.0.0.1", "testplayer") != null, "O(1) case-insensitive ID match failed");
                AssertTrue(Cirnix.Memory.BanList.Matching("192.168.1.55", "Other") != null, "Partial IP prefix match failed");
                AssertTrue(Cirnix.Memory.BanList.Matching("10.0.0.1", "Clean") == null, "False positive match");
            }
            finally
            {
                Cirnix.Memory.BanList.Clear();
            }
        }

        private static void TestSetRTBTextComprehensive()
        {
            using (RichTextBox rtb = new RichTextBox())
            {
                IntPtr h = rtb.Handle;
                AssertTrue(h != IntPtr.Zero, "RichTextBox handle failed");

                RichTextBox local = rtb;
                Cirnix.Forms.Component.SetRTBText(ref local, "|Cffff0000Red|R |Cff00ff00Green|R|nLine2|n", IsNew: true, IsNegative: false, IsMiddleSort: true);
                AssertTrue(local.Text.Contains("Red Green\nLine2"), $"Unexpected RTB text: '{local.Text}'");
                AssertTrue(local.Text.EndsWith("\n"), "Trailing |n newline parity failed");

                local.Select(0, 1);
                AssertEqual(Color.FromArgb(255, 0, 0).ToArgb(), local.SelectionColor.ToArgb(), "First span color must be Red");
                local.Select(4, 1);
                AssertEqual(Color.FromArgb(0, 255, 0).ToArgb(), local.SelectionColor.ToArgb(), "Second span color must be Green");

                Cirnix.Forms.Component.SetRTBText(ref local, "|Cff0000ffBlue|R", IsNew: false, IsNegative: false, IsMiddleSort: false);
                AssertTrue(local.Text.Contains("Blue"), "Append mode failed");
            }
        }

        private static void TestReadFileAndCryptographyVectors()
        {
            string tempDir = CreateTempDir("cirnix_p1");
            try
            {
                foreach (int size in new[] { 0, 10 * 1024, 2 * 1024 * 1024 })
                {
                    string path = Path.Combine(tempDir, $"f_{size}.bin");
                    byte[] expected = new byte[size];
                    new Random(size + 7).NextBytes(expected);
                    File.WriteAllBytes(path, expected);

                    byte[] actual = Globals.ReadFile(path).GetAwaiter().GetResult();
                    AssertEqual(expected.Length, actual.Length, $"ReadFile length mismatch for {size}");
                    AssertTrue(expected.SequenceEqual(actual), $"ReadFile content mismatch for {size}");
                }
            }
            finally
            {
                SafeDeleteDir(tempDir);
            }

            AssertEqual("d41d8cd98f00b204e9800998ecf8427e", Cryptography.HashToMD5(string.Empty), "MD5 empty");
            AssertEqual("5d41402abc4b2a76b9719d911017c592", Cryptography.HashToMD5("hello"), "MD5 hello");
            AssertEqual("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", Cryptography.HashToSHA256(string.Empty), "SHA256 empty");
            AssertEqual("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", Cryptography.HashToSHA256("hello"), "SHA256 hello");
            AssertEqual("59e1748777448c69de6b800d7a33bbfb9ff1b463e44354c3553bcdb9c666fa90125a3c79f90397bdf5f6a13de828684f", Cryptography.HashToSHA384("hello"), "SHA384 hello");
            AssertEqual("9b71d224bd62f3785d96d46ad3ea3d73319bfbc2890caadae2dff72519673ca72323c3d99ba5c11d7c7acc6e14b8c5da0c4663475c2e5c3adef46f73bcdec043", Cryptography.HashToSHA512("hello"), "SHA512 hello");
        }
        #endregion

        #region Req 5: Updater & AppVersion
        private static void TestAppVersionParseAndOrdering()
        {
            AssertTrue(AppVersion.TryParse("v0.44", out AppVersion v044), "v0.44");
            AssertTrue(AppVersion.TryParse("0.44", out AppVersion v044Legacy), "0.44");
            AssertTrue(AppVersion.TryParse("v0.45-alpha1", out AppVersion a1), "alpha1");
            AssertTrue(AppVersion.TryParse("v0.45-beta2", out AppVersion b2), "beta2");
            AssertTrue(AppVersion.TryParse("v0.45-beta10", out AppVersion b10), "beta10");
            AssertTrue(AppVersion.TryParse("v0.45-rc1", out AppVersion rc1), "rc1");
            AssertTrue(AppVersion.TryParse("v0.45", out AppVersion v045), "v0.45");
            AssertTrue(AppVersion.TryParse("v0.45+abc123", out AppVersion v045Sha), "v0.45+sha");
            AssertTrue(AppVersion.TryParse("v0.99", out AppVersion v099), "v0.99");
            AssertTrue(AppVersion.TryParse("v1.00", out AppVersion v100), "v1.00");

            AssertEqual(0, v044.CompareTo(v044Legacy), "0.44 == v0.44");
            AssertEqual(0, v045.CompareTo(v045Sha), "+sha ignored");
            AssertTrue(v044 < a1 && a1 < b2 && b2 < b10 && b10 < rc1 && rc1 < v045 && v045 < v099 && v099 < v100, "Ordering chain failed");

            foreach (string bad in new[] { "v0.45-beta0", "v0.45-beta.", "invalid", "", null })
            {
                AssertTrue(!AppVersion.TryParse(bad, out _), $"Should reject invalid tag '{bad}'");
            }
        }

        private static void TestReleaseExactAssetSelection()
        {
            var rel = new Release
            {
                tag_name = "v0.45",
                assets = new List<Release.Asset>
                {
                    new Release.Asset { name = "Other.exe", browser_download_url = "https://example.com/Other.exe" },
                    new Release.Asset { name = "OpenCirnix-v0.45.zip", browser_download_url = "https://example.com/OpenCirnix.zip" },
                    new Release.Asset { name = "cirnix.exe", browser_download_url = "https://example.com/Cirnix.exe" },
                    new Release.Asset { name = "SHA256SUMS.txt", browser_download_url = "https://example.com/SHA256SUMS.txt" }
                }
            };
            AssertEqual("cirnix.exe", rel.FindExecutableAsset()?.name, "Exact Cirnix.exe match failed");
            AssertEqual("SHA256SUMS.txt", rel.FindChecksumAsset()?.name, "Exact SHA256SUMS.txt match failed");

            var onlyOther = new Release
            {
                tag_name = "v0.45",
                assets = new List<Release.Asset> { new Release.Asset { name = "Other.exe" } }
            };
            AssertEqual(null, onlyOther.FindExecutableAsset(), "Must reject Other.exe");
            AssertEqual(null, onlyOther.FindChecksumAsset(), "Must return null when SHA256SUMS.txt missing");
        }

        private static void TestReleaseCheckerParseReleasesJson()
        {
            // Drafts excluded, out-of-order timestamps, prerelease higher than stable
            string json = @"[
                { ""tag_name"": ""v0.46"", ""draft"": true, ""prerelease"": false },
                { ""tag_name"": ""v0.44"", ""draft"": false, ""prerelease"": false },
                { ""tag_name"": ""v0.46-beta2"", ""draft"": false, ""prerelease"": true },
                { ""tag_name"": ""v0.45"", ""draft"": false, ""prerelease"": false }
            ]";
            ReleaseCheckResult res = ReleaseChecker.ParseReleasesJson(json);
            AssertEqual(ReleaseCheckStatus.Success, res.Status, "ParseReleasesJson status");
            AssertEqual("v0.45", res.Recommended?.tag_name, "Recommended must be highest non-draft stable");
            AssertEqual("v0.46-beta2", res.Latest?.tag_name, "Latest must be highest non-draft overall");

            // Prerelease-only
            ReleaseCheckResult preOnly = ReleaseChecker.ParseReleasesJson(@"[{ ""tag_name"": ""v0.45-rc1"", ""draft"": false, ""prerelease"": true }]");
            AssertEqual(ReleaseCheckStatus.Success, preOnly.Status, "Prerelease-only status");
            AssertEqual(null, preOnly.Recommended, "Prerelease-only Recommended must be null");
            AssertEqual("v0.45-rc1", preOnly.Latest?.tag_name, "Prerelease-only Latest");

            // 0 releases
            ReleaseCheckResult empty = ReleaseChecker.ParseReleasesJson("[]");
            AssertEqual(ReleaseCheckStatus.NoReleases, empty.Status, "Empty array status");

            // Malformed JSON
            ReleaseCheckResult malformed = ReleaseChecker.ParseReleasesJson("{bad");
            AssertEqual(ReleaseCheckStatus.ParseError, malformed.Status, "Malformed JSON status");
        }

        private static void TestUpdateFormSha256AndApplyUpdateCore()
        {
            string shaSample = "\uFEFF# comment\n" +
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  ./Cirnix.exe\r\n" +
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb *OpenCirnix-v0.45.zip\n";
            AssertTrue(UpdateForm.TryParseSha256Sums(shaSample, "Cirnix.exe", out string hex), "TryParseSha256Sums failed");
            AssertEqual("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", hex, "SHA256 mismatch");
            AssertTrue(!UpdateForm.TryParseSha256Sums(shaSample, "Missing.exe", out _), "Missing file should return false");

            string cjkDir = CreateTempDir("cirnix_Test 更新 目錄");
            try
            {
                string targetPath = Path.Combine(cjkDir, "Cirnix.exe");
                string sourcePath = Path.Combine(cjkDir, "Cirnix.exe.download");
                string backupPath = Path.Combine(cjkDir, "Cirnix.exe.bak");

                File.WriteAllText(targetPath, "OLD_BINARY_V044");
                File.WriteAllText(sourcePath, "NEW_BINARY_V045");

                // 1. Valid swap in CJK + spaces directory
                int swapCode = UpdateForm.ApplyUpdateCore(0, targetPath, sourcePath, backupPath, null, launchUpdated: false, out string err1);
                AssertEqual(0, swapCode, $"ApplyUpdateCore valid swap failed: {err1}");
                AssertEqual("NEW_BINARY_V045", File.ReadAllText(targetPath), "Target not updated to new content");
                AssertEqual("OLD_BINARY_V044", File.ReadAllText(backupPath), "Backup missing old content");
                AssertTrue(!File.Exists(sourcePath), "Source temp file should be moved");

                // 2. Missing source fails safely leaving target untouched
                int missingCode = UpdateForm.ApplyUpdateCore(0, targetPath, sourcePath, backupPath, null, launchUpdated: false, out _);
                AssertTrue(missingCode != 0, "Missing source must fail");
                AssertEqual("NEW_BINARY_V045", File.ReadAllText(targetPath), "Target modified despite missing source");

                // 3. Locked source fails & rolls back target from backup
                string lockedSource = Path.Combine(cjkDir, "locked.download");
                File.WriteAllText(lockedSource, "LOCKED_NEW");
                using (FileStream fs = new FileStream(lockedSource, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    // Shorten retries by testing directory-as-source failure? No, Move on locked file throws IOException after 10*200ms (~2s) -> restores backup!
                    int rollbackCode = UpdateForm.ApplyUpdateCore(0, targetPath, lockedSource, backupPath, null, launchUpdated: false, out string err3);
                    AssertEqual(5, rollbackCode, $"Expected rollback code 5, got {rollbackCode}: {err3}");
                    AssertEqual("NEW_BINARY_V045", File.ReadAllText(targetPath), "Rollback did not restore target");
                }
            }
            finally
            {
                SafeDeleteDir(cjkDir);
            }
        }
        #endregion
    }
}
