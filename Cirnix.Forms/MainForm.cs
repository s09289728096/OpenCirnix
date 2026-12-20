using Cirnix.Global;
using Cirnix.Global.Localization;
using Cirnix.Memory;

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

using static Cirnix.Global.Globals;

namespace Cirnix.Forms
{
    internal partial class MainForm : DraggableLabelForm, ILocalizable
    {
        private sealed class HeroCategoryItem
        {
            public readonly string PhysicalName;
            public readonly string DisplayName;

            public HeroCategoryItem(string physicalName, bool disambiguateDefault)
            {
                PhysicalName = physicalName ?? string.Empty;
                string localized = SaveCategoryResolver.GetDisplayName(PhysicalName);
                DisplayName = (disambiguateDefault && SaveCategoryResolver.IsDefaultCategoryName(PhysicalName))
                    ? $"{localized} ({PhysicalName})"
                    : localized;
            }

            public override string ToString() => DisplayName;
        }

        internal Action TrayCheck;
        internal Action optionForm;
        internal Action infoForm;
        internal Action<string[]> roomListForm;
        internal Action additonalToolForm;
        internal Action selectProcess;

        private bool isUpdating;
        private bool _localeSubscribed;

        internal MainForm()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;

            Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);
            ImageBox.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            ImageBox.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            ImageBox.MouseUp += new MouseEventHandler(Label_Title_MouseUp);

