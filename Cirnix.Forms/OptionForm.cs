using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

using Cirnix.Global;
using Cirnix.Global.Localization;
using Cirnix.KeyHook;
using Cirnix.Memory;
using Cirnix.Worker;

using ModernFolderBrowserDialog;

using static Cirnix.Global.Globals;
using static Cirnix.Global.Hotkey;
using static Cirnix.Global.Locale;
using static Cirnix.Worker.MainWorker;

namespace Cirnix.Forms
{
    internal partial class OptionForm : DraggableLabelForm, ILocalizable
    {
        private const int RemapSlotCount = 6;
        private const string EndonymZhTW = "繁體中文";
        private const string EndonymZhCN = "简体中文";
        private const string EndonymKoKR = "한국어";

        private static readonly Font ChatSlotRegularFont = new Font("Malgun Gothic", 9F, FontStyle.Regular);
        private static readonly Font ChatSlotBoldFont = new Font("Malgun Gothic", 9F, FontStyle.Bold);

        private static readonly Keys[] RemapTargetNumPads =
        {
            Keys.NumPad7,
            Keys.NumPad8,
            Keys.NumPad4,
            Keys.NumPad5,
            Keys.NumPad1,
            Keys.NumPad2
        };

        private static readonly int[] RemapDigits = { 7, 8, 4, 5, 1, 2 };

        private static readonly CommandDocItem[] CommandDocs =
        {
            new CommandDocItem("dr", 0, "ㅇㄱ", null, "0 ~ 550"),
            new CommandDocItem("ss", 1, "ㄴㄴ", null, "0 ~ 6"),
            new CommandDocItem("rg", 2, "ㄱㅎ", "Option.Cmd.ParamOptionalRange", "1 ~ 2147483647"),
            new CommandDocItem("set", 3, "ㄴㄷㅅ", "Option.Cmd.ParamCategoryName", null),
            new CommandDocItem("lc", 4, "ㅣㅊ", "Option.Cmd.ParamOptCategoryName", null),
            new CommandDocItem("tlc", 5, "싳", "Option.Cmd.ParamOptCategoryName", null),
            new CommandDocItem("olc", 6, "ㅐㅣㅊ", "Option.Cmd.ParamOptCategoryName", null),
            new CommandDocItem("cmd", 7, "층", null, "1 ~ 3"),
            new CommandDocItem("cam", 8, "시야", null, "0 ~ 6000"),
            new CommandDocItem("camx", 10, "ㅊ믙", null, "0 ~ 360"),
            new CommandDocItem("camy", 9, "ㅊ므ㅛ", null, "0 ~ 360"),
            new CommandDocItem("hp", 11, "ㅗㅔ", "Common.None", null),
            new CommandDocItem("dice", 12, "주사위", "Option.Cmd.ParamOptionalRange", "0 ~ 2147483646"),
            new CommandDocItem("mo", 13, "ㅡㅐ", "Common.None", null),
            new CommandDocItem("chk", 14, "체크", "Common.None", null),
            new CommandDocItem("rework", 15, "ㄱㄷ재가", "Common.None", null),
            new CommandDocItem("j", 16, "ㅓ", "Common.None", null),
            new CommandDocItem("c", 17, "ㅊ", "Common.None", null),
            new CommandDocItem("wa", 18, "ㅈㅁ", "Common.None", null),
            new CommandDocItem("va", 19, "ㅍㅁ", "Common.None", null),
            new CommandDocItem("max", 20, "ㅡㅁㅌ", "Common.None", null),
            new CommandDocItem("min", 21, "ㅡㅑㅜ", "Common.None", null),
            new CommandDocItem("as", 22, "ㅁㄴ", "Common.None", null),
            new CommandDocItem("exit", 23, "종료", "Common.None", null)
        };

        private enum KeyBindState { Idle, Capturing, Assigned }
        private enum SelectedAutoMouseType { None, Off, Left, Right }

        private sealed class ListEntry
        {
            public readonly bool IsNew;
            public readonly string Key;
            public readonly SavePath SaveItem;
            public string Display;

            public ListEntry(bool isNew, string key, string display, SavePath saveItem = null)
            {
                IsNew = isNew;
                Key = key ?? string.Empty;
                Display = display ?? string.Empty;
                SaveItem = saveItem;
            }

            public override string ToString() => Display;
        }

        private sealed class CommandDocItem
        {
            public readonly string Id;
            public readonly int ResourceIndex;
            public readonly string AliasKr;
            public readonly string ParamKey;
            public readonly string ParamLiteral;

            public CommandDocItem(string id, int resourceIndex, string aliasKr, string paramKey, string paramLiteral)
            {
                Id = id;
                ResourceIndex = resourceIndex;
                AliasKr = aliasKr;
                ParamKey = paramKey;
                ParamLiteral = paramLiteral;
            }

            public string FormatParameter()
            {
                if (ParamKey == null)
                    return ParamLiteral ?? string.Empty;
                if (ParamLiteral == null)
                    return T(ParamKey);
                return T(ParamKey, ParamLiteral);
            }

            public override string ToString() => Id;
        }

        internal Action<bool> ChannelChatState;

        private readonly KeyBindState[] _remapStates = new KeyBindState[RemapSlotCount];
        private readonly Keys[] _remapKeys = new Keys[RemapSlotCount];
        private readonly RadioButton[] _chatSlotButtons;
        private readonly RadioButton[] _helpButtons;
        private readonly MetroFramework.Controls.MetroButton[] _remapButtons;
        private readonly Label[] _remapLabels;

        private int _targetRemapSlot = -1;
        private SelectedAutoMouseType _targetMouse = SelectedAutoMouseType.None;
        private bool _isRemapKeyInput = false;
        private bool _isChatHotkeyInput = false;
        private bool _isAutoMouseInput = false;
        private bool _isRpgAddMode = true;
        private bool _isHeroAddMode = true;
        private bool _isLocaleSubscribed = false;
        private bool IsUpdating = false;
        private int CurrentChatIndex = 0;

        internal OptionForm()
        {
            InitializeComponent();

            _chatSlotButtons = new[]
            {
                RB_Chat1, RB_Chat2, RB_Chat3, RB_Chat4, RB_Chat5,
                RB_Chat6, RB_Chat7, RB_Chat8, RB_Chat9, RB_Chat0
            };

            _helpButtons = new[]
            {
                RB_Help1, RB_Help2, RB_Help3, RB_Help4, RB_Help5,
                RB_Help6, RB_Help7, RB_Help8, RB_Help9, RB_Help10
            };

            _remapButtons = new[] { Key7, Key8, Key4, Key5, Key1, Key2 };
            _remapLabels = new[] { Key7Text, Key8Text, Key4Text, Key5Text, Key1Text, Key2Text };

            EnableDoubleBuffered(banlistview);

            IsUpdating = true;
            try
            {
                Icon = Global.Properties.Resources.CirnixIcon;
                Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
                Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
                Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);

                Toggle_CommandHide.Checked = Settings.IsCommandHide;

                #region [    Warcraft Tab Initialize    ]
                Num_GameDelay.Value = ClampNumeric(Num_GameDelay, Settings.GameDelay);
                Num_GameStartDelay.Value = ClampNumeric(Num_GameStartDelay, Math.Abs(Convert.ToInt32(Settings.StartSpeed)));
                Toggle_HpCommandAuto.Checked = Settings.IsAutoHp;
                TB_MemoryOptimizationDelay.Text = Settings.MemoryOptimizeCoolDown.ToString();
                Toggle_MemoryOptimizationDelay.Checked = Settings.IsMemoryOptimize;
                Toggle_OutGameAutoMemoryOptimization.Checked = Settings.IsOptimizeAfterEndGame;
                Toggle_CheatMapCheck.Checked = Settings.IsCheatMapCheck;
                Combo_ScreenShotExtension.Text = Settings.ConvertExtention;
                Toggle_AutoConvert.Checked = Settings.IsConvertScreenShot;
                Toggle_RemoveOriginal.Checked = Settings.IsOriginalRemove;
                Toggle_War3FixClipboard.Checked = Settings.IsFixClipboard;
                Num_CameraDistance.Value = ClampNumeric(Num_CameraDistance, Convert.ToInt32(Settings.CameraDistance));
                Num_CameraX.Value = ClampNumeric(Num_CameraX, Convert.ToInt32(Settings.CameraAngleX));
                Num_CameraY.Value = ClampNumeric(Num_CameraY, Convert.ToInt32(Settings.CameraAngleY));
                Toggle_ChannelChatViewer.Checked = Settings.IsChannelChatDetect;
                TB_InstallPath.Text = Settings.InstallPath;
                IsMixFIleFormEnabled = IsMixFileInstalled;
                GetMixFileStates();
                #endregion

                #region [    RPG Tab Initialize    ]
                PopulateRpgListBox(preserveSelection: false);
                CB_AutoLoad.Checked = Settings.IsAutoLoad;
                CB_NewMapSaveFileAuto.Checked = Settings.IsGrabitiSaveAutoAdd;
                CB_SavesReplayAutoSave.Checked = CB_NoSavesReplaySave.Enabled = Settings.IsAutoReplay;
                CB_NoSavesReplaySave.Checked = Settings.NoSavedReplaySave;
                int presetIndex = Settings.SelectedCommand - 1;
                if (presetIndex < 0 || presetIndex >= TabControl_CommandPreset.TabCount)
                    presetIndex = 0;
                TabControl_CommandPreset.SelectedIndex = presetIndex;
                TB_CommandPreset1.Text = (Settings.CommandPreset1 ?? string.Empty).Replace("\n\n", "\n").Replace("\n", "\r\n");
                TB_CommandPreset2.Text = (Settings.CommandPreset2 ?? string.Empty).Replace("\n\n", "\n").Replace("\n", "\r\n");
                TB_CommandPreset3.Text = (Settings.CommandPreset3 ?? string.Empty).Replace("\n\n", "\n").Replace("\n", "\r\n");
                #endregion

                #region [    Macro Tab Initialize    ]
                if (isSmartKey(Keys.Q)) Qbutton.BackgroundImage = Properties.Resources.Q1button;
                if (isSmartKey(Keys.W)) Wbutton.BackgroundImage = Properties.Resources.W1button;
                if (isSmartKey(Keys.E)) Ebutton.BackgroundImage = Properties.Resources.E1button;
                if (isSmartKey(Keys.R)) Rbutton.BackgroundImage = Properties.Resources.R1button;
                if (isSmartKey(Keys.T)) Tbutton.BackgroundImage = Properties.Resources.T1button;
                if (isSmartKey(Keys.A)) Abutton.BackgroundImage = Properties.Resources.A1button;
                if (isSmartKey(Keys.D)) Dbutton.BackgroundImage = Properties.Resources.D1button;
                if (isSmartKey(Keys.F)) Fbutton.BackgroundImage = Properties.Resources.F1button;
                if (isSmartKey(Keys.G)) Gbutton.BackgroundImage = Properties.Resources.G1button;
                if (isSmartKey(Keys.Z)) Zbutton.BackgroundImage = Properties.Resources.Z1button;
                if (isSmartKey(Keys.X)) Xbutton.BackgroundImage = Properties.Resources.X1button;
                if (isSmartKey(Keys.C)) Cbutton.BackgroundImage = Properties.Resources.C1button;
                if (isSmartKey(Keys.V)) Vbutton.BackgroundImage = Properties.Resources.V1button;

                CB_BlockEsc.Checked = Settings.IsBlockEsc;
                CB_BlockSpace.Checked = Settings.IsBlockSpace;

                for (int i = 0; i < RemapSlotCount; i++)
                {
                    Keys mapped = GetSettingsKeyMap(i);
                    _remapKeys[i] = mapped;
                    _remapStates[i] = mapped != Keys.None ? KeyBindState.Assigned : KeyBindState.Idle;
                }
                Toggle_KeyRemapping.Checked = Settings.IsKeyRemapped;

                TB_ChatMacro.Text = chatHotkeyList[CurrentChatIndex].ChatMessage;
                Toggle_ChatMacro.Checked = chatHotkeyList[CurrentChatIndex].IsRegisted;
                for (int i = 0; i < _chatSlotButtons.Length; i++)
                {
                    if (chatHotkeyList.IsKeyRegisted(i))
                        SetChatSlotFont(i, 0, true);
                    if (chatHotkeyList[i].IsRegisted)
                        SetChatSlotFont(i, 1, true);
                }

                Toggle_AutoMouse.Checked = AutoMouse.Enabled;
                int autoMouseInterval = AutoMouse.Interval;
                if (autoMouseInterval < TrB_AutoMouseDelay.Minimum) autoMouseInterval = TrB_AutoMouseDelay.Minimum;
                if (autoMouseInterval > TrB_AutoMouseDelay.Maximum) autoMouseInterval = TrB_AutoMouseDelay.Maximum;
                TrB_AutoMouseDelay.Value = autoMouseInterval;
                Label_AutoMouseDelay.Text = $"{autoMouseInterval} ms";
                #endregion

                #region [    Command Tab Initialize    ]
                CommandListBox.BeginUpdate();
                try
                {
                    CommandListBox.Items.Clear();
                    CommandListBox.Items.AddRange(CommandDocs);
                }
                finally
                {
                    CommandListBox.EndUpdate();
                }

                Toggle_AutoFrequency.Checked = Settings.IsAutoFrequency;
                Number_ChatFrequency.Enabled = BTN_DetectFrequency.Enabled = !Settings.IsAutoFrequency;
                Number_ChatFrequency.Value = ClampNumeric(Number_ChatFrequency, Settings.ChatFrequency + 1);
                #endregion

                Banlistload();
                ApplyLocale();
            }
            finally
            {
                IsUpdating = false;
            }

