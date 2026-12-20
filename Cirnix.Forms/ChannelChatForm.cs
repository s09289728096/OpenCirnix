using System;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Cirnix.Global;
using Cirnix.Global.Localization;
using static Cirnix.Forms.Component;
using static Cirnix.Memory.ChannelChat;

namespace Cirnix.Forms
{
    internal partial class ChannelChatForm : Global.DraggableLabelForm, ILocalizable
    {
        private int _autoCloseElapsed = 0;
        private bool _isPassed = false;
        private bool _showingAutoCloseCountdown = false;
        private bool _localeSubscribed = false;
        private int _isPolling = 0;
        private string _lastChannelName = string.Empty;

        internal ChannelChatForm()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);
            richTextBox.BackColor = Color.FromArgb(Settings.ChannelChatBGColor);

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

            ColorChange.Text = Locale.T("ChannelChat.BtnColorChange");
            label1.Text = Locale.T("ChannelChat.LabelAutoClose");
            ClearScreen.Text = Locale.T("ChannelChat.BtnClear");

            if (_showingAutoCloseCountdown)
            {
                int remaining = Math.Max(0, 5 - _autoCloseElapsed);
                Text = Title.Text = Locale.T("ChannelChat.AutoCloseCountdown", remaining);
            }
            else
            {
                UpdateConnectedTitle(_lastChannelName);
            }
        }

        private void UpdateConnectedTitle(string channelName)
        {
            _showingAutoCloseCountdown = false;
            _lastChannelName = channelName ?? string.Empty;
            Text = Title.Text = string.IsNullOrEmpty(_lastChannelName)
                ? Locale.T("ChannelChat.TitleEmpty")
                : Locale.T("ChannelChat.TitlePrefix", _lastChannelName);
        }

        private void ChannelChatForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason != CloseReason.UserClosing
                && e.CloseReason != CloseReason.None)
            {
                CleanupLocaleSubscription();
                return;
            }
            e.Cancel = true;
            WindowsCloseTimer.Enabled = false;
            _autoCloseElapsed = 0;
            _showingAutoCloseCountdown = false;
            Hide();
            _isPassed = true;
        }

        private async void ChannelChatForm_VisibleChanged(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing) return;

            UpdateConnectedTitle(_lastChannelName);
            richTextBox.Clear();
            _autoCloseElapsed = 0;
            WindowsCloseTimer.Enabled = false;
            ChatTimer.Interval = Visible ? 200 : 2000;

            if (Visible)
            {
                try
                {
                    string channelName = await Task.Run(() => GetChannelName());
                    if (!IsDisposed && !Disposing && !_showingAutoCloseCountdown)
                        UpdateConnectedTitle(channelName);
                }
                catch
                {
                    // Keep last known title on transient memory read error.
                }
            }
        }

        private readonly struct PollResult
        {
            public readonly string ChatLog;
            public readonly string ChannelName;

            public PollResult(string chatLog, string channelName)
            {
                ChatLog = chatLog;
                ChannelName = channelName;
            }
        }

        private async void ChatTimer_Tick(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (Interlocked.CompareExchange(ref _isPolling, 1, 0) != 0) return;

            try
            {
                bool isVisibleNow = Visible;
                bool isCountdownActive = WindowsCloseTimer.Enabled;

                // Resume on captured WinForms SynchronizationContext so auto-show works even before handle creation.
                PollResult poll = await Task.Run(() =>
                {
                    string log = GetChannelChat();
                    string chName = null;
                    if (!string.IsNullOrEmpty(log) || isVisibleNow || isCountdownActive)
                        chName = GetChannelName();
                    return new PollResult(log, chName);
                });

                if (IsDisposed || Disposing) return;
                ApplyPolledChannelChat(poll.ChatLog, poll.ChannelName);
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
            catch (Exception ex)
            {
                LogManager.Write($"ChannelChatForm poll error: {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                Volatile.Write(ref _isPolling, 0);
            }
        }

        private void ApplyPolledChannelChat(string chatLog, string channelName)
        {
            if (channelName != null && !string.Equals(channelName, _lastChannelName, StringComparison.Ordinal))
            {
                _lastChannelName = channelName;
                if (!_showingAutoCloseCountdown)
                    UpdateConnectedTitle(channelName);
            }

            if (string.IsNullOrEmpty(chatLog))
            {
                _isPassed = false;
                if (AutoClose.Checked && Visible && !WindowsCloseTimer.Enabled)
                    WindowsCloseTimer.Enabled = true;
                return;
            }

            if (_isPassed || chatLog == "\0")
                return;

            if (!Visible)
                Visible = true;

            string[] lines = chatLog.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return;

            string timePrefix = $"|CFFFFFFFF({DateTime.Now:hh:mm:ss})|R ";
            StringBuilder sb = new StringBuilder(lines.Length * (timePrefix.Length + 32));
            for (int i = 0; i < lines.Length; i++)
            {
                if (i != 0) sb.Append('\n');
                sb.Append(timePrefix).Append(lines[i]);
            }
            sb.Append('\n');

            SetRTBText(ref richTextBox, sb.ToString());

            if (WindowsCloseTimer.Enabled)
            {
                WindowsCloseTimer.Enabled = false;
                _autoCloseElapsed = 0;
                UpdateConnectedTitle(channelName ?? _lastChannelName);
            }
        }

        private void WindowsCloseTimer_Tick(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing) return;

            if (_autoCloseElapsed >= 5)
            {
                WindowsCloseTimer.Enabled = false;
                _autoCloseElapsed = 0;
                _showingAutoCloseCountdown = false;
                Hide();
                return;
            }

            _showingAutoCloseCountdown = true;
            Text = Title.Text = Locale.T("ChannelChat.AutoCloseCountdown", 5 - _autoCloseElapsed++);
        }

        private void AutoClose_CheckedChanged(object sender, EventArgs e)
        {
            _autoCloseElapsed = 0;
            if (!AutoClose.Checked)
            {
                WindowsCloseTimer.Enabled = false;
                UpdateConnectedTitle(_lastChannelName);
            }
        }

        private void ColorChange_Click(object sender, EventArgs e)
        {
            using (ColorDialog colorPicker = new ColorDialog
            {
                AnyColor = true,
                Color = Color.FromArgb(Settings.ChannelChatBGColor),
                FullOpen = true
            })
            {
                if (colorPicker.ShowDialog(this) != DialogResult.OK) return;
                Settings.ChannelChatBGColor = colorPicker.Color.ToArgb();
                richTextBox.BackColor = colorPicker.Color;
            }
        }

        private void ClearScreen_Click(object sender, EventArgs e)
        {
            richTextBox.Clear();
        }
    }
}
