using Cirnix.Forms.Update;
using Cirnix.Global;
using Cirnix.Global.Localization;

using MetroFramework.Forms;

using System;
using System.Threading;
using System.Threading.Tasks;

namespace Cirnix.Forms
{
    internal sealed partial class InfoForm : MetroForm, ILocalizable
    {
        internal Action historyForm;
        internal Action licenceForm;
        internal Action beforeExitCleanup;

        private ReleaseCheckResult _lastResult;
        private ReleaseCheckStatus? _lastStatus;
        private CancellationTokenSource _cts;
        private bool _isLoading;
        private bool _isUpdating;
        private bool _localeSubscribed;

        internal InfoForm()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;

            _isUpdating = true;
            Toggle_BetaUser.Checked = Settings.BetaUser;
            _isUpdating = false;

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

        private void DisposeRequestCts()
        {
            CancellationTokenSource cts = _cts;
            _cts = null;
            if (cts == null) return;
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
            cts.Dispose();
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

            Text = Locale.T("Info.Title");
            CopyRight.Text = Locale.T("Info.Copyright");
            metroLabel1.Text = Locale.T("Info.Modifier");
            metroLabel2.Text = Locale.T("Info.Translator");
            Label_BetaUser.Text = Locale.T("Info.BetaUser");
            Label_CurrentVersion.Text = Locale.T("Info.CurrentVersion");
            Label_LatestVersion.Text = Locale.T("Info.LatestVersion");
            CurrentVersion.Text = AppVersion.Current.ToDisplayString();

            UpdateVersionUi();
        }

        private async void InfoForm_Shown(object sender, EventArgs e)
        {
            await CheckUpdatesAsync();
        }

        private async Task CheckUpdatesAsync()
        {
            DisposeRequestCts();
            CancellationTokenSource cts = new CancellationTokenSource();
            _cts = cts;

            _isLoading = true;
            _lastResult = null;
            _lastStatus = null;
            UpdateVersionUi();

            try
            {
                ReleaseCheckResult result = await ReleaseChecker.CheckAsync(cts.Token);
                if (IsDisposed || Disposing || cts.IsCancellationRequested) return;

                _lastResult = result;
                _lastStatus = result != null ? result.Status : ReleaseCheckStatus.NetworkError;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                if (IsDisposed || Disposing || cts.IsCancellationRequested) return;
                _lastResult = null;
                _lastStatus = ReleaseCheckStatus.NetworkError;
            }
            finally
            {
                if (ReferenceEquals(_cts, cts))
                    _isLoading = false;
            }

            if (!IsDisposed && !Disposing)
                UpdateVersionUi();
        }

        private Release GetSelectedRelease()
        {
            if (_lastResult == null || _lastStatus != ReleaseCheckStatus.Success)
                return null;
            return Settings.BetaUser
                ? (_lastResult.Latest ?? _lastResult.Recommended)
                : _lastResult.Recommended;
        }

        private void UpdateVersionUi()
        {
            if (IsDisposed || Disposing) return;

            if (_isLoading || !_lastStatus.HasValue)
            {
                LatestVersion.Text = Locale.T("Common.Checking");
                UpdateButton.Text = Locale.T("Info.BtnUpdate");
                UpdateButton.Enabled = false;
                return;
            }

            if (_lastStatus.Value == ReleaseCheckStatus.NoReleases)
            {
                LatestVersion.Text = Locale.T("Common.None");
                UpdateButton.Text = Locale.T("Info.BtnUpToDate");
                UpdateButton.Enabled = false;
                return;
            }

            if (_lastStatus.Value != ReleaseCheckStatus.Success)
            {
                LatestVersion.Text = Locale.T("Info.ConnectFailed");
                UpdateButton.Text = Locale.T("Info.BtnUpdate");
                UpdateButton.Enabled = false;
                return;
            }

            Release target = GetSelectedRelease();
            if (target == null)
            {
                LatestVersion.Text = Locale.T("Common.None");
                UpdateButton.Text = Locale.T("Info.BtnUpToDate");
                UpdateButton.Enabled = false;
                return;
            }

            if (target.ParsedVersion == null)
            {
                LatestVersion.Text = string.IsNullOrEmpty(target.tag_name)
                    ? Locale.T("Common.None")
                    : target.tag_name;
                UpdateButton.Text = Locale.T("Info.BtnUpdate");
                UpdateButton.Enabled = false;
                return;
            }

            LatestVersion.Text = target.ParsedVersion.ToDisplayString();
            if (target.ParsedVersion > AppVersion.Current)
            {
                UpdateButton.Text = Locale.T("Info.BtnUpdate");
                UpdateButton.Enabled = true;
            }
            else
            {
                UpdateButton.Text = Locale.T("Info.BtnUpToDate");
                UpdateButton.Enabled = false;
            }
        }

        private void Update_Click(object sender, EventArgs e)
        {
            Release target = GetSelectedRelease();
            if (target == null || target.ParsedVersion == null || target.ParsedVersion <= AppVersion.Current)
                return;

            using (UpdateForm updateForm = new UpdateForm(target, beforeExitCleanup))
            {
                updateForm.ShowDialog(this);
            }
        }

        private void CurrentVersion_Click(object sender, EventArgs e)
        {
            historyForm?.Invoke();
        }

        private void Toggle_BetaUser_CheckedChanged(object sender, EventArgs e)
        {
            if (_isUpdating) return;
            Settings.BetaUser = Toggle_BetaUser.Checked;
            UpdateVersionUi();
        }

        private void LicenceButton_Click(object sender, EventArgs e)
        {
            licenceForm?.Invoke();
        }
    }
}