            Locale.LanguageChanged += OnLanguageChanged;
            _isLocaleSubscribed = true;
            FormClosed += OptionForm_FormClosed;
        }

        private void OptionForm_FormClosed(object sender, FormClosedEventArgs e)
        {
            UnsubscribeLocale();
        }

        private void UnsubscribeLocale()
        {
            if (_isLocaleSubscribed)
            {
                Locale.LanguageChanged -= OnLanguageChanged;
                _isLocaleSubscribed = false;
            }
        }

        private void OnLanguageChanged()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired)
                    BeginInvoke(new Action(ApplyLocaleSafe));
                else
                    ApplyLocaleSafe();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        private void ApplyLocaleSafe()
        {
            if (IsDisposed) return;
            ApplyLocale();
        }

        public void ApplyLocale()
        {
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                Label_Title.Text = Text = T("Option.Title", Global.Theme.Title);
                CommandHideText.Text = T("Option.CommandHide");

                // Tab headers
                War3SettingTab.Text = T("Option.Tab.Warcraft");
                RPGTab.Text = T("Option.Tab.Save");
                MacroTab.Text = T("Option.Tab.Macro");
                BanList.Text = T("Option.Tab.BanList");
                metroTabPage1.Text = T("Option.Tab.Command");
                metroTabPage2.Text = T("Option.Tab.Help");
                LanguageTab.Text = T("Option.Tab.Language");

                // Warcraft tab
                GB_MixFile.Text = T("Option.War3.GBMix");
                label1.Text = T("Option.War3.MixNotice");
                GB_Manabar.Text = T("Option.War3.GBManabar");
                RB_EnableManabar.Text = T("Common.On");
                RB_DisableManabar.Text = T("Common.Off");
                GB_SpeenNumberize.Text = T("Option.War3.GBSpeedNumberize");
                RB_EnableSpeedNumberize.Text = T("Common.On");
                RB_DisableSpeedNumberize.Text = T("Common.Off");
                BTN_InstallMix.Text = T("Option.War3.BtnInstall");
                BTN_UninstallMix.Text = T("Option.War3.BtnUninstall");
                Label_CheatMapCheck.Text = T("Option.War3.CheatMapCheck");
                Label_ChannelChatViewer.Text = T("Option.War3.ChannelChatViewer");
                Label_War3FixClipboard.Text = T("Option.War3.FixClipboard");
                Label_HpCommandAuto.Text = T("Option.War3.HpCommandAuto");
                GB_ScreenShot.Text = T("Option.War3.GBScreenShot");
                Label_AutoConvert.Text = T("Option.War3.AutoConvert");
                Label_RemoveOriginal.Text = T("Option.War3.RemoveOriginal");
                GB_Host.Text = T("Option.War3.GBHost");
                BTN_HostApply.Text = T("Common.Apply");
                Label_GameDelay.Text = T("Option.War3.GameDelay");
                Label_GameStartDelay.Text = T("Option.War3.GameStartDelay");
                GroupBox_MemoryOptimization.Text = T("Option.War3.GBMemoryOpt");
                Label_MemoryOptimizationDelay.Text = T("Option.War3.MemoryOptDelay");
                Label_OutGameAutoMemoryOptimization.Text = T("Option.War3.OutGameMemoryOpt");
                GB_Camera.Text = T("Option.War3.GBCamera");
                BTN_CameraPresetJurrasic.Text = T("Option.War3.BtnPreset");
                BTN_CameraReset.Text = T("Option.War3.BtnReset");
                BTN_CameraApply.Text = T("Common.Apply");

                // Save / RPG tab
                CB_AutoLoad.Text = T("Option.Save.AutoLoad");
                Label_CommandPreset.Text = T("Option.Save.CommandPreset");
                TP_CommandPreset1.Text = T("Option.Save.Preset1");
                TP_CommandPreset2.Text = T("Option.Save.Preset2");
                TP_CommandPreset3.Text = T("Option.Save.Preset3");
                CB_NoSavesReplaySave.Text = T("Option.Save.NoSavedReplay");
                CB_SavesReplayAutoSave.Text = T("Option.Save.AutoReplay");
                CB_NewMapSaveFileAuto.Text = T("Option.Save.AutoDetectNewMap");
                BTN_Refresh.Text = T("Option.Save.BtnRefresh");
                Label_HeroList.Text = T("Option.Save.HeroList");
                Label_RPGList.Text = T("Option.Save.RPGList");
                groupBox4.Text = T("Option.Save.GBHero");
                BTN_HeroFolder.Text = T("Option.Save.OpenFolder");
                Label_HeroName.Text = T("Option.Save.Name");
                BTN_HeroDel.Text = T("Common.Delete");
                BTN_HeroAddMod.Text = _isHeroAddMode ? T("Common.Add") : T("Common.Modify");
                groupBox3.Text = T("Option.Save.GBRPG");
                BTN_RPGSetRegex.Text = T("Option.Save.EditFormat");
                BTN_RPGFolder.Text = T("Option.Save.OpenFolder");
                BTN_RPGDel.Text = T("Common.Delete");
                BTN_RPGAddMod.Text = _isRpgAddMode ? T("Common.Add") : T("Common.Modify");
                Label_RPGPath.Text = T("Option.Save.Path");
                Label_RPGEN.Text = T("Option.Save.EN");
                Label_RPGKR.Text = T("Option.Save.KR");
                RefreshListBoxEntryLabels(RPGListBox, isHeroList: false);
                RefreshListBoxEntryLabels(HeroListBox, isHeroList: true);

                // Macro tab
                GB_AutoMouse.Text = T("Option.Macro.GBAutoMouse");
                UpdateAutoMouseUI();
                GB_ChatMacro.Text = T("Option.Macro.GBChatMacro");
                Label_ChatMacro.Text = T("Option.Macro.ChatContent");
                UpdateChatMacroLocaleUI();
                GB_SmartKey.Text = T("Option.Macro.GBSmartKey");
                Label_ClickPrevention.Text = T("Option.Macro.BlockKeysLabel");
                CB_BlockEsc.Text = T("Option.Macro.BlockEsc");
                CB_BlockSpace.Text = T("Option.Macro.BlockSpace");
                GB_KeyReMap.Text = T("Option.Macro.GBKeyRemap");
                for (int i = 0; i < RemapSlotCount; i++)
                    UpdateRemapSlotUI(i);

                // BanList tab
                button2.Text = T("Common.Delete");
                button1.Text = T("Common.Add");
                label4.Text = T("Option.BanList.Reason");
                ReasonColumn.Text = T("Option.BanList.Reason");

                // Command tab
                BTN_HotKeyDebug.Text = T("Option.Cmd.BtnDebug");
                GB_ChatFrequency.Text = T("Option.Cmd.GBChatFreq");
                BTN_DetectFrequency.Text = T("Option.Cmd.BtnDetectFreq");
                Label_ChatFrequency.Text = T("Option.Cmd.ChannelNo");
                Label_AutoFrequency.Text = T("Option.Cmd.Auto");
                Label_ParameterInfo.Text = T("Option.Cmd.LabelParam");
                Label_CommandInfo.Text = T("Option.Cmd.LabelInput");
                Label_CommandListBox.Text = T("Option.Cmd.LabelList");
                RenderSelectedCommandDoc();

                // Help tab
                for (int i = 0; i < _helpButtons.Length; i++)
                    _helpButtons[i].Text = T($"Option.Help.{i + 1}.Tab");
                RenderActiveHelpText();

                // Language tab (always keep native endonyms)
                GB_Language.Text = T("Option.Lang.GroupTitle");
                Label_LanguageDesc.Text = T("Option.Lang.Description");
                RB_Lang_zhTW.Text = EndonymZhTW;
                RB_Lang_zhCN.Text = EndonymZhCN;
                RB_Lang_koKR.Text = EndonymKoKR;
                string currentCode = Locale.CurrentCode;
                RB_Lang_zhTW.Checked = string.Equals(currentCode, "zh-TW", StringComparison.Ordinal);
                RB_Lang_zhCN.Checked = string.Equals(currentCode, "zh-CN", StringComparison.Ordinal);
                RB_Lang_koKR.Checked = string.Equals(currentCode, "ko-KR", StringComparison.Ordinal);
                BTN_LangAuto.Text = T("Option.Lang.Auto");
                Label_CurrentLangInfo.Text = T(
                    "Option.Lang.CurrentInfo",
                    $"{GetNativeLocaleName(currentCode)} ({currentCode}) / OS: {CultureInfo.CurrentUICulture.Name}");
                Label_MixLangNotice.Text = T("Option.Lang.MixNotice");

                MainTabControl.Invalidate();
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private static string GetNativeLocaleName(string code)
        {
            if (string.Equals(code, "zh-CN", StringComparison.OrdinalIgnoreCase)) return EndonymZhCN;
            if (string.Equals(code, "ko-KR", StringComparison.OrdinalIgnoreCase)) return EndonymKoKR;
            return EndonymZhTW;
        }

        private static void EnableDoubleBuffered(Control control)
        {
            try
            {
                PropertyInfo prop = typeof(Control).GetProperty(
                    "DoubleBuffered",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                prop?.SetValue(control, true, null);
            }
            catch
            {
                // Best effort UI flicker reduction.
            }
        }

        private static decimal ClampNumeric(NumericUpDown control, decimal value)
        {
            if (value < control.Minimum) return control.Minimum;
            if (value > control.Maximum) return control.Maximum;
            return value;
        }

        private static bool IsModifierKey(Keys key)
        {
            switch (key)
            {
                case Keys.ControlKey:
                case Keys.LControlKey:
                case Keys.RControlKey:
                case Keys.ShiftKey:
                case Keys.LShiftKey:
                case Keys.RShiftKey:
                case Keys.Menu:
                case Keys.LMenu:
                case Keys.RMenu:
                case Keys.Control:
                case Keys.Shift:
                case Keys.Alt:
                case Keys.LWin:
                case Keys.RWin:
                case Keys.None:
                    return true;
                default:
                    return false;
            }
        }

        private void OptionForm_Activated(object sender, EventArgs e)
        {
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                #region [    RPG Tab Update    ]
                HeroListBox_Update(preserveSelection: true);
                #endregion
                #region [    Warcraft Tab Update    ]
                Num_GameDelay.Value = ClampNumeric(Num_GameDelay, Settings.GameDelay);
                Num_GameStartDelay.Value = ClampNumeric(Num_GameStartDelay, Settings.StartSpeed >= 1 ? (int)Settings.StartSpeed : 0);
                Num_CameraDistance.Value = ClampNumeric(Num_CameraDistance, (int)Settings.CameraDistance);
                Num_CameraY.Value = ClampNumeric(Num_CameraY, ((int)Settings.CameraAngleY) % 360);
                Num_CameraX.Value = ClampNumeric(Num_CameraX, ((int)Settings.CameraAngleX) % 360);
                IsMixFIleFormEnabled = IsMixFileInstalled;
                GetMixFileStates();
                #endregion
                Number_ChatFrequency.Value = ClampNumeric(Number_ChatFrequency, Settings.ChatFrequency + 1);
                Toggle_KeyRemapping.Checked = Settings.IsKeyRemapped;
                CB_BlockEsc.Checked = Settings.IsBlockEsc;
                CB_BlockSpace.Checked = Settings.IsBlockSpace;
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        #region [    Warcraft Tab Setting    ]
        private void DelayApplyBTN_Click(object sender, EventArgs e)
        {
            Settings.GameDelay = ControlDelay.GameDelay = Convert.ToInt32(Num_GameDelay.Value);
            int startDelay = Convert.ToInt32(Num_GameStartDelay.Value);
            Settings.StartSpeed = GameDll.StartDelay = startDelay <= 0 ? 0.01f : startDelay;
        }

        private void HpCommandAutoToggle_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsAutoHp = Toggle_HpCommandAuto.Checked;
        }

        private void MemoryOptimizationEdit_Leave(object sender, EventArgs e)
        {
            if (int.TryParse(TB_MemoryOptimizationDelay.Text, out int minutes) && minutes > 0)
            {
                Settings.MemoryOptimizeCoolDown = minutes;
            }
            else
            {
                TB_MemoryOptimizationDelay.Text = Settings.MemoryOptimizeCoolDown.ToString();
            }
        }

        private void MemoryOptimizationToggle_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsMemoryOptimize = Toggle_MemoryOptimizationDelay.Checked;
        }

        private void OutGameAutoMemoryOptimizationToggle_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsOptimizeAfterEndGame = Toggle_OutGameAutoMemoryOptimization.Checked;
        }

        private void Toggle_CheatMapCheck_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsCheatMapCheck = Toggle_CheatMapCheck.Checked;
        }

        private void BTN_CameraPresetJurrasic_Click(object sender, EventArgs e)
        {
            Num_CameraDistance.Value = ClampNumeric(Num_CameraDistance, 3318);
            GameDll.CameraDistance = Settings.CameraDistance = 3318.4f;
            Num_CameraY.Value = ClampNumeric(Num_CameraY, 283);
            GameDll.CameraAngleY = Settings.CameraAngleY = 283.4f;
            Num_CameraX.Value = ClampNumeric(Num_CameraX, 101);
            GameDll.CameraAngleX = Settings.CameraAngleX = 100.7f;
            GameDll.CameraInit();
        }

        private void CameraResetBTN_Click(object sender, EventArgs e)
        {
            Num_CameraDistance.Value = ClampNumeric(Num_CameraDistance, 1650);
            GameDll.CameraDistance = Settings.CameraDistance = 1650.0f;
            Num_CameraY.Value = ClampNumeric(Num_CameraY, 304);
            GameDll.CameraAngleY = Settings.CameraAngleY = 304.0f;
            Num_CameraX.Value = ClampNumeric(Num_CameraX, 90);
            GameDll.CameraAngleX = Settings.CameraAngleX = 90.0f;
            GameDll.CameraInit();
        }

        private void CameraApplyBTN_Click(object sender, EventArgs e)
        {
            GameDll.CameraDistance = Settings.CameraDistance = Convert.ToInt32(Num_CameraDistance.Value);
            GameDll.CameraAngleY = Settings.CameraAngleY = Convert.ToInt32(Num_CameraY.Value);
            GameDll.CameraAngleX = Settings.CameraAngleX = Convert.ToInt32(Num_CameraX.Value);
            GameDll.CameraInit();
        }

        private void ScreenShotFileNameExtensionList_TextChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.ConvertExtention = Combo_ScreenShotExtension.Text;
        }

        private void TgaAutoConvertToggle_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            ScreenShotWatcher.EnableRaisingEvents = Settings.IsConvertScreenShot = Toggle_AutoConvert.Checked;
        }

        private void TgaOriginallyDeleteToggle_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsOriginalRemove = Toggle_RemoveOriginal.Checked;
        }

        private void War3AutoKillToggle_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsFixClipboard = Toggle_War3FixClipboard.Checked;
            if (Toggle_War3FixClipboard.Checked)
                ClipboardConverter.FixStart();
            else
                ClipboardConverter.FixEnd();
        }

        private void CommandHideToggle_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsCommandHide = Toggle_CommandHide.Checked;
        }

        private void Toggle_ChannelChatViewer_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            ChannelChatState?.Invoke(Settings.IsChannelChatDetect = Toggle_ChannelChatViewer.Checked);
        }

        #region [    Mix File Setting    ]
        private void GetMixFileStates()
        {
            Manabar = MixtapeDeployer.ReadIniBool(Settings.InstallPath, MixtapeDeployer.KeyManaBar);
            SpeedNumberize = MixtapeDeployer.ReadIniBool(Settings.InstallPath, MixtapeDeployer.KeyShowAsMs);
        }

        private bool IsMixFileInstalled {
            get {
                string mixPath = MixtapeDeployer.GetMixPath(Settings.InstallPath);
                return !string.IsNullOrEmpty(mixPath) && File.Exists(mixPath);
            }
        }

        private bool IsMixFIleFormEnabled {
            get => BTN_UninstallMix.Enabled;
            set {
                GB_SpeenNumberize.Enabled =
                BTN_UninstallMix.Enabled =
                GB_Manabar.Enabled = value;
                BTN_InstallMix.Enabled = !value;
            }
        }

        private bool SpeedNumberize {
            get => RB_EnableSpeedNumberize.Checked;
            set {
                RB_EnableSpeedNumberize.Checked = value;
                RB_DisableSpeedNumberize.Checked = !value;
            }
        }

        private bool Manabar {
            get => RB_EnableManabar.Checked;
            set {
                RB_EnableManabar.Checked = value;
                RB_DisableManabar.Checked = !value;
            }
        }

        private void BTN_InstallMix_Click(object sender, EventArgs e)
        {
            MixDeployStatus status = MixtapeDeployer.EnsureMixInstalled(Settings.InstallPath, defaultShowAsMs: false);
            switch (status)
            {
                case MixDeployStatus.NoInstallPath:
                    MetroDialog.OK(T("Mix.InstallPathErrorTitle"), T("Mix.InstallPathErrorMsg"));
                    break;
                case MixDeployStatus.Upgraded:
                    MetroDialog.OK(T("Mix.UpgradedTitle"), T("Mix.UpgradedMsg"));
                    break;
                case MixDeployStatus.CustomSkipped:
                    MetroDialog.OK(T("Mix.CustomSkippedTitle"), T("Mix.CustomSkippedMsg"));
                    break;
                case MixDeployStatus.Failed:
                    MetroDialog.OK(T("Common.Error"), T("Mix.DeleteErrorMsg"));
                    break;
            }
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                IsMixFIleFormEnabled = IsMixFileInstalled;
                GetMixFileStates();
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private void BTN_UninstallMix_Click(object sender, EventArgs e)
        {
            string mixPath = MixtapeDeployer.GetMixPath(Settings.InstallPath);
            string iniPath = MixtapeDeployer.GetIniPath(Settings.InstallPath);
            if (string.IsNullOrEmpty(mixPath))
            {
                MetroDialog.OK(T("Mix.InstallPathErrorTitle"), T("Mix.InstallPathErrorMsg"));
                return;
            }
            try
            {
                if (File.Exists(mixPath)) File.Delete(mixPath);
                if (!string.IsNullOrEmpty(iniPath) && File.Exists(iniPath)) File.Delete(iniPath);
            }
            catch
            {
                MetroDialog.OK(T("Mix.DeleteErrorTitle"), T("Mix.DeleteErrorMsg"));
            }
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                IsMixFIleFormEnabled = IsMixFileInstalled;
                GetMixFileStates();
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private void BTN_InstallPath_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog FDialog = new OpenFileDialog())
            {
                FDialog.Title = T("Option.War3.SelectExeTitle");
                FDialog.Filter = T("Option.War3.SelectExeFilter");
                if (FDialog.ShowDialog() != DialogResult.OK) return;
                Settings.InstallPath = TB_InstallPath.Text = Path.GetDirectoryName(FDialog.FileName);
            }
            MixtapeDeployer.SyncLanguage(Settings.InstallPath, Locale.CurrentCode);
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                IsMixFIleFormEnabled = IsMixFileInstalled;
                GetMixFileStates();
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private void RB_EnableSpeedNumberize_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            MixtapeDeployer.WriteIniBool(Settings.InstallPath, MixtapeDeployer.KeyShowAsMs, RB_EnableSpeedNumberize.Checked);
        }

        private void RB_EnableManabar_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            MixtapeDeployer.WriteIniBool(Settings.InstallPath, MixtapeDeployer.KeyManaBar, RB_EnableManabar.Checked);
        }
        #endregion
        #endregion

        #region [    RPG Tab Setting    ]
        private void PopulateRpgListBox(bool preserveSelection)
        {
            SavePath selectedSaveItem = preserveSelection && RPGListBox.SelectedItem is ListEntry prev && !prev.IsNew
                ? prev.SaveItem
                : null;
            bool wasNewSelected = preserveSelection && RPGListBox.SelectedIndex == 0;

            RPGListBox.BeginUpdate();
            try
            {
                RPGListBox.Items.Clear();
                RPGListBox.Items.Add(new ListEntry(true, string.Empty, T("Common.NewEntry")));

                if (saveFilePath.Count > 0)
                {
                    List<ListEntry> entries = new List<ListEntry>(saveFilePath.Count);
                    foreach (SavePath item in saveFilePath)
                    {
                        string display = string.IsNullOrEmpty(item.nameKR) ? item.nameEN : item.nameKR;
                        string key = string.IsNullOrEmpty(item.nameEN) ? item.nameKR : item.nameEN;
                        entries.Add(new ListEntry(false, key, display, item));
                    }
                    entries.Sort((a, b) => string.Compare(a.Display, b.Display, StringComparison.OrdinalIgnoreCase));
                    for (int i = 0; i < entries.Count; i++)
                        RPGListBox.Items.Add(entries[i]);
                }

                if (wasNewSelected)
                {
                    RPGListBox.SelectedIndex = 0;
                }
                else if (selectedSaveItem != null)
                {
                    int matchIndex = -1;
                    for (int i = 1; i < RPGListBox.Items.Count; i++)
                    {
                        if (RPGListBox.Items[i] is ListEntry entry && ReferenceEquals(entry.SaveItem, selectedSaveItem))
                        {
                            matchIndex = i;
                            break;
                        }
                    }
                    RPGListBox.SelectedIndex = matchIndex;
                }
            }
            finally
            {
                RPGListBox.EndUpdate();
            }
        }

        private void RefreshListBoxEntryLabels(ListBox listBox, bool isHeroList)
        {
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            int selectedIdx = listBox.SelectedIndex;
            listBox.BeginUpdate();
            try
            {
                bool hasBothDefaults = false;
                if (isHeroList)
                {
                    bool hasKr = false;
                    bool hasZh = false;
                    for (int i = 0; i < listBox.Items.Count; i++)
                    {
                        if (listBox.Items[i] is ListEntry e && !e.IsNew)
                        {
                            if (string.Equals(e.Key, SaveCategoryResolver.DefaultKoreanCategory, StringComparison.Ordinal))
                                hasKr = true;
                            else if (string.Equals(e.Key, SaveCategoryResolver.DefaultChineseCategory, StringComparison.Ordinal))
                                hasZh = true;
                        }
                    }
                    hasBothDefaults = hasKr && hasZh;
                }

                for (int i = 0; i < listBox.Items.Count; i++)
                {
                    ListEntry entry = listBox.Items[i] as ListEntry;
                    if (entry == null) continue;

                    string nextDisplay;
                    if (entry.IsNew)
                    {
                        nextDisplay = T("Common.NewEntry");
                    }
                    else if (isHeroList)
                    {
                        nextDisplay = FormatHeroDisplayName(entry.Key, hasBothDefaults);
                    }
                    else
                    {
                        nextDisplay = entry.Display;
                    }

                    if (!string.Equals(entry.Display, nextDisplay, StringComparison.Ordinal))
                    {
                        entry.Display = nextDisplay;
                        listBox.Items[i] = entry;
                    }
                }

                if (selectedIdx >= 0 && selectedIdx < listBox.Items.Count)
                    listBox.SelectedIndex = selectedIdx;
            }
            finally
            {
                listBox.EndUpdate();
                IsUpdating = prevUpdating;
            }
        }

        private static string FormatHeroDisplayName(string physicalName, bool hasBothDefaults)
        {
            string display = SaveCategoryResolver.GetDisplayName(physicalName);
            if (hasBothDefaults && SaveCategoryResolver.IsDefaultCategoryName(physicalName))
                return $"{display} ({physicalName})";
            return display;
        }

        private SavePath GetSelectedSaveItem()
        {
            ListEntry entry = RPGListBox.SelectedItem as ListEntry;
            return (entry != null && !entry.IsNew) ? entry.SaveItem : null;
        }

        private string GetSelectedRpgFullPath()
        {
            SavePath item = GetSelectedSaveItem();
            if (item == null) return null;
            return $"{DocumentPath}\\CustomMapData{item.path}";
        }

        private void RPGListBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;

            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                TB_RPGKR.Text = TB_RPGEN.Text = TB_RPGPath.Text = string.Empty;
                BTN_RPGDel.Enabled = BTN_RPGFolder.Enabled = false;
                HeroListBox_Update(preserveSelection: false);

                ListEntry entry = RPGListBox.SelectedItem as ListEntry;
                if (entry == null)
                {
                    TB_RPGKR.Enabled = TB_RPGEN.Enabled = TB_RPGPath.Enabled = BTN_RPGPath.Enabled = BTN_RPGAddMod.Enabled = false;
                    _isRpgAddMode = true;
                    BTN_RPGAddMod.Text = T("Common.Add");
                    return;
                }

                TB_RPGKR.Enabled = TB_RPGEN.Enabled = TB_RPGPath.Enabled = BTN_RPGPath.Enabled = BTN_RPGAddMod.Enabled = true;
                if (entry.IsNew || RPGListBox.SelectedIndex == 0)
                {
                    _isRpgAddMode = true;
                    BTN_RPGAddMod.Text = T("Common.Add");
                    return;
                }

                BTN_RPGDel.Enabled = BTN_RPGFolder.Enabled = true;
                _isRpgAddMode = false;
                BTN_RPGAddMod.Text = T("Common.Modify");
                SavePath item = entry.SaveItem;
                TB_RPGKR.Text = item?.nameKR ?? string.Empty;
                TB_RPGEN.Text = item?.nameEN ?? string.Empty;
                TB_RPGPath.Text = item != null ? $"{DocumentPath}\\CustomMapData{item.path}" : string.Empty;
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private void HeroListBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;

            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                TB_HeroName.Text = string.Empty;
                BTN_HeroDel.Enabled = BTN_HeroFolder.Enabled = false;

                ListEntry entry = HeroListBox.SelectedItem as ListEntry;
                if (entry == null)
                {
                    TB_HeroName.Enabled = BTN_HeroAddMod.Enabled = false;
                    _isHeroAddMode = true;
                    BTN_HeroAddMod.Text = T("Common.Add");
                    return;
                }

                TB_HeroName.Enabled = true;
                if (entry.IsNew || HeroListBox.SelectedIndex == 0)
                {
                    _isHeroAddMode = true;
                    BTN_HeroAddMod.Text = T("Common.Add");
                    BTN_HeroAddMod.Enabled = false;
                    return;
                }

                BTN_HeroDel.Enabled = BTN_HeroFolder.Enabled = true;
                BTN_HeroAddMod.Enabled = true;
                _isHeroAddMode = false;
                BTN_HeroAddMod.Text = T("Common.Modify");
                TB_HeroName.Text = entry.Key;
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private void HeroListBox_Update(bool preserveSelection)
        {
            string prevHeroKey = preserveSelection && HeroListBox.SelectedItem is ListEntry prev && !prev.IsNew
                ? prev.Key
                : null;
            bool wasNewSelected = preserveSelection && HeroListBox.SelectedIndex == 0;
            string savedHeroText = preserveSelection ? TB_HeroName.Text : string.Empty;
            bool prevHeroAddEnabled = preserveSelection && BTN_HeroAddMod.Enabled;

            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            HeroListBox.BeginUpdate();
            try
            {
                HeroListBox.Items.Clear();
                string rpgPath = GetSelectedRpgFullPath();
                if (string.IsNullOrEmpty(rpgPath))
                {
                    TB_HeroName.Text = string.Empty;
                    TB_HeroName.Enabled = BTN_HeroAddMod.Enabled = BTN_HeroDel.Enabled = BTN_HeroFolder.Enabled = false;
                    _isHeroAddMode = true;
                    BTN_HeroAddMod.Text = T("Common.Add");
                    return;
                }

                HeroListBox.Items.Add(new ListEntry(true, string.Empty, T("Common.NewEntry")));
                string[] dirs = GetDirectoryList(rpgPath);
                bool hasKr = false;
                bool hasZh = false;
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (string.Equals(dirs[i], SaveCategoryResolver.DefaultKoreanCategory, StringComparison.Ordinal))
                        hasKr = true;
                    else if (string.Equals(dirs[i], SaveCategoryResolver.DefaultChineseCategory, StringComparison.Ordinal))
                        hasZh = true;
                }
                bool hasBothDefaults = hasKr && hasZh;

                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                int matchIndex = -1;
                for (int i = 0; i < dirs.Length; i++)
                {
                    string dir = dirs[i];
                    HeroListBox.Items.Add(new ListEntry(false, dir, FormatHeroDisplayName(dir, hasBothDefaults)));
                    if (prevHeroKey != null && string.Equals(dir, prevHeroKey, StringComparison.Ordinal))
                        matchIndex = i + 1;
                }

                if (wasNewSelected)
                {
                    HeroListBox.SelectedIndex = 0;
                    TB_HeroName.Text = savedHeroText;
                    TB_HeroName.Enabled = true;
                    BTN_HeroAddMod.Enabled = prevHeroAddEnabled;
                    BTN_HeroDel.Enabled = BTN_HeroFolder.Enabled = false;
                    _isHeroAddMode = true;
                    BTN_HeroAddMod.Text = T("Common.Add");
                }
                else if (matchIndex >= 1)
                {
                    HeroListBox.SelectedIndex = matchIndex;
                    TB_HeroName.Text = savedHeroText;
                    TB_HeroName.Enabled = true;
                    BTN_HeroAddMod.Enabled = prevHeroAddEnabled;
                    BTN_HeroDel.Enabled = BTN_HeroFolder.Enabled = true;
                    _isHeroAddMode = false;
                    BTN_HeroAddMod.Text = T("Common.Modify");
                }
                else
                {
                    TB_HeroName.Text = string.Empty;
                    TB_HeroName.Enabled = BTN_HeroAddMod.Enabled = BTN_HeroDel.Enabled = BTN_HeroFolder.Enabled = false;
                    _isHeroAddMode = true;
                    BTN_HeroAddMod.Text = T("Common.Add");
                }
            }
            finally
            {
                HeroListBox.EndUpdate();
                IsUpdating = prevUpdating;
            }
        }

        #region [    RPG Setting    ]
        private void BTN_RPGPath_Click(object sender, EventArgs e)
        {
            using (FolderBrowser FDialog = new FolderBrowser())
            {
                FDialog.UseDescriptionForTitle = true;
                FDialog.Description = T("Option.Save.SelectFolderDesc");
                if (FDialog.ShowDialog() != DialogResult.OK) return;
                string directoryName = FDialog.SelectedPath;
                if (string.IsNullOrEmpty(directoryName) || directoryName.IndexOf("CustomMapData", StringComparison.OrdinalIgnoreCase) == -1)
                {
                    MetroDialog.OK(T("Option.Save.InvalidPathTitle"), T("Option.Save.MissingCustomMapData"));
                    return;
                }
                TB_RPGPath.Text = directoryName;
                TB_RPGEN.Text = Path.GetFileNameWithoutExtension(directoryName);
            }
        }

        private void BTN_RPGAddMod_Click(object sender, EventArgs e)
        {
            int pathIndex = TB_RPGPath.Text.IndexOf("CustomMapData", StringComparison.Ordinal);
            if (pathIndex == -1)
            {
                MetroDialog.OK(T("Option.Save.InvalidPathTitle"), T("Option.Save.CheckPathMsg"));
                return;
            }
            if (_isRpgAddMode)
            {
                saveFilePath.AddPath(TB_RPGPath.Text, TB_RPGEN.Text, TB_RPGKR.Text);
            }
            else
            {
                SavePath item = GetSelectedSaveItem();
                if (item == null) return;
                item.nameEN = TB_RPGEN.Text;
                item.nameKR = TB_RPGKR.Text;
                item.path = TB_RPGPath.Text.Substring(pathIndex + 13);
                saveFilePath.Save();
            }
            ListUpdate?.Invoke(0);
            BTN_Refresh_Click(sender, e);
        }

        private void BTN_RPGDel_Click(object sender, EventArgs e)
        {
            if (RPGListBox.Items.Count <= 2)
            {
                MetroDialog.OK(T("Option.Save.DeleteFailTitle"), T("Option.Save.MinOneItem"));
                return;
            }
            ListEntry entry = RPGListBox.SelectedItem as ListEntry;
            if (entry == null || entry.IsNew || entry.SaveItem == null) return;
            if (!MetroDialog.YesNo(T("Option.Save.ConfirmRemoveTitle"), T("Option.Save.ConfirmRpgRemoveMsg", entry.Display))) return;
            saveFilePath.RemoveAt(saveFilePath.IndexOf(entry.SaveItem));
            saveFilePath.Save();
            ListUpdate?.Invoke(0);
            BTN_Refresh_Click(sender, e);
        }

        private void BTN_RPGFolder_Click(object sender, EventArgs e)
        {
            string fullPath = GetSelectedRpgFullPath();
            if (!string.IsNullOrEmpty(fullPath) && Directory.Exists(fullPath))
                Process.Start(fullPath);
        }

        private void BTN_RPGSetRegex_Click(object sender, EventArgs e)
        {
        }
        #endregion

        #region [    Hero Setting    ]
        private void TB_HeroName_TextChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            ListEntry entry = HeroListBox.SelectedItem as ListEntry;
            if (entry == null)
            {
                BTN_HeroAddMod.Enabled = false;
                return;
            }
            string safeName = GetDirectorySafeName(TB_HeroName.Text).Trim();
            if (string.IsNullOrEmpty(safeName))
            {
                BTN_HeroAddMod.Enabled = false;
                return;
            }
            string currentKey = entry.IsNew ? string.Empty : entry.Key;
            BTN_HeroAddMod.Enabled = !safeName.Equals(currentKey, StringComparison.OrdinalIgnoreCase);
        }

        private void BTN_HeroAddMod_Click(object sender, EventArgs e)
        {
            string rpgPath = GetSelectedRpgFullPath();
            if (string.IsNullOrEmpty(rpgPath)) return;

            string safeName = GetDirectorySafeName(TB_HeroName.Text).Trim();
            if (string.IsNullOrEmpty(safeName)) return;
            TB_HeroName.Text = safeName;

            string targetPath = Path.Combine(rpgPath, safeName);
            if (_isHeroAddMode)
            {
                if (Directory.Exists(targetPath))
                {
                    MetroDialog.OK(T("Option.Save.NameExistsTitle"), T("Option.Save.NameExistsMsg", safeName));
                    return;
                }
                Directory.CreateDirectory(targetPath);
            }
            else
            {
                ListEntry heroEntry = HeroListBox.SelectedItem as ListEntry;
                if (heroEntry == null || heroEntry.IsNew) return;
                if (!string.Equals(heroEntry.Key, safeName, StringComparison.OrdinalIgnoreCase) && Directory.Exists(targetPath))
                {
                    MetroDialog.OK(T("Option.Save.NameExistsTitle"), T("Option.Save.NameExistsMsg", safeName));
                    return;
                }
                try
                {
                    Directory.Move(Path.Combine(rpgPath, heroEntry.Key), targetPath);
                }
                catch
                {
                    MetroDialog.OK(T("Option.Save.ModifyFailTitle"), T("Option.Save.ModifyInUseMsg"));
                    return;
                }
            }
            ListUpdate?.Invoke(1);
            HeroListBox_Update(preserveSelection: false);
        }

        private void BTN_HeroDel_Click(object sender, EventArgs e)
        {
            if (HeroListBox.Items.Count <= 2)
            {
                MetroDialog.OK(T("Option.Save.DeleteFailTitle"), T("Option.Save.MinOneItem"));
                return;
            }
            string rpgPath = GetSelectedRpgFullPath();
            ListEntry heroEntry = HeroListBox.SelectedItem as ListEntry;
            if (string.IsNullOrEmpty(rpgPath) || heroEntry == null || heroEntry.IsNew) return;

            if (!MetroDialog.YesNo(T("Option.Save.ConfirmRemoveTitle"), T("Option.Save.ConfirmHeroRemoveMsg", heroEntry.Display))) return;
            string path = Path.Combine(rpgPath, heroEntry.Key);
            try
            {
                DirectoryInfo dirInfo = new DirectoryInfo(path);
                if (dirInfo.Exists)
                {
                    foreach (FileInfo file in dirInfo.EnumerateFiles("*.*", SearchOption.AllDirectories))
                        file.Attributes = FileAttributes.Normal;
                    dirInfo.Delete(true);
                }
            }
            catch
            {
                MetroDialog.OK(T("Option.Save.DeleteFailTitle"), T("Option.Save.DeleteInUseMsg"));
                return;
            }
            ListUpdate?.Invoke(1);
            HeroListBox_Update(preserveSelection: false);
        }

        private void BTN_HeroFolder_Click(object sender, EventArgs e)
        {
            string rpgPath = GetSelectedRpgFullPath();
            ListEntry heroEntry = HeroListBox.SelectedItem as ListEntry;
            if (string.IsNullOrEmpty(rpgPath) || heroEntry == null || heroEntry.IsNew) return;
            string fullPath = Path.Combine(rpgPath, heroEntry.Key);
            if (Directory.Exists(fullPath))
                Process.Start(fullPath);
        }
        #endregion

        private void BTN_Refresh_Click(object sender, EventArgs e)
        {
            PopulateRpgListBox(preserveSelection: false);
            RPGListBox.SelectedIndex = -1;
            RPGListBox_SelectedIndexChanged(sender, e);
        }
        #endregion

        private void CB_AutoLoad_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsAutoLoad = CB_AutoLoad.Checked;
        }

        private void NewMapSaveFileAutoSense_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsGrabitiSaveAutoAdd = CB_NewMapSaveFileAuto.Checked;
        }

        private void SavesReplayAutoSave_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            ReplayWatcher.EnableRaisingEvents = CB_NoSavesReplaySave.Enabled = Settings.IsAutoReplay = CB_SavesReplayAutoSave.Checked;
        }

        private void NoSavesReplaySave_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.NoSavedReplaySave = CB_NoSavesReplaySave.Checked;
        }

        #region [    Command Preset Setting    ]
        private void TabControl_CommandPreset_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.SelectedCommand = TabControl_CommandPreset.SelectedIndex + 1;
        }

        private void TB_CommandPreset1_TextChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.CommandPreset1 = TB_CommandPreset1.Text.Replace("\n\n", "\n").Replace("\r\n", "\n");
        }

        private void TB_CommandPreset2_TextChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.CommandPreset2 = TB_CommandPreset2.Text.Replace("\n\n", "\n").Replace("\r\n", "\n");
        }

        private void TB_CommandPreset3_TextChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.CommandPreset3 = TB_CommandPreset3.Text.Replace("\n\n", "\n").Replace("\r\n", "\n");
        }
        #endregion

        #region [    Macro Tab Setting    ]
        #region [    Smart Key Setting    ]
        private void ToggleSmartKeyButton(MetroFramework.Controls.MetroButton button, Keys key, Image offImage, Image onImage)
        {
            if (isSmartKey(key))
            {
                button.BackgroundImage = offImage;
                SetSmartKey(key, false);
            }
            else
            {
                if (hotkeyCheck(key)) return;
                button.BackgroundImage = onImage;
                SetSmartKey(key, true);
            }
        }

        private void Qbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Qbutton, Keys.Q, Properties.Resources.Qbutton, Properties.Resources.Q1button);
        private void Wbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Wbutton, Keys.W, Properties.Resources.Wbutton, Properties.Resources.W1button);
        private void Ebutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Ebutton, Keys.E, Properties.Resources.Ebutton, Properties.Resources.E1button);
        private void Rbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Rbutton, Keys.R, Properties.Resources.Rbutton, Properties.Resources.R1button);
        private void Tbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Tbutton, Keys.T, Properties.Resources.Tbutton, Properties.Resources.T1button);
        private void Abutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Abutton, Keys.A, Properties.Resources.Abutton, Properties.Resources.A1button);
        private void Dbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Dbutton, Keys.D, Properties.Resources.Dbutton, Properties.Resources.D1button);
        private void Fbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Fbutton, Keys.F, Properties.Resources.Fbutton, Properties.Resources.F1button);
        private void Gbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Gbutton, Keys.G, Properties.Resources.Gbutton, Properties.Resources.G1button);
        private void Zbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Zbutton, Keys.Z, Properties.Resources.Zbutton, Properties.Resources.Z1button);
        private void Xbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Xbutton, Keys.X, Properties.Resources.Xbutton, Properties.Resources.X1button);
        private void Cbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Cbutton, Keys.C, Properties.Resources.Cbutton, Properties.Resources.C1button);
        private void Vbutton_Click(object sender, EventArgs e) => ToggleSmartKeyButton(Vbutton, Keys.V, Properties.Resources.Vbutton, Properties.Resources.V1button);

        private void HandleBlockKeyToggle(CheckBox checkBox, Keys key, Action<bool> persist)
        {
            if (IsUpdating) return;
            bool enable = checkBox.Checked;
            if (enable)
            {
                if (!hotkeyList.SetBlockedKey(key, true, out _))
                {
                    MetroDialog.OK(
                        T("Option.Macro.HotkeyExistsTitle"),
                        T("Option.Macro.BlockConflictMsg", GetHotkeyString(key)));
                    bool prevUpdating = IsUpdating;
                    IsUpdating = true;
                    try
                    {
                        checkBox.Checked = false;
                    }
                    finally
                    {
                        IsUpdating = prevUpdating;
                    }
                    persist(false);
                    return;
                }
            }
            else
            {
                hotkeyList.SetBlockedKey(key, false, out _);
            }
            persist(enable);
        }

        private void CB_BlockEsc_CheckedChanged(object sender, EventArgs e)
            => HandleBlockKeyToggle(CB_BlockEsc, Keys.Escape, value => Settings.IsBlockEsc = value);

        private void CB_BlockSpace_CheckedChanged(object sender, EventArgs e)
            => HandleBlockKeyToggle(CB_BlockSpace, Keys.Space, value => Settings.IsBlockSpace = value);

        private bool hotkeyCheck(Keys key)
        {
            if (hotkeyList.IsRegistered(key) && !isKeyReMapped(key))
            {
                MetroDialog.OK(T("Option.Macro.HotkeyExistsTitle"), T("Option.Macro.HotkeyAnyConflictMsg"));
                return true;
            }
            return false;
        }
        #endregion

        #region [    Key Remapping Setting    ]
        private static Keys GetSettingsKeyMap(int slot)
        {
            switch (slot)
            {
                case 0: return (Keys)Settings.KeyMap7;
                case 1: return (Keys)Settings.KeyMap8;
                case 2: return (Keys)Settings.KeyMap4;
                case 3: return (Keys)Settings.KeyMap5;
                case 4: return (Keys)Settings.KeyMap1;
                case 5: return (Keys)Settings.KeyMap2;
                default: return Keys.None;
            }
        }

        private static void SetSettingsKeyMap(int slot, Keys key)
        {
            int raw = (int)key;
            switch (slot)
            {
                case 0: Settings.KeyMap7 = raw; break;
                case 1: Settings.KeyMap8 = raw; break;
                case 2: Settings.KeyMap4 = raw; break;
                case 3: Settings.KeyMap5 = raw; break;
                case 4: Settings.KeyMap1 = raw; break;
                case 5: Settings.KeyMap2 = raw; break;
            }
        }

        private void UpdateRemapSlotUI(int slot)
        {
            if (slot < 0 || slot >= RemapSlotCount) return;
            switch (_remapStates[slot])
            {
                case KeyBindState.Idle:
                    _remapButtons[slot].Text = RemapDigits[slot].ToString(CultureInfo.InvariantCulture);
                    _remapLabels[slot].Text = T("Option.Macro.KeypadFormat", RemapDigits[slot]);
                    break;
                case KeyBindState.Capturing:
                    _remapButtons[slot].Text = "...";
                    _remapLabels[slot].Text = T("Option.Macro.KeypadFormat", RemapDigits[slot]);
                    break;
                case KeyBindState.Assigned:
                    _remapButtons[slot].Text = "X";
                    _remapLabels[slot].Text = GetHotkeyString(_remapKeys[slot]);
                    break;
            }
        }

        private void HandleRemapButtonClick(int slot)
        {
            KeyBindState previousState = _remapStates[slot];
            KeyReMapDefault();
            switch (previousState)
            {
                case KeyBindState.Idle:
                    _remapStates[slot] = KeyBindState.Capturing;
                    _isRemapKeyInput = true;
                    _targetRemapSlot = slot;
                    UpdateRemapSlotUI(slot);
                    break;
                case KeyBindState.Capturing:
                    // Cancelled by KeyReMapDefault().
                    break;
                case KeyBindState.Assigned:
                    Keys oldKey = _remapKeys[slot];
                    if (isRemappedSmartkey(oldKey)) break;
                    if (oldKey != Keys.None
                        && hotkeyList.TryGetOwner(oldKey, out HotkeyOwner owner)
                        && owner == HotkeyOwner.KeyRemap)
                    {
                        hotkeyList.UnRegister(oldKey);
                    }
                    _remapKeys[slot] = Keys.None;
                    _remapStates[slot] = KeyBindState.Idle;
                    SetSettingsKeyMap(slot, Keys.None);
                    UpdateRemapSlotUI(slot);
                    break;
            }
        }

        private void Key7_Click(object sender, EventArgs e) => HandleRemapButtonClick(0);
        private void Key8_Click(object sender, EventArgs e) => HandleRemapButtonClick(1);
        private void Key4_Click(object sender, EventArgs e) => HandleRemapButtonClick(2);
        private void Key5_Click(object sender, EventArgs e) => HandleRemapButtonClick(3);
        private void Key1_Click(object sender, EventArgs e) => HandleRemapButtonClick(4);
        private void Key2_Click(object sender, EventArgs e) => HandleRemapButtonClick(5);

        private void Toggle_KeyRemapping_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            KeyReMapDefault();

            if (Toggle_KeyRemapping.Checked)
            {
                HashSet<Keys> seen = new HashSet<Keys>();
                for (int i = 0; i < RemapSlotCount; i++)
                {
                    Keys key = _remapKeys[i];
                    if (key == Keys.None) continue;
                    bool duplicate = !seen.Add(key);
                    bool ownedByOther = hotkeyList.TryGetOwner(key, out HotkeyOwner owner) && owner != HotkeyOwner.KeyRemap;
                    if (duplicate || ownedByOther)
                    {
                        MetroDialog.OK(T("Option.Macro.HotkeyExistsTitle"), T("Option.Macro.HotkeyAnyConflictMsg"));
                        bool prevUpdating = IsUpdating;
                        IsUpdating = true;
                        try
                        {
                            Toggle_KeyRemapping.Checked = false;
                        }
                        finally
                        {
                            IsUpdating = prevUpdating;
                        }
                        return;
                    }
                }

                Settings.IsKeyRemapped = true;
                for (int i = 0; i < RemapSlotCount; i++)
                {
                    Keys key = _remapKeys[i];
                    if (key != Keys.None)
                        hotkeyList.Register(key, KeyRemapping, RemapTargetNumPads[i], false, true, HotkeyOwner.KeyRemap);
                }
            }
            else
            {
                Settings.IsKeyRemapped = false;
                for (int i = 0; i < RemapSlotCount; i++)
                {
                    Keys key = _remapKeys[i];
                    if (key != Keys.None
                        && hotkeyList.TryGetOwner(key, out HotkeyOwner owner)
                        && owner == HotkeyOwner.KeyRemap)
                    {
                        hotkeyList.UnRegister(key);
                    }
                }
            }
        }

        private void KeyReMapDefault()
        {
            if (!_isRemapKeyInput) return;
            int slot = _targetRemapSlot;
            _targetRemapSlot = -1;
            _isRemapKeyInput = false;
            if (slot >= 0 && slot < RemapSlotCount)
            {
                _remapKeys[slot] = Keys.None;
                _remapStates[slot] = KeyBindState.Idle;
                SetSettingsKeyMap(slot, Keys.None);
                UpdateRemapSlotUI(slot);
            }
        }

        private bool isRemappedSmartkey(Keys key)
        {
            if (isSmartKey(key))
            {
                MetroDialog.OK(T("Option.Macro.HotkeyCrossTitle"), T("Option.Macro.HotkeyCrossMsg"));
                return true;
            }
            return false;
        }

        private void KeyReMapping_PreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
        {
            if (!_isRemapKeyInput) return;
            Keys hotkey = e.KeyCode;
            if (IsModifierKey(hotkey)) return;

            if (hotkeyList.IsRegistered(hotkey) || isKeyReMapped(hotkey) || AutoMouse.IsRegistered(hotkey))
            {
                MetroDialog.OK(T("Option.Macro.HotkeyExistsTitle"), T("Option.Macro.HotkeyAnyConflictMsg"));
                KeyReMapDefault();
                return;
            }

            int slot = _targetRemapSlot;
            _targetRemapSlot = -1;
            _isRemapKeyInput = false;
            if (slot < 0 || slot >= RemapSlotCount) return;

            GB_KeyReMap.Focus();
            _remapKeys[slot] = hotkey;
            _remapStates[slot] = KeyBindState.Assigned;
            SetSettingsKeyMap(slot, hotkey);
            UpdateRemapSlotUI(slot);
            if (Toggle_KeyRemapping.Checked)
                RegisterReMappedKey(hotkey, RemapTargetNumPads[slot]);
        }

        private void KeyReMap_Leave(object sender, EventArgs e)
        {
            KeyReMapDefault();
        }
        #endregion

        #region [    Text Macro Setting    ]
        private void SetChatSlotFont(int slotIndex, int type, bool state)
        {
            if (slotIndex < 0 || slotIndex >= _chatSlotButtons.Length) return;
            RadioButton button = _chatSlotButtons[slotIndex];
            switch (type)
            {
                case 0:
                    button.Font = state ? ChatSlotBoldFont : ChatSlotRegularFont;
                    break;
                case 1:
                    button.ForeColor = state ? Color.Red : SystemColors.ControlText;
                    break;
            }
        }

        private void UpdateChatMacroLocaleUI()
        {
            if (_isChatHotkeyInput)
            {
                Label_ChatHotkey.Text = GetHotkeyString(chatHotkeyList[CurrentChatIndex].Hotkey);
                BTN_SetChatHotkey.Text = "...";
                return;
            }

            bool hasHotkey = chatHotkeyList.IsKeyRegisted(CurrentChatIndex);
            Label_ChatHotkey.Text = GetHotkeyString(chatHotkeyList[CurrentChatIndex].Hotkey);
            BTN_SetChatHotkey.Text = hasHotkey ? T("Option.Macro.ClearHotkey") : T("Option.Macro.SetHotkey");
        }

        private void RB_Chat_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            RadioButton rb = sender as RadioButton;
            if (rb == null || !rb.Checked) return;

            int index = Array.IndexOf(_chatSlotButtons, rb);
            if (index < 0) return;

            _isChatHotkeyInput = false;
            CurrentChatIndex = index;

            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                TB_ChatMacro.Text = chatHotkeyList[CurrentChatIndex].ChatMessage;
                Toggle_ChatMacro.Checked = chatHotkeyList[CurrentChatIndex].IsRegisted;
                UpdateChatMacroLocaleUI();
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private void BTN_SetChatHotkey_Click(object sender, EventArgs e)
        {
            if (_isChatHotkeyInput)
            {
                _isChatHotkeyInput = false;
                UpdateChatMacroLocaleUI();
                return;
            }

            if (chatHotkeyList.IsKeyRegisted(CurrentChatIndex))
            {
                if (chatHotkeyList[CurrentChatIndex].IsRegisted)
                {
                    bool prevUpdating = IsUpdating;
                    IsUpdating = true;
                    try
                    {
                        Toggle_ChatMacro.Checked = false;
                        chatHotkeyList.UnRegister(CurrentChatIndex);
                        SetChatSlotFont(CurrentChatIndex, 1, false);
                    }
                    finally
                    {
                        IsUpdating = prevUpdating;
                    }
                }
                chatHotkeyList[CurrentChatIndex].Hotkey = Keys.None;
                SetChatSlotFont(CurrentChatIndex, 0, false);
                UpdateChatMacroLocaleUI();
                chatHotkeyList.Save();
                return;
            }

            _isChatHotkeyInput = true;
            UpdateChatMacroLocaleUI();
        }

        private void TB_ChatMacro_TextChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            chatHotkeyList[CurrentChatIndex].ChatMessage = TB_ChatMacro.Text;
            chatHotkeyList.Save();
        }

        private void BTN_SetChatHotkey_PreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
        {
            if (!_isChatHotkeyInput) return;
            Keys hotkey = e.KeyCode;
            if (IsModifierKey(hotkey)) return;

            if (hotkeyList.IsRegistered(hotkey) || isKeyReMapped(hotkey) || AutoMouse.IsRegistered(hotkey))
            {
                MetroDialog.OK(T("Option.Macro.HotkeyExistsTitle"), T("Option.Macro.HotkeyAnyConflictMsg"));
                _isChatHotkeyInput = false;
                chatHotkeyList[CurrentChatIndex].Hotkey = Keys.None;
                UpdateChatMacroLocaleUI();
                chatHotkeyList.Save();
                return;
            }

            _isChatHotkeyInput = false;
            GB_ChatMacro.Focus();
            chatHotkeyList[CurrentChatIndex].Hotkey = hotkey;
            SetChatSlotFont(CurrentChatIndex, 0, true);
            UpdateChatMacroLocaleUI();
            chatHotkeyList.Save();
        }

        private void BTN_SetChatHotkey_Leave(object sender, EventArgs e)
        {
            if (!_isChatHotkeyInput) return;
            _isChatHotkeyInput = false;
            UpdateChatMacroLocaleUI();
        }

        private void Toggle_ChatMacro_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            if (!chatHotkeyList.IsKeyRegisted(CurrentChatIndex))
            {
                MetroDialog.OK(T("Option.Macro.HotkeyNotSetTitle"), T("Option.Macro.HotkeyNotSetMsg"));
                RevertChatMacroToggle();
                return;
            }
            if (!Toggle_ChatMacro.Checked)
            {
                chatHotkeyList.UnRegister(CurrentChatIndex);
                SetChatSlotFont(CurrentChatIndex, 1, false);
                chatHotkeyList.Save();
                return;
            }
            if (hotkeyList.IsRegistered(chatHotkeyList[CurrentChatIndex].Hotkey))
            {
                MetroDialog.OK(T("Option.Macro.HotkeyExistsTitle"), T("Option.Macro.HotkeyAnyConflictMsg"));
                RevertChatMacroToggle();
                return;
            }
            if (!chatHotkeyList.Register(CurrentChatIndex))
            {
                MetroDialog.OK(T("Option.Macro.HotkeyExistsTitle"), T("Option.Macro.HotkeyAnyConflictMsg"));
                RevertChatMacroToggle();
                return;
            }
            SetChatSlotFont(CurrentChatIndex, 1, true);
            chatHotkeyList.Save();
        }

        private void RevertChatMacroToggle()
        {
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                Toggle_ChatMacro.Checked = false;
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }
        #endregion

        #region [    Auto Mouse Setting    ]
        private void UpdateAutoMouseUI()
        {
            bool capLeft = _isAutoMouseInput && _targetMouse == SelectedAutoMouseType.Left;
            bool capRight = _isAutoMouseInput && _targetMouse == SelectedAutoMouseType.Right;
            bool capOff = _isAutoMouseInput && _targetMouse == SelectedAutoMouseType.Off;

            BTN_AutoLeftMouseOn.Text = capLeft
                ? "..."
                : (AutoMouse.LeftStartKey == Keys.None ? T("Option.Macro.LeftClick") : T("Option.Macro.ClearKey"));
            BTN_AutoRightMouseOn.Text = capRight
                ? "..."
                : (AutoMouse.RightStartKey == Keys.None ? T("Option.Macro.RightClick") : T("Option.Macro.ClearKey"));
            BTN_AutoMouseOff.Text = capOff
                ? "..."
                : (AutoMouse.EndKey == Keys.None ? T("Option.Macro.EndKey") : T("Option.Macro.ClearKey"));

            Label_AutoLeftMouseOn.Text = GetHotkeyString(AutoMouse.LeftStartKey);
            Label_AutoRightMouseOn.Text = GetHotkeyString(AutoMouse.RightStartKey);
            Label_AutoMouseOff.Text = GetHotkeyString(AutoMouse.EndKey);
            Label_AutoMouseDelay.Text = $"{AutoMouse.Interval} ms";
        }

        private void Toggle_AutoMouse_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            if ((AutoMouse.LeftStartKey != Keys.None || AutoMouse.RightStartKey != Keys.None)
                && AutoMouse.EndKey != Keys.None)
            {
                AutoMouse.Enabled = Toggle_AutoMouse.Checked;
                return;
            }
            MetroDialog.OK(T("Option.Macro.HotkeyNotSetTitle"), T("Option.Macro.HotkeyAtLeastOneMsg"));
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                Toggle_AutoMouse.Checked = false;
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private void SetAutoMouseDisabled()
        {
            AutoMouse.Enabled = false;
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                Toggle_AutoMouse.Checked = false;
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }

        private void BTN_AutoLeftMouseOn_Click(object sender, EventArgs e)
        {
            bool wasCapturing = _isAutoMouseInput && _targetMouse == SelectedAutoMouseType.Left;
            if (AutoMouse.Enabled && AutoMouse.RightStartKey == Keys.None)
                SetAutoMouseDisabled();

            if (wasCapturing || _isAutoMouseInput || AutoMouse.LeftStartKey != Keys.None)
            {
                _isAutoMouseInput = false;
                _targetMouse = SelectedAutoMouseType.None;
                if (!wasCapturing)
                    AutoMouse.LeftStartKey = Keys.None;
                UpdateAutoMouseUI();
                return;
            }
            _targetMouse = SelectedAutoMouseType.Left;
            _isAutoMouseInput = true;
            UpdateAutoMouseUI();
        }

        private void BTN_AutoRightMouseOn_Click(object sender, EventArgs e)
        {
            bool wasCapturing = _isAutoMouseInput && _targetMouse == SelectedAutoMouseType.Right;
            if (AutoMouse.Enabled && AutoMouse.LeftStartKey == Keys.None)
                SetAutoMouseDisabled();

            if (wasCapturing || _isAutoMouseInput || AutoMouse.RightStartKey != Keys.None)
            {
                _isAutoMouseInput = false;
                _targetMouse = SelectedAutoMouseType.None;
                if (!wasCapturing)
                    AutoMouse.RightStartKey = Keys.None;
                UpdateAutoMouseUI();
                return;
            }
            _targetMouse = SelectedAutoMouseType.Right;
            _isAutoMouseInput = true;
            UpdateAutoMouseUI();
        }

        private void BTN_AutoMouseOff_Click(object sender, EventArgs e)
        {
            bool wasCapturing = _isAutoMouseInput && _targetMouse == SelectedAutoMouseType.Off;
            if (AutoMouse.Enabled)
                SetAutoMouseDisabled();

            if (wasCapturing || _isAutoMouseInput || AutoMouse.EndKey != Keys.None)
            {
                _isAutoMouseInput = false;
                _targetMouse = SelectedAutoMouseType.None;
                if (!wasCapturing)
                    AutoMouse.EndKey = Keys.None;
                UpdateAutoMouseUI();
                return;
            }
            _targetMouse = SelectedAutoMouseType.Off;
            _isAutoMouseInput = true;
            UpdateAutoMouseUI();
        }

        private void TrB_AutoMouseDelay_ValueChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Label_AutoMouseDelay.Text = $"{TrB_AutoMouseDelay.Value} ms";
            AutoMouse.Interval = TrB_AutoMouseDelay.Value;
        }

        private void AutoMouse_PreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
        {
            if (!_isAutoMouseInput) return;
            Keys hotkey = e.KeyCode;
            if (IsModifierKey(hotkey)) return;

            SelectedAutoMouseType target = _targetMouse;
            _isAutoMouseInput = false;
            _targetMouse = SelectedAutoMouseType.None;

            if (hotkeyList.IsRegistered(hotkey) || isKeyReMapped(hotkey) || AutoMouse.IsRegistered(hotkey))
            {
                MetroDialog.OK(T("Option.Macro.HotkeyExistsTitle"), T("Option.Macro.HotkeyAnyConflictMsg"));
                switch (target)
                {
                    case SelectedAutoMouseType.Off: AutoMouse.EndKey = Keys.None; break;
                    case SelectedAutoMouseType.Left: AutoMouse.LeftStartKey = Keys.None; break;
                    case SelectedAutoMouseType.Right: AutoMouse.RightStartKey = Keys.None; break;
                }
            }
            else
            {
                GB_AutoMouse.Focus();
                switch (target)
                {
                    case SelectedAutoMouseType.Off: AutoMouse.EndKey = hotkey; break;
                    case SelectedAutoMouseType.Left: AutoMouse.LeftStartKey = hotkey; break;
                    case SelectedAutoMouseType.Right: AutoMouse.RightStartKey = hotkey; break;
                }
            }
            UpdateAutoMouseUI();
        }

        private void BTN_AutoMouse_Leave(object sender, EventArgs e)
        {
            if (!_isAutoMouseInput) return;
            _isAutoMouseInput = false;
            _targetMouse = SelectedAutoMouseType.None;
            UpdateAutoMouseUI();
        }
        #endregion
        #endregion

        #region [    BanList Tab Setting    ]
        private void Banlistload()
        {
            List<BanlistModel> list = SaveBanlistUsers.Load();
            if (list == null)
                return;

            banlistview.BeginUpdate();
            try
            {
                banlistview.Items.Clear();
                foreach (BanlistModel banlistModel in list)
                {
                    string[] row = { banlistModel.ID, banlistModel.IP, banlistModel.Reason };
                    ListViewItem newitem = new ListViewItem(row) { Tag = banlistModel };
                    banlistview.Items.Add(newitem);
                }
            }
            finally
            {
                banlistview.EndUpdate();
            }
            Memory.BanList.ReplaceAll(list);
        }

        private void AddSave(BanlistModel data)
        {
            List<BanlistModel> list = new List<BanlistModel>(banlistview.Items.Count + 1);
            foreach (ListViewItem listViewItem in banlistview.Items)
                list.Add((BanlistModel)listViewItem.Tag);
            list.Add(data);
            SaveBanlistUsers.Save(list);
            Banlistload();
        }

        private void DelSave(BanlistModel data)
        {
            List<BanlistModel> list = new List<BanlistModel>(banlistview.Items.Count);
            foreach (ListViewItem listViewItem in banlistview.Items)
                list.Add((BanlistModel)listViewItem.Tag);
            list.Remove(data);
            SaveBanlistUsers.Save(list);
            Banlistload();
        }

        private void button1_Click(object sender, EventArgs e)
        {
            BanlistModel banlistModel = new BanlistModel
            {
                ID = IdTextBox.Text,
                IP = IPTextBox.Text,
                Reason = ReasonTextBox.Text
            };
            IdTextBox.Text = string.Empty;
            IPTextBox.Text = string.Empty;
            ReasonTextBox.Text = string.Empty;
            AddSave(banlistModel);
        }

        private void button2_Click(object sender, EventArgs e)
        {
            if (banlistview.SelectedItems.Count <= 0) return;
            DelSave((BanlistModel)banlistview.SelectedItems[0].Tag);
        }
        #endregion

        #region [    Command Tab Setting    ]
        private void CommandListBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            RenderSelectedCommandDoc();
        }

        private void RenderSelectedCommandDoc()
        {
            CommandDocItem item = CommandListBox.SelectedItem as CommandDocItem;
            if (item == null)
            {
                Label_CommandTitle.Text = string.Empty;
                Label_CommandEN.Text = string.Empty;
                Label_CommandKR.Text = string.Empty;
                Label_ParameterValue.Text = string.Empty;
                TB_CommandDescription.Text = string.Empty;
                return;
            }

            Label_CommandTitle.Text = T($"Option.Cmd.{item.ResourceIndex}.Title");
            Label_CommandEN.Text = item.Id;
            Label_CommandKR.Text = item.AliasKr;
            Label_ParameterValue.Text = item.FormatParameter();
            TB_CommandDescription.Text = T($"Option.Cmd.{item.ResourceIndex}.Desc");
        }

        private async void BTN_HotKeyDebug_Click(object sender, EventArgs e)
        {
            KeyboardHooker.HookEnd();
            await Task.Delay(1);
            if (IsDisposed) return;
            KeyboardHooker.HookStart();
            MetroDialog.OK(T("Option.Cmd.DebugDoneTitle"), T("Option.Cmd.DebugDoneMsg"));
        }

        private void Toggle_AutoFrequency_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.IsAutoFrequency = Toggle_AutoFrequency.Checked;
            Number_ChatFrequency.Enabled = BTN_DetectFrequency.Enabled = !Toggle_AutoFrequency.Checked;
        }

        private void Number_ChatFrequency_ValueChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            Settings.ChatFrequency = Convert.ToInt32(Number_ChatFrequency.Value) - 1;
        }

        private async void BTN_DetectFrequency_Click(object sender, EventArgs e)
        {
            await Memory.Message.DetectChatFrequency();
            if (IsDisposed) return;
            bool prevUpdating = IsUpdating;
            IsUpdating = true;
            try
            {
                Number_ChatFrequency.Value = ClampNumeric(Number_ChatFrequency, Settings.ChatFrequency + 1);
            }
            finally
            {
                IsUpdating = prevUpdating;
            }
        }
        #endregion

        #region [    Help Tab Setting    ]
        private void RB_Help_CheckedChanged(object sender, EventArgs e)
        {
            RadioButton rb = sender as RadioButton;
            if (rb == null || !rb.Checked) return;
            RenderActiveHelpText();
        }

        private void RenderActiveHelpText()
        {
            for (int i = 0; i < _helpButtons.Length; i++)
            {
                if (_helpButtons[i].Checked)
                {
                    TB_Help.Text = T($"Option.Help.{i + 1}.Text");
                    return;
                }
            }
        }
        #endregion

        #region [    Language Tab Setting    ]
        private void RB_Lang_CheckedChanged(object sender, EventArgs e)
        {
            if (IsUpdating) return;
            RadioButton rb = sender as RadioButton;
            if (rb == null || !rb.Checked) return;

            string code;
            if (rb == RB_Lang_zhCN) code = "zh-CN";
            else if (rb == RB_Lang_koKR) code = "ko-KR";
            else code = "zh-TW";

            Locale.SetLocale(code, persist: true);
        }

        private void BTN_LangAuto_Click(object sender, EventArgs e)
        {
            Settings.Language = string.Empty;
            Locale.SetLocale(Locale.DetectSystemLocale(), persist: false);
        }
        #endregion

        private void Label_AutoLeftMouseOn_Click(object sender, EventArgs e)
        {
        }
    }
}
