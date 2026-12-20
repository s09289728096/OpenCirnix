using Cirnix.Global;
using Cirnix.Global.Localization;
using System;
using System.Windows.Forms;

namespace Cirnix.Forms.ServerStatus
{
    internal partial class RoomListStartLogDialog : DraggableLabelForm, ILocalizable
    {
        private bool _eventsDetached;

        internal string MapName = string.Empty;

        internal RoomListStartLogDialog()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);
            Locale.LanguageChanged += OnLanguageChanged;
            ApplyLocale();
            TB_MapName.Focus();
        }

        public void ApplyLocale()
        {
            string title = Locale.T("RoomStartLog.Title");
            Text = title;
            Label_Title.Text = title;
            BTN_StartLog.Text = Locale.T("RoomStartLog.BtnStart");
            BTN_Cancel.Text = Locale.T("Common.Cancel");
        }

        private void OnLanguageChanged()
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
                return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (!IsDisposed && !Disposing)
                        ApplyLocale();
                }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void DetachEvents()
        {
            if (_eventsDetached)
                return;
            _eventsDetached = true;
            Locale.LanguageChanged -= OnLanguageChanged;
        }

        private void BTN_Search_Click(object sender, EventArgs e)
        {
            string trimmed = TB_MapName.Text.Trim();
            if (trimmed.Length <= 5)
                return;
            MapName = trimmed;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void BTN_Cancel_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void RoomListStartLogDialog_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BTN_Search_Click(sender, e);
            }
        }

        private void TB_MapName_TextChanged(object sender, EventArgs e)
        {
            BTN_StartLog.Enabled = TB_MapName.Text.Trim().Length > 5;
        }

        private void RoomListStartLogDialog_FormClosing(object sender, FormClosingEventArgs e)
        {
            DetachEvents();
        }
    }
}
