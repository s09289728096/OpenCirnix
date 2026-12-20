using Cirnix.Forms.ServerStatus;
using Cirnix.Forms.Update;
using Cirnix.Global;
using Cirnix.Global.Localization;
using Cirnix.Global.ServerStatus;
using Cirnix.KeyHook;
using Cirnix.Worker;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

using static Cirnix.Global.Globals;
using static Cirnix.Global.NativeMethods;

namespace Cirnix.Forms
{
    public partial class TrayIcon : Form, ILocalizable
    {
        private MainForm main;
        private OptionForm option;
        private InfoForm info;
        private SelectProcess sepro;
        private ChannelChatForm channel;
        private RoomListForm room;
        private AdditionalToolForm tool;
        //private HistoryForm history;
        private LicenceForm licenceForm;

        private bool _localeSubscribed;
        private bool _isShuttingDown;

        public TrayIcon()
        {
            InitializeComponent();

            bool isUpdatedFlag = false;
            try
            {
                string legacyUpdateTmp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update.tmp");
                if (File.Exists(legacyUpdateTmp))
                {
                    File.Delete(legacyUpdateTmp);
                    isUpdatedFlag = true;
                }
            }
            catch
            {
                // Ignore cleanup failure for legacy update marker.
            }

            InitGlobal(isUpdatedFlag);
            MainTrayIcon.Icon = Icon = Global.Properties.Resources.CirnixIcon;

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

            OpenWindow.Text = Locale.T("Tray.OpenWindow");
            OpenRoomList.Text = Locale.T("Tray.OpenRoomList");
            OpenAnalyzer.Text = Locale.T("Tray.OpenAnalyzer");
            OpenAdditionalTool.Text = Locale.T("Tray.OpenAdditionalTool");
            OpenOption.Text = Locale.T("Tray.OpenOption");
            Information.Text = Locale.T("Tray.Information");
            ShutDown.Text = Locale.T("Tray.ShutDown");

            string tooltip = $"{Theme.Title} {AppVersion.Current.ToDisplayString()}";
            MainTrayIcon.Text = tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;
        }