            SubscribeLocale();
            ApplyLocale();
        }

        private void SubscribeLocale()
        {
            if (!_localeSubscribed)
            {
                Locale.LanguageChanged += OnLanguageChanged;
                _localeSubscribed = true;
            }
        }

        private void CleanupLocaleSubscription()
        {
            if (_localeSubscribed)
            {
                Locale.LanguageChanged -= OnLanguageChanged;
                _localeSubscribed = false;
            }
        }

        private void OnLanguageChanged()
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                if (IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke(new Action(ApplyLocale));
                    }
                    catch (ObjectDisposedException) { }
                    catch (InvalidOperationException) { }
                }
                return;
            }
            ApplyLocale();
        }

        public void ApplyLocale()
        {
            if (IsDisposed || Disposing) return;

            Label_Title.Text = Text = $"{Global.Theme.Title} {AppVersion.Current.ToTitleVersionString()}";
            groupBox1.Text = Locale.T("Main.GroupSaveCategory");
            Label_Command.Text = Locale.T("Main.LabelCommand");
            BTN_Option.Text = Locale.T("Main.BtnOption");
            BTN_RoomList.Text = Locale.T("Main.BtnRoomList");
            BTN_Info.Text = Locale.T("Main.BtnInfo");
            BTN_Analyzer.Text = Locale.T("Main.BtnAnalyzer");
            BTN_AdditionalTool.Text = Locale.T("Main.BtnAdditionalTool");
            BTN_LaunchWC3.Text = Locale.T("Main.BtnLaunchWC3");

            if (IsHandleCreated && Category != null && !string.IsNullOrEmpty(Category[0]))
            {
                bool prevUpdating = isUpdating;
                isUpdating = true;
                try
                {
                    PopulateHeroCategories(GetCurrentPath(0), Category[1], moveLooseFiles: false);
                }
                finally
                {
                    isUpdating = prevUpdating;
                }
            }
        }

        private void BTN_Option_Click(object sender, EventArgs e)
        {
            optionForm?.Invoke();
        }

        private void BTN_Info_Click(object sender, EventArgs e)
        {
            infoForm?.Invoke();
        }

        private void BTN_RoomList_Click(object sender, EventArgs e)
        {
            roomListForm?.Invoke(null);
        }

        private void BTN_AdditionalTool_Click(object sender, EventArgs e)
        {
            additonalToolForm?.Invoke();
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            CleanupLocaleSubscription();
            ProgramShutDown?.Invoke();
        }

        public async void InvokedListUpdate(int depth = 0)
        {
            await Task.Delay(100);
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action<int>(ListUpdate), depth);
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        public void ListUpdate(int depth = 0)
        {
            if (IsDisposed || Disposing) return;

            isUpdating = true;
            try
            {
                PopulateMapTypes();

                if (string.IsNullOrEmpty(Category[0]))
                {
                    Box_HeroType.Items.Clear();
                    Box_SaveText.Items.Clear();
                    Box_HeroType.Enabled = false;
                    Box_SaveText.Enabled = false;
                    return;
                }

                Box_HeroType.Enabled = true;
                Box_SaveText.Enabled = true;

                if (depth > 0)
                {
                    string mapRootDir = GetCurrentPath(0);
                    PopulateHeroCategories(mapRootDir, Category[1], moveLooseFiles: true);
                }

                if (depth > 1)
                {
                    PopulateSaveFiles();
                }
            }
            finally
            {
                isUpdating = false;
            }
        }

        private void PopulateMapTypes()
        {
            Box_MapType.BeginUpdate();
            try
            {
                Box_MapType.Items.Clear();
                foreach (SavePath item in saveFilePath)
                {
                    string label = string.IsNullOrEmpty(item.nameKR) ? item.nameEN : item.nameKR;
                    Box_MapType.Items.Add(label ?? string.Empty);
                }
                Box_MapType.Text = saveFilePath.ConvertName(Category[0]) ?? string.Empty;
            }
            finally
            {
                Box_MapType.EndUpdate();
            }
        }

        private void PopulateHeroCategories(string mapRootDir, string preferredPhysicalCategory, bool moveLooseFiles)
        {
            string resolvedDefault = SaveCategoryResolver.ResolveDefaultPhysicalCategory(mapRootDir, preferredPhysicalCategory);

            if (moveLooseFiles && !string.IsNullOrEmpty(mapRootDir))
            {
                MoveLooseSaveFiles(mapRootDir, resolvedDefault);
            }

            string[] dirs = !string.IsNullOrEmpty(mapRootDir)
                ? (GetDirectoryList(mapRootDir) ?? Array.Empty<string>())
                : Array.Empty<string>();

            bool hasChinese = false;
            bool hasKorean = false;
            for (int i = 0; i < dirs.Length; i++)
            {
                if (string.Equals(dirs[i], SaveCategoryResolver.DefaultChineseCategory, StringComparison.Ordinal))
                    hasChinese = true;
                else if (string.Equals(dirs[i], SaveCategoryResolver.DefaultKoreanCategory, StringComparison.Ordinal))
                    hasKorean = true;
            }
            bool disambiguateDefault = hasChinese && hasKorean;

            List<HeroCategoryItem> items = new List<HeroCategoryItem>(dirs.Length);
            int selectedIndex = -1;
            int defaultIndex = -1;

            for (int i = 0; i < dirs.Length; i++)
            {
                string dirName = dirs[i];
                if (string.IsNullOrEmpty(dirName)) continue;

                HeroCategoryItem item = new HeroCategoryItem(dirName, disambiguateDefault);
                int idx = items.Count;
                items.Add(item);

                if (!string.IsNullOrEmpty(preferredPhysicalCategory)
                    && string.Equals(dirName, preferredPhysicalCategory, StringComparison.Ordinal))
                {
                    selectedIndex = idx;
                }
                if (string.Equals(dirName, resolvedDefault, StringComparison.Ordinal))
                {
                    defaultIndex = idx;
                }
            }

            Box_HeroType.BeginUpdate();
            try
            {
                Box_HeroType.Items.Clear();
                if (items.Count > 0)
                    Box_HeroType.Items.AddRange(items.ToArray());

                if (selectedIndex >= 0)
                {
                    Box_HeroType.SelectedIndex = selectedIndex;
                    Category[1] = items[selectedIndex].PhysicalName;
                }
                else if (defaultIndex >= 0)
                {
                    Box_HeroType.SelectedIndex = defaultIndex;
                    Category[1] = items[defaultIndex].PhysicalName;
                }
                else if (!string.IsNullOrEmpty(resolvedDefault))
                {
                    Category[1] = resolvedDefault;
                    Box_HeroType.Text = SaveCategoryResolver.GetDisplayName(resolvedDefault);
                }
                else
                {
                    Category[1] = string.Empty;
                    Box_HeroType.Text = string.Empty;
                }
            }
            finally
            {
                Box_HeroType.EndUpdate();
            }
        }

        private static void MoveLooseSaveFiles(string mapRootDir, string defaultCategory)
        {
            if (string.IsNullOrEmpty(mapRootDir) || string.IsNullOrEmpty(defaultCategory))
                return;

            try
            {
                if (!Directory.Exists(mapRootDir))
                    return;

                string defaultDir = Path.Combine(mapRootDir, defaultCategory);
                if (!Directory.Exists(defaultDir))
                    Directory.CreateDirectory(defaultDir);

                DirectoryInfo dirInfo = new DirectoryInfo(mapRootDir);
                foreach (FileInfo item in dirInfo.EnumerateFiles())
                {
                    if (!string.Equals(item.Extension, ".txt", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string baseName = Path.GetFileNameWithoutExtension(item.Name);
                    string targetPath = Path.Combine(defaultDir, item.Name);

                    if (!File.Exists(targetPath))
                    {
                        try
                        {
                            item.MoveTo(targetPath);
                            continue;
                        }
                        catch (IOException)
                        {
                            // Fall through to suffixed filename check.
                        }
                    }

                    for (int i = 1; i < 10000; i++)
                    {
                        string candidate = Path.Combine(defaultDir, $"{baseName}~{i}.txt");
                        if (File.Exists(candidate))
                            continue;
                        try
                        {
                            item.MoveTo(candidate);
                        }
                        catch (IOException ex)
                        {
                            LogManager.Write($"Failed to move loose save '{item.FullName}': {ex.Message}");
                        }
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.Write($"MoveLooseSaveFiles error for '{mapRootDir}': {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void PopulateSaveFiles()
        {
            string heroDir = GetCurrentPath(1);
            string[] files = !string.IsNullOrEmpty(heroDir)
                ? (GetFileList(heroDir) ?? Array.Empty<string>())
                : Array.Empty<string>();

            Box_SaveText.BeginUpdate();
            try
            {
                Box_SaveText.Items.Clear();
                if (files.Length > 0)
                    Box_SaveText.Items.AddRange(files);

                string latest = !string.IsNullOrEmpty(heroDir) ? GetLastest(heroDir) : null;
                string latestName = !string.IsNullOrEmpty(latest) ? Path.GetFileName(latest) : string.Empty;
                Box_SaveText.Text = Category[2] = latestName;
            }
            finally
            {
                Box_SaveText.EndUpdate();
            }
        }

        private string GetSelectedHeroPhysicalName()
        {
            if (Box_HeroType.SelectedItem is HeroCategoryItem item)
                return item.PhysicalName;
            return Category != null && Category.Length > 1 ? (Category[1] ?? string.Empty) : string.Empty;
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            isUpdating = true;
            try
            {
                PopulateMapTypes();

                if (string.IsNullOrEmpty(Category[0]))
                {
                    Box_HeroType.Items.Clear();
                    Box_SaveText.Items.Clear();
                    Box_HeroType.Enabled = false;
                    Box_SaveText.Enabled = false;
                }
                else
                {
                    Box_HeroType.Enabled = true;
                    Box_SaveText.Enabled = true;

                    string mapRootDir = GetCurrentPath(0);
                    if (!string.IsNullOrEmpty(mapRootDir))
                    {
                        PopulateHeroCategories(mapRootDir, Category[1], moveLooseFiles: true);
                        PopulateSaveFiles();
                    }
                }

                CommandPreset = Settings.SelectedCommand;
            }
            finally
            {
                isUpdating = false;
            }
        }

        private void MainForm_Update(object sender, EventArgs e)
        {
            if (isUpdating || IsDisposed || Disposing) return;
            ListUpdate(0);
        }

        private void Box_MapType_TextChanged(object sender, EventArgs e)
        {
            if (isUpdating) return;

            isUpdating = true;
            try
            {
                Category[0] = saveFilePath.ConvertName(Box_MapType.Text, true);
                Box_HeroType.Items.Clear();
                Box_SaveText.Items.Clear();

                if (string.IsNullOrEmpty(Category[0]))
                {
                    Box_HeroType.Enabled = false;
                    Box_SaveText.Enabled = false;
                    Settings.MapType = string.Empty;
                    return;
                }

                Box_HeroType.Enabled = true;
                Box_SaveText.Enabled = true;

                string preferredDefault = SaveCategoryResolver.IsDefaultCategoryName(Category[1]) ? Category[1] : null;
                PopulateHeroCategories(GetCurrentPath(0), preferredDefault, moveLooseFiles: true);
                PopulateSaveFiles();
                Settings.MapType = Category[0] ?? string.Empty;
                Settings.HeroType = Category[1] ?? string.Empty;
            }
            finally
            {
                isUpdating = false;
            }
        }

        private void Box_HeroType_TextChanged(object sender, EventArgs e)
        {
            if (isUpdating) return;

            isUpdating = true;
            try
            {
                Category[1] = GetSelectedHeroPhysicalName();
                PopulateSaveFiles();
                Settings.MapType = Category[0] ?? string.Empty;
                Settings.HeroType = Category[1] ?? string.Empty;
            }
            finally
            {
                isUpdating = false;
            }
        }

        private void Box_SaveText_TextChanged(object sender, EventArgs e)
        {
            if (isUpdating) return;

            Category[2] = Box_SaveText.Text;
            Settings.MapType = Category[0] ?? string.Empty;
            Settings.HeroType = Category[1] ?? string.Empty;
        }

        private int CommandPreset
        {
            get
            {
                if (RB_Preset1.Checked) return 1;
                if (RB_Preset2.Checked) return 2;
                if (RB_Preset3.Checked) return 3;
                return 0;
            }
            set
            {
                switch (value)
                {
                    case 1:
                        RB_Preset1.Checked = true;
                        RB_Preset2.Checked = false;
                        RB_Preset3.Checked = false;
                        break;
                    case 2:
                        RB_Preset2.Checked = true;
                        RB_Preset1.Checked = false;
                        RB_Preset3.Checked = false;
                        break;
                    case 3:
                        RB_Preset3.Checked = true;
                        RB_Preset1.Checked = false;
                        RB_Preset2.Checked = false;
                        break;
                }
            }
        }

        private void RB_Preset_CheckedChanged(object sender, EventArgs e)
        {
            if (isUpdating) return;
            Settings.SelectedCommand = CommandPreset;
        }

        private async void BTN_LaunchWC3_Click(object sender, EventArgs e)
        {
            string lastInstallPath = Settings.InstallPath;
            if (string.IsNullOrWhiteSpace(lastInstallPath) || !File.Exists(Path.Combine(lastInstallPath, "JNLoader.exe")))
            {
                using (OpenFileDialog fDialog = new OpenFileDialog
                {
                    Title = Locale.T("Main.SelectExeTitle"),
                    Filter = Locale.T("Main.SelectExeFilter")
                })
                {
                    if (fDialog.ShowDialog(this) != DialogResult.OK) return;
                    lastInstallPath = Path.GetDirectoryName(fDialog.FileName);
                    Settings.InstallPath = lastInstallPath ?? string.Empty;
                }

                MixDeployStatus mixStatus = MixtapeDeployer.EnsureMixInstalled(lastInstallPath);
                if (mixStatus == MixDeployStatus.CustomSkipped)
                {
                    MetroDialog.OK(Locale.T("Mix.CustomSkippedTitle"), Locale.T("Mix.CustomSkippedMsg"));
                }
                else if (mixStatus == MixDeployStatus.Upgraded)
                {
                    MetroDialog.OK(Locale.T("Mix.UpgradedTitle"), Locale.T("Mix.UpgradedMsg"));
                }
            }

            if (Memory.Component.Warcraft3Info.Process != null)
            {
                if (MetroDialog.YesNo(Locale.T("Main.RunningDetectedTitle"), Locale.T("Main.RunningDetectedMsg")))
                {
                    if (!Memory.Component.Warcraft3Info.Close())
                    {
                        MetroDialog.OK(Locale.T("Main.AccessErrorTitle"), Locale.T("Main.KillFailMsg"));
                        return;
                    }
                }
                else
                {
                    return;
                }
            }

            int windowMode = MetroDialog.Select(
                Locale.T("Main.WindowModeTitle"),
                Locale.T("Main.WindowModeWindowed"),
                Locale.T("Main.WindowModeBorderless"),
                Locale.T("Main.WindowModeFullscreen"));
            if (windowMode < 0) return;

            await GameModule.StartWarcraft3(lastInstallPath, windowMode);
        }

        private void MainForm_Resize(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Maximized)
            {
                Hide();
                CleanupLocaleSubscription();
                Globals.ListUpdate = i => { };
                TrayCheck?.Invoke();
                FormClosing -= MainForm_FormClosing;
                Close();
                Dispose();
            }
        }

        private void BTN_Analyzer_Click(object sender, EventArgs e)
        {
            selectProcess?.Invoke();
        }
    }
}
