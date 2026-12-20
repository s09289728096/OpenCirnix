using Cirnix.Global;
using Cirnix.Global.Localization;
using Cirnix.Global.ServerStatus;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Cirnix.Forms.ServerStatus
{
    internal partial class RoomListSearchPlayerDialog : DraggableLabelForm, ILocalizable
    {
        private bool _eventsDetached;

        internal RoomEntry ResultRoom { get; private set; }
        internal string PlayerName { get; private set; } = string.Empty;

        internal RoomListSearchPlayerDialog()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);
            Locale.LanguageChanged += OnLanguageChanged;
            ApplyLocale();
            TB_ID.Focus();
        }

        public void ApplyLocale()
        {
            string title = Locale.T("RoomSearch.Title");
            Text = title;
            Label_Title.Text = title;
            BTN_Search.Text = Locale.T("RoomSearch.BtnSearch");
            BTN_Cancel.Text = Locale.T("Common.Cancel");
            Label_PvpgnNote.Text = Locale.T("RoomSearch.PvpgnNote");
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
            PlayerName = TB_ID.Text.Trim();
            ResultRoom = null;

            RoomListSnapshot snapshot = RoomListService.LatestSnapshot;
            if (snapshot != null && !string.IsNullOrEmpty(PlayerName))
            {
                IReadOnlyList<RoomEntry> rooms = snapshot.Rooms;
                for (int i = 0; i < rooms.Count; i++)
                {
                    RoomEntry room = rooms[i];
                    if (room == null || !room.HasPlayerRoster)
                        continue;

                    IReadOnlyList<RoomPlayer> players = room.Players;
                    for (int p = 0; p < players.Count; p++)
                    {
                        RoomPlayer player = players[p];
                        if (player != null && string.Equals(PlayerName, player.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            ResultRoom = room;
                            break;
                        }
                    }

                    if (ResultRoom != null)
                        break;
                }
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        private void BTN_Cancel_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void RoomListSearchPlayerDialog_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                BTN_Search_Click(sender, e);
            }
        }

        private void RoomListSearchPlayerDialog_FormClosing(object sender, FormClosingEventArgs e)
        {
            DetachEvents();
        }
    }
}