        private void TrayIcon_Shown(object o, EventArgs e)
        {
            try
            {
                Hide();
                GlobalHandle = Handle;
                Globals.ProgramShutDown = ProgramShutDown;

                // Must initialize clipboard owner HWND and UI SynchronizationContext before Init()/HookStart().
                ClipboardConverter.InitializeOwner(Handle);
                KeyboardHooker.InitializeUiContext(SynchronizationContext.Current);

                InitFunction.Init();
                KeyboardHooker.HookStart();
                if (Settings.IsFixClipboard)
                    ClipboardConverter.FixStart();

                MainWorker.RunWorkers();
                commandList.Register("rl", "기", args =>
                {
                    if (IsDisposed || Disposing || !IsHandleCreated) return;
                    try
                    {
                        BeginInvoke(new Action<string[]>(InitRoomListForm), new object[] { args });
                    }
                    catch (ObjectDisposedException) { }
                    catch (InvalidOperationException) { }
                });

                channel = new ChannelChatForm();
                InitBanList();
                channel.ChatTimer.Enabled = Settings.IsChannelChatDetect;
                InitMainForm();

                string conflictMsg = InitFunction.ConsumePendingHotkeyConflictMessage();
                if (!string.IsNullOrEmpty(conflictMsg))
                {
                    MetroDialog.OK(Locale.T("Option.Macro.HotkeyExistsTitle"), conflictMsg);
                }

                CheckLatestVersionAsync();
                DebugWarcraftOutput();
            }
            catch (Exception ex)
            {
                ExceptionSender.ExceptionSendAsync(ex, true);
                MessageBox.Show(
                    this,
                    Locale.T("Tray.LoadSettingsFailMsg"),
                    Locale.T("Tray.LoadSettingsFailTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Exclamation,
                    MessageBoxDefaultButton.Button1);
                Application.ExitThread();
                Environment.Exit(0);
            }
        }

        #region [    Initialize Form    ]
        private void TrayCheck()
        {
            MainTrayIcon.BalloonTipTitle = $"{Theme.Title} {AppVersion.Current.ToDisplayString()}";
            MainTrayIcon.BalloonTipText = Locale.T("Tray.BalloonText");
            MainTrayIcon.ShowBalloonTip(5000);
        }

        [Conditional("DEBUG")]
        public async void DebugWarcraftOutput()
        {
            await Task.Delay(3000);
            Memory.Message.SendMsg(true, $"Debug Mode On, Version: {AppVersion.Current.ToDisplayString()}");
        }

        private void InitBanList()
        {
            List<BanlistModel> list = Memory.SaveBanlistUsers.Load();
            if (list != null)
            {
                foreach (BanlistModel banlistModel in list)
                {
                    if (banlistModel != null)
                        Memory.BanList.Add(banlistModel);
                }
            }
        }

        private void InitMainForm()
        {
            if (main != null && !main.IsDisposed)
            {
                main.Activate();
                return;
            }
            main = new MainForm
            {
                optionForm = InitOptionForm,
                infoForm = InitInfoForm,
                roomListForm = InitRoomListForm,
                additonalToolForm = InitAdditionalToolForm,
                TrayCheck = TrayCheck,
                selectProcess = SelectProcessForm
            };

            ListUpdate = main.InvokedListUpdate;
            main.Show();
            main.Activate();
        }

        private void SelectProcessForm()
        {
            if (sepro != null && !sepro.IsDisposed)
            {
                sepro.Activate();
                return;
            }
            sepro = new SelectProcess();
            sepro.Show();
            sepro.Activate();
        }

        private void InitOptionForm()
        {
            if (option != null && !option.IsDisposed)
            {
                option.Activate();
                return;
            }
            try
            {
                option = new OptionForm();
            }
            catch (Exception ex)
            {
                ExceptionSender.ExceptionSendAsync(ex, true);
                MessageBox.Show(
                    this,
                    Locale.T("Tray.LoadSettingsFailMsg"),
                    Locale.T("Tray.LoadSettingsFailTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Exclamation,
                    MessageBoxDefaultButton.Button1);
                Application.ExitThread();
                Environment.Exit(0);
                return;
            }
            option.ChannelChatState = b =>
            {
                if (channel != null && !channel.IsDisposed)
                    channel.ChatTimer.Enabled = b;
            };
            option.Show();
            option.Activate();
        }

        private void InitInfoForm()
        {
            if (info != null && !info.IsDisposed)
            {
                info.Activate();
                return;
            }
            info = new InfoForm
            {
                historyForm = InitHistoryForm,
                licenceForm = LicenceForm,
                beforeExitCleanup = PerformCleanUpdateShutdown
            };
            info.Show();
            info.Activate();
        }

        private void LicenceForm()
        {
            if (licenceForm != null && !licenceForm.IsDisposed)
            {
                licenceForm.Activate();
                return;
            }
            licenceForm = new LicenceForm();
            licenceForm.Show();
            licenceForm.Activate();
        }

        private void InitRoomListForm(string[] args)
        {
            string value = null;
            if (args != null)
            {
                StringBuilder arg = new StringBuilder();
                for (int i = 1; i < args.Length; i++)
                {
                    arg.Append(args[i]);
                    if (i + 1 != args.Length) arg.Append(' ');
                }
                value = arg.ToString();
            }

            if (room != null && !room.IsDisposed)
            {
                if (args != null)
                    room.ApplySearchFilter(value);
                room.Activate();
                return;
            }
            room = new RoomListForm(value);
            room.Show();
            room.Activate();
        }

        private void InitAdditionalToolForm()
        {
            if (tool != null && !tool.IsDisposed)
            {
                tool.Activate();
                return;
            }
            tool = new AdditionalToolForm();
            tool.Show();
            tool.Activate();
        }

        private void InitHistoryForm()
        {
            if (string.IsNullOrEmpty(ReleaseChecker.HistoryURL)) return;
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = ReleaseChecker.HistoryURL,
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore browser launch failures.
            }

            //if (!(history == null
            // || history.IsDisposed))
            //{
            //    history.Activate();
            //    return;
            //}
            //history = new HistoryForm(ReleaseChecker.HistoryURL);
            //history.Show();
            //history.Activate();
        }
        #endregion

        #region [    Check Latest Version    ]
        private async void CheckLatestVersionAsync()
        {
            try
            {
                ReleaseCheckResult result = await ReleaseChecker.CheckAsync();
                if (IsDisposed || Disposing || _isShuttingDown) return;

                if (result == null || result.Status != ReleaseCheckStatus.Success)
                {
                    isOnline = false;
                    return;
                }

                isOnline = true;
                if (isUpdated)
                    InitHistoryForm();

                Release target = Settings.BetaUser
                    ? (result.Latest ?? result.Recommended)
                    : result.Recommended;

                if (target == null || target.ParsedVersion == null || target.ParsedVersion <= AppVersion.Current)
                    return;

                string message = Locale.T(
                    "Tray.UpdateRequiredMsg",
                    AppVersion.Current.ToDisplayString(),
                    target.ParsedVersion.ToDisplayString());

                if (MetroDialog.YesNo(Locale.T("Tray.UpdateRequiredTitle"), message))
                {
                    // Preserve existing UI forms and tray icon until UpdateForm finishes download & SHA-256 verification.
                    using (UpdateForm updateForm = new UpdateForm(target, PerformCleanUpdateShutdown))
                    {
                        updateForm.ShowDialog();
                    }
                }
            }
            catch (Exception ex)
            {
                isOnline = false;
                LogManager.Write($"Startup update check failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
        #endregion

        #region [    ContextMenuStrip Event    ]
        private void OpenWindow_Click(object sender, EventArgs e)
        {
            InitMainForm();
        }

        private void OpenRoomList_Click(object sender, EventArgs e)
        {
            InitRoomListForm(null);
        }

        private void OpenAnalyzer_Click(object sender, EventArgs e)
        {
        }

        private void OpenAdditionalTool_Click(object sender, EventArgs e)
        {
            InitAdditionalToolForm();
        }

        private void Option_Click(object sender, EventArgs e)
        {
            InitOptionForm();
        }

        private void Information_Click(object sender, EventArgs e)
        {
            InitInfoForm();
        }

        private void ShutDown_Click(object sender, EventArgs e)
        {
            ProgramShutDown();
        }
        #endregion

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x0308:    // WM_DRAWCLIPBOARD
                    try
                    {
                        if (!ClipboardConverter.ShouldSuppressDrawClipboard())
                        {
                            ClipboardConverter.IsBusy = true;
                            try
                            {
                                if (ClipboardConverter.IsUTF8)
                                {
                                    ClipboardConverter.IsUTF8 = false;
                                    string text = ClipboardConverter.GetUTF8Text();
                                    if (text != null)
                                        ClipboardConverter.TrySetUTF8Text(text, onlyIfPlainText: true);
                                }
                                else if (Settings.IsFixClipboard && ClipboardConverter.IsPlainTextOnlyClipboard())
                                {
                                    string text = Clipboard.ContainsText() ? Clipboard.GetText(TextDataFormat.UnicodeText) : null;
                                    if (!string.IsNullOrEmpty(text))
                                        ClipboardConverter.TrySetUTF8Text(text, onlyIfPlainText: true);
                                }
                            }
                            catch
                            {
                                // Clipboard may be transiently locked by another process.
                            }
                            finally
                            {
                                ClipboardConverter.IsBusy = false;
                            }
                        }
                    }
                    finally
                    {
                        if (ClipboardConverter.ChainedWnd != IntPtr.Zero)
                            SendMessage(ClipboardConverter.ChainedWnd, m.Msg, m.WParam, m.LParam);
                    }
                    break;

                case 0x030D:    // WM_CHANGECBCHAIN
                    if (ClipboardConverter.ChainedWnd == m.WParam)
                        ClipboardConverter.ChainedWnd = m.LParam;
                    else if (ClipboardConverter.ChainedWnd != IntPtr.Zero)
                        SendMessage(ClipboardConverter.ChainedWnd, m.Msg, m.WParam, m.LParam);
                    break;
            }
            base.WndProc(ref m);
        }

        private void PerformCleanUpdateShutdown()
        {
            if (_isShuttingDown) return;
            _isShuttingDown = true;

            CleanupLocaleSubscription();

            try { MainTrayIcon.Visible = false; } catch { }
            try { KeyboardHooker.HookEnd(); } catch { }
            try { ClipboardConverter.FixEnd(); } catch { }
            try { RoomListService.Shutdown(); } catch { }

            SafeDisposeForm(ref main);
            SafeDisposeForm(ref option);
            SafeDisposeForm(ref info);
            SafeDisposeForm(ref channel);
            SafeDisposeForm(ref sepro);
            SafeDisposeForm(ref room);
            SafeDisposeForm(ref tool);
            SafeDisposeForm(ref licenceForm);
        }

        private static void SafeDisposeForm<T>(ref T form) where T : Form
        {
            T instance = form;
            form = null;
            if (instance == null || instance.IsDisposed) return;
            try
            {
                instance.Dispose();
            }
            catch
            {
                // Ignore errors while tearing down open forms during shutdown.
            }
        }

        public void ProgramShutDown()
        {
            PerformCleanUpdateShutdown();
            Application.Exit();
        }
    }
}
