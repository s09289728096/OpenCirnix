namespace Cirnix.Forms.ServerStatus
{
    partial class RoomListForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DetachEventsAndStop();
                if (components != null)
                {
                    components.Dispose();
                }
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.Label_Title = new System.Windows.Forms.Label();
            this.RoomList = new System.Windows.Forms.ListBox();
            this.TB_ID = new System.Windows.Forms.TextBox();
            this.Label_ID = new System.Windows.Forms.Label();
            this.Label_Flag = new System.Windows.Forms.Label();
            this.RTB_MapName = new System.Windows.Forms.RichTextBox();
            this.Label_Status = new System.Windows.Forms.Label();
            this.Label_RegDate = new System.Windows.Forms.Label();
            this.TB_RegDate = new System.Windows.Forms.TextBox();
            this.LB_Players = new System.Windows.Forms.ListBox();
            this.Label_RosterNote = new System.Windows.Forms.Label();
            this.Label_Player = new System.Windows.Forms.Label();
            this.TB_Player = new System.Windows.Forms.TextBox();
            this.BTN_Refresh = new System.Windows.Forms.Button();
            this.CB_RealTimeSet = new System.Windows.Forms.CheckBox();
            this.CB_DisplayAll = new System.Windows.Forms.CheckBox();
            this.CB_ShowPrivate = new System.Windows.Forms.CheckBox();
            this.Label_Current = new System.Windows.Forms.Label();
            this.TB_WaitRoom = new System.Windows.Forms.TextBox();
            this.Label_WaitRoom = new System.Windows.Forms.Label();
            this.TB_Room = new System.Windows.Forms.TextBox();
            this.Label_Room = new System.Windows.Forms.Label();
            this.TB_Search = new System.Windows.Forms.TextBox();
            this.Label_Search = new System.Windows.Forms.Label();
            this.Label_MapExist = new System.Windows.Forms.Label();
            this.Label_Loading = new System.Windows.Forms.Label();
            this.BTN_ChangeType = new System.Windows.Forms.Button();
            this.MapImage = new System.Windows.Forms.PictureBox();
            this.TB_StartTime = new System.Windows.Forms.TextBox();
            this.Label_StartTime = new System.Windows.Forms.Label();
            this.BTN_SearchPlayer = new System.Windows.Forms.Button();
            this.BTN_Statistics = new System.Windows.Forms.Button();
            this.BTN_ReserveRoom = new System.Windows.Forms.Button();
            this.BTN_MapLog = new System.Windows.Forms.Button();
            this.BTN_RoomJoin = new System.Windows.Forms.Button();
            this.RTB_Name = new System.Windows.Forms.RichTextBox();
            this.Label_ServiceStatus = new System.Windows.Forms.Label();
            this.ElapsedTimer = new System.Windows.Forms.Timer(this.components);
            this.ServiceToolTip = new System.Windows.Forms.ToolTip(this.components);
            ((System.ComponentModel.ISupportInitialize)(this.MapImage)).BeginInit();
            this.SuspendLayout();
            // 
            // Label_Title
            // 
            this.Label_Title.Font = new System.Drawing.Font("Malgun Gothic", 9F);
            this.Label_Title.Location = new System.Drawing.Point(60, 10);
            this.Label_Title.Name = "Label_Title";
            this.Label_Title.Size = new System.Drawing.Size(230, 15);
            this.Label_Title.TabIndex = 0;
            this.Label_Title.Text = "FateAnother - 房間清單列表";
            this.Label_Title.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // RoomList
            // 
            this.RoomList.DrawMode = System.Windows.Forms.DrawMode.OwnerDrawFixed;
            this.RoomList.Font = new System.Drawing.Font("Malgun Gothic", 8.5F);
            this.RoomList.ItemHeight = 16;
            this.RoomList.Location = new System.Drawing.Point(7, 106);
            this.RoomList.Margin = new System.Windows.Forms.Padding(3, 3, 9, 3);
            this.RoomList.Name = "RoomList";
            this.RoomList.Size = new System.Drawing.Size(151, 362);
            this.RoomList.TabIndex = 1;
            this.RoomList.DrawItem += new System.Windows.Forms.DrawItemEventHandler(this.RoomList_DrawItem);
            this.RoomList.SelectedIndexChanged += new System.EventHandler(this.RoomList_SelectedIndexChanged);
            this.RoomList.MouseDoubleClick += new System.Windows.Forms.MouseEventHandler(this.RoomList_MouseDoubleClick);
            // 
            // TB_ID
            // 
            this.TB_ID.BackColor = System.Drawing.Color.White;
            this.TB_ID.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.TB_ID.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.TB_ID.Location = new System.Drawing.Point(320, 31);
            this.TB_ID.Margin = new System.Windows.Forms.Padding(0);
            this.TB_ID.Name = "TB_ID";
            this.TB_ID.ReadOnly = true;
            this.TB_ID.Size = new System.Drawing.Size(24, 15);
            this.TB_ID.TabIndex = 3;
            // 
            // Label_ID
            // 
            this.Label_ID.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_ID.Location = new System.Drawing.Point(312, 30);
            this.Label_ID.Margin = new System.Windows.Forms.Padding(0);
            this.Label_ID.Name = "Label_ID";
            this.Label_ID.Size = new System.Drawing.Size(8, 15);
            this.Label_ID.TabIndex = 5;
            this.Label_ID.Text = "#";
            this.Label_ID.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            this.Label_ID.Visible = false;
            // 
            // Label_Flag
            // 
            this.Label_Flag.AutoEllipsis = true;
            this.Label_Flag.BackColor = System.Drawing.Color.White;
            this.Label_Flag.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_Flag.Location = new System.Drawing.Point(208, 30);
            this.Label_Flag.Margin = new System.Windows.Forms.Padding(0);
            this.Label_Flag.Name = "Label_Flag";
            this.Label_Flag.Size = new System.Drawing.Size(54, 15);
            this.Label_Flag.TabIndex = 6;
            this.Label_Flag.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // RTB_MapName
            // 
            this.RTB_MapName.BackColor = System.Drawing.Color.White;
            this.RTB_MapName.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.RTB_MapName.DetectUrls = false;
            this.RTB_MapName.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.RTB_MapName.Location = new System.Drawing.Point(168, 66);
            this.RTB_MapName.Margin = new System.Windows.Forms.Padding(1);
            this.RTB_MapName.Multiline = false;
            this.RTB_MapName.Name = "RTB_MapName";
            this.RTB_MapName.ReadOnly = true;
            this.RTB_MapName.ScrollBars = System.Windows.Forms.RichTextBoxScrollBars.None;
            this.RTB_MapName.Size = new System.Drawing.Size(172, 15);
            this.RTB_MapName.TabIndex = 8;
            this.RTB_MapName.Text = "";
            // 
            // Label_Status
            // 
            this.Label_Status.BackColor = System.Drawing.Color.White;
            this.Label_Status.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_Status.Location = new System.Drawing.Point(166, 30);
            this.Label_Status.Margin = new System.Windows.Forms.Padding(0);
            this.Label_Status.Name = "Label_Status";
            this.Label_Status.Size = new System.Drawing.Size(42, 15);
            this.Label_Status.TabIndex = 2;
            this.Label_Status.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // Label_RegDate
            // 
            this.Label_RegDate.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_RegDate.Location = new System.Drawing.Point(166, 263);
            this.Label_RegDate.Margin = new System.Windows.Forms.Padding(0);
            this.Label_RegDate.Name = "Label_RegDate";
            this.Label_RegDate.Size = new System.Drawing.Size(60, 15);
            this.Label_RegDate.TabIndex = 9;
            this.Label_RegDate.Text = "創建日期:";
            this.Label_RegDate.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // TB_RegDate
            // 
            this.TB_RegDate.BackColor = System.Drawing.Color.White;
            this.TB_RegDate.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.TB_RegDate.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.TB_RegDate.Location = new System.Drawing.Point(227, 264);
            this.TB_RegDate.Margin = new System.Windows.Forms.Padding(1);
            this.TB_RegDate.Name = "TB_RegDate";
            this.TB_RegDate.ReadOnly = true;
            this.TB_RegDate.Size = new System.Drawing.Size(115, 15);
            this.TB_RegDate.TabIndex = 10;
            this.TB_RegDate.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
            // 
            // LB_Players
            // 
            this.LB_Players.BackColor = System.Drawing.Color.White;
            this.LB_Players.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.LB_Players.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.LB_Players.HorizontalScrollbar = true;
            this.LB_Players.IntegralHeight = false;
            this.LB_Players.ItemHeight = 13;
            this.LB_Players.Location = new System.Drawing.Point(168, 298);
            this.LB_Players.Name = "LB_Players";
            this.LB_Players.Size = new System.Drawing.Size(124, 170);
            this.LB_Players.TabIndex = 14;
            // 
            // Label_RosterNote
            // 
            this.Label_RosterNote.BackColor = System.Drawing.Color.White;
            this.Label_RosterNote.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_RosterNote.ForeColor = System.Drawing.Color.DimGray;
            this.Label_RosterNote.Location = new System.Drawing.Point(172, 304);
            this.Label_RosterNote.Name = "Label_RosterNote";
            this.Label_RosterNote.Size = new System.Drawing.Size(116, 156);
            this.Label_RosterNote.TabIndex = 15;
            this.Label_RosterNote.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            this.Label_RosterNote.Visible = false;
            // 
            // Label_Player
            // 
            this.Label_Player.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_Player.Location = new System.Drawing.Point(327, 311);
            this.Label_Player.Margin = new System.Windows.Forms.Padding(0);
            this.Label_Player.Name = "Label_Player";
            this.Label_Player.Size = new System.Drawing.Size(17, 15);
            this.Label_Player.TabIndex = 37;
            this.Label_Player.Text = "人";
            this.Label_Player.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // TB_Player
            // 
            this.TB_Player.BackColor = System.Drawing.Color.White;
            this.TB_Player.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.TB_Player.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.TB_Player.Location = new System.Drawing.Point(295, 312);
            this.TB_Player.Margin = new System.Windows.Forms.Padding(1);
            this.TB_Player.Name = "TB_Player";
            this.TB_Player.ReadOnly = true;
            this.TB_Player.Size = new System.Drawing.Size(32, 15);
            this.TB_Player.TabIndex = 38;
            this.TB_Player.Text = "0";
            this.TB_Player.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
            // 
            // BTN_Refresh
            // 
            this.BTN_Refresh.Font = new System.Drawing.Font("Malgun Gothic", 8.5F);
            this.BTN_Refresh.Location = new System.Drawing.Point(94, 28);
            this.BTN_Refresh.Margin = new System.Windows.Forms.Padding(1);
            this.BTN_Refresh.Name = "BTN_Refresh";
            this.BTN_Refresh.Size = new System.Drawing.Size(64, 42);
            this.BTN_Refresh.TabIndex = 39;
            this.BTN_Refresh.Text = "重新整理";
            this.BTN_Refresh.UseVisualStyleBackColor = true;
            this.BTN_Refresh.Click += new System.EventHandler(this.BTN_Refresh_Click);
            // 
            // CB_RealTimeSet
            // 
            this.CB_RealTimeSet.BackColor = System.Drawing.Color.Transparent;
            this.CB_RealTimeSet.CheckAlign = System.Drawing.ContentAlignment.MiddleRight;
            this.CB_RealTimeSet.Checked = true;
            this.CB_RealTimeSet.CheckState = System.Windows.Forms.CheckState.Checked;
            this.CB_RealTimeSet.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.CB_RealTimeSet.Location = new System.Drawing.Point(7, 29);
            this.CB_RealTimeSet.Margin = new System.Windows.Forms.Padding(1);
            this.CB_RealTimeSet.Name = "CB_RealTimeSet";
            this.CB_RealTimeSet.Size = new System.Drawing.Size(86, 17);
            this.CB_RealTimeSet.TabIndex = 40;
            this.CB_RealTimeSet.Text = "即時數據";
            this.CB_RealTimeSet.UseVisualStyleBackColor = false;
            this.CB_RealTimeSet.CheckedChanged += new System.EventHandler(this.CB_RealTimeSet_CheckedChanged);
            // 
            // CB_DisplayAll
            // 
            this.CB_DisplayAll.BackColor = System.Drawing.Color.Transparent;
            this.CB_DisplayAll.CheckAlign = System.Drawing.ContentAlignment.MiddleRight;
            this.CB_DisplayAll.Checked = true;
            this.CB_DisplayAll.CheckState = System.Windows.Forms.CheckState.Checked;
            this.CB_DisplayAll.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.CB_DisplayAll.Location = new System.Drawing.Point(7, 48);
            this.CB_DisplayAll.Margin = new System.Windows.Forms.Padding(1);
            this.CB_DisplayAll.Name = "CB_DisplayAll";
            this.CB_DisplayAll.Size = new System.Drawing.Size(86, 17);
            this.CB_DisplayAll.TabIndex = 41;
            this.CB_DisplayAll.Text = "顯示全部";
            this.CB_DisplayAll.UseVisualStyleBackColor = false;
            this.CB_DisplayAll.CheckedChanged += new System.EventHandler(this.FilterControlChanged);
            // 
            // CB_ShowPrivate
            // 
            this.CB_ShowPrivate.BackColor = System.Drawing.Color.Transparent;
            this.CB_ShowPrivate.CheckAlign = System.Drawing.ContentAlignment.MiddleRight;
            this.CB_ShowPrivate.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.CB_ShowPrivate.Location = new System.Drawing.Point(7, 62);
            this.CB_ShowPrivate.Margin = new System.Windows.Forms.Padding(1);
            this.CB_ShowPrivate.Name = "CB_ShowPrivate";
            this.CB_ShowPrivate.Size = new System.Drawing.Size(86, 15);
            this.CB_ShowPrivate.TabIndex = 42;
            this.CB_ShowPrivate.Text = "顯示私人";
            this.CB_ShowPrivate.UseVisualStyleBackColor = false;
            this.CB_ShowPrivate.Visible = false;
            // 
            // Label_Current
            // 
            this.Label_Current.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_Current.Location = new System.Drawing.Point(296, 297);
            this.Label_Current.Margin = new System.Windows.Forms.Padding(0);
            this.Label_Current.Name = "Label_Current";
            this.Label_Current.Size = new System.Drawing.Size(46, 15);
            this.Label_Current.TabIndex = 43;
            this.Label_Current.Text = "目前";
            this.Label_Current.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // TB_WaitRoom
            // 
            this.TB_WaitRoom.BackColor = System.Drawing.Color.White;
            this.TB_WaitRoom.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.TB_WaitRoom.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.TB_WaitRoom.Location = new System.Drawing.Point(69, 91);
            this.TB_WaitRoom.Margin = new System.Windows.Forms.Padding(1);
            this.TB_WaitRoom.Name = "TB_WaitRoom";
            this.TB_WaitRoom.ReadOnly = true;
            this.TB_WaitRoom.Size = new System.Drawing.Size(24, 15);
            this.TB_WaitRoom.TabIndex = 45;
            this.TB_WaitRoom.Text = "?";
            this.TB_WaitRoom.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
            // 
            // Label_WaitRoom
            // 
            this.Label_WaitRoom.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_WaitRoom.Location = new System.Drawing.Point(4, 90);
            this.Label_WaitRoom.Margin = new System.Windows.Forms.Padding(0);
            this.Label_WaitRoom.Name = "Label_WaitRoom";
            this.Label_WaitRoom.Size = new System.Drawing.Size(64, 15);
            this.Label_WaitRoom.TabIndex = 44;
            this.Label_WaitRoom.Text = "等待房間數:";
            this.Label_WaitRoom.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // TB_Room
            // 
            this.TB_Room.BackColor = System.Drawing.Color.White;
            this.TB_Room.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.TB_Room.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.TB_Room.Location = new System.Drawing.Point(134, 91);
            this.TB_Room.Margin = new System.Windows.Forms.Padding(1);
            this.TB_Room.Name = "TB_Room";
            this.TB_Room.ReadOnly = true;
            this.TB_Room.Size = new System.Drawing.Size(24, 15);
            this.TB_Room.TabIndex = 47;
            this.TB_Room.Text = "?";
            this.TB_Room.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
            // 
            // Label_Room
            // 
            this.Label_Room.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_Room.Location = new System.Drawing.Point(94, 90);
            this.Label_Room.Margin = new System.Windows.Forms.Padding(0);
            this.Label_Room.Name = "Label_Room";
            this.Label_Room.Size = new System.Drawing.Size(39, 15);
            this.Label_Room.TabIndex = 46;
            this.Label_Room.Text = "房間數:";
            this.Label_Room.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // TB_Search
            // 
            this.TB_Search.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(224)))), ((int)(((byte)(224)))), ((int)(((byte)(224)))));
            this.TB_Search.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.TB_Search.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.TB_Search.Location = new System.Drawing.Point(56, 74);
            this.TB_Search.Margin = new System.Windows.Forms.Padding(1);
            this.TB_Search.Name = "TB_Search";
            this.TB_Search.Size = new System.Drawing.Size(83, 15);
            this.TB_Search.TabIndex = 49;
            this.TB_Search.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
            this.TB_Search.TextChanged += new System.EventHandler(this.FilterControlChanged);
            // 
            // Label_Search
            // 
            this.Label_Search.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_Search.Location = new System.Drawing.Point(4, 73);
            this.Label_Search.Margin = new System.Windows.Forms.Padding(0);
            this.Label_Search.Name = "Label_Search";
            this.Label_Search.Size = new System.Drawing.Size(51, 15);
            this.Label_Search.TabIndex = 48;
            this.Label_Search.Text = "房間過濾:";
            this.Label_Search.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // Label_MapExist
            // 
            this.Label_MapExist.BackColor = System.Drawing.Color.White;
            this.Label_MapExist.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_MapExist.Location = new System.Drawing.Point(263, 30);
            this.Label_MapExist.Margin = new System.Windows.Forms.Padding(0);
            this.Label_MapExist.Name = "Label_MapExist";
            this.Label_MapExist.Size = new System.Drawing.Size(48, 15);
            this.Label_MapExist.TabIndex = 50;
            this.Label_MapExist.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // Label_Loading
            // 
            this.Label_Loading.BackColor = System.Drawing.Color.White;
            this.Label_Loading.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_Loading.ForeColor = System.Drawing.Color.DimGray;
            this.Label_Loading.Location = new System.Drawing.Point(10, 260);
            this.Label_Loading.Name = "Label_Loading";
            this.Label_Loading.Size = new System.Drawing.Size(145, 42);
            this.Label_Loading.TabIndex = 51;
            this.Label_Loading.Text = "檢索房間列表...";
            this.Label_Loading.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            this.Label_Loading.Visible = false;
            // 
            // BTN_ChangeType
            // 
            this.BTN_ChangeType.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.BTN_ChangeType.Location = new System.Drawing.Point(140, 71);
            this.BTN_ChangeType.Margin = new System.Windows.Forms.Padding(1);
            this.BTN_ChangeType.Name = "BTN_ChangeType";
            this.BTN_ChangeType.Size = new System.Drawing.Size(18, 19);
            this.BTN_ChangeType.TabIndex = 52;
            this.BTN_ChangeType.Text = "↔";
            this.BTN_ChangeType.TextAlign = System.Drawing.ContentAlignment.TopCenter;
            this.BTN_ChangeType.UseVisualStyleBackColor = true;
            this.BTN_ChangeType.Click += new System.EventHandler(this.BTN_ChangeType_Click);
            // 
            // MapImage
            // 
            this.MapImage.BackColor = System.Drawing.Color.Transparent;
            this.MapImage.BorderStyle = System.Windows.Forms.BorderStyle.Fixed3D;
            this.MapImage.Location = new System.Drawing.Point(174, 85);
            this.MapImage.Name = "MapImage";
            this.MapImage.Size = new System.Drawing.Size(160, 176);
            this.MapImage.SizeMode = System.Windows.Forms.PictureBoxSizeMode.StretchImage;
            this.MapImage.TabIndex = 7;
            this.MapImage.TabStop = false;
            // 
            // TB_StartTime
            // 
            this.TB_StartTime.BackColor = System.Drawing.Color.White;
            this.TB_StartTime.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.TB_StartTime.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.TB_StartTime.Location = new System.Drawing.Point(227, 281);
            this.TB_StartTime.Margin = new System.Windows.Forms.Padding(1);
            this.TB_StartTime.Name = "TB_StartTime";
            this.TB_StartTime.ReadOnly = true;
            this.TB_StartTime.Size = new System.Drawing.Size(115, 15);
            this.TB_StartTime.TabIndex = 12;
            this.TB_StartTime.TextAlign = System.Windows.Forms.HorizontalAlignment.Center;
            // 
            // Label_StartTime
            // 
            this.Label_StartTime.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_StartTime.Location = new System.Drawing.Point(166, 280);
            this.Label_StartTime.Margin = new System.Windows.Forms.Padding(0);
            this.Label_StartTime.Name = "Label_StartTime";
            this.Label_StartTime.Size = new System.Drawing.Size(60, 15);
            this.Label_StartTime.TabIndex = 11;
            this.Label_StartTime.Text = "開始時間:";
            this.Label_StartTime.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // BTN_SearchPlayer
            // 
            this.BTN_SearchPlayer.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.BTN_SearchPlayer.Location = new System.Drawing.Point(296, 369);
            this.BTN_SearchPlayer.Margin = new System.Windows.Forms.Padding(1);
            this.BTN_SearchPlayer.Name = "BTN_SearchPlayer";
            this.BTN_SearchPlayer.Size = new System.Drawing.Size(46, 20);
            this.BTN_SearchPlayer.TabIndex = 53;
            this.BTN_SearchPlayer.Text = "搜尋";
            this.BTN_SearchPlayer.UseVisualStyleBackColor = true;
            this.BTN_SearchPlayer.Click += new System.EventHandler(this.BTN_SearchPlayer_Click);
            // 
            // BTN_Statistics
            // 
            this.BTN_Statistics.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.BTN_Statistics.Location = new System.Drawing.Point(296, 349);
            this.BTN_Statistics.Margin = new System.Windows.Forms.Padding(1);
            this.BTN_Statistics.Name = "BTN_Statistics";
            this.BTN_Statistics.Size = new System.Drawing.Size(46, 20);
            this.BTN_Statistics.TabIndex = 54;
            this.BTN_Statistics.Text = "數據";
            this.BTN_Statistics.UseVisualStyleBackColor = true;
            this.BTN_Statistics.Click += new System.EventHandler(this.BTN_Statistics_Click);
            // 
            // BTN_ReserveRoom
            // 
            this.BTN_ReserveRoom.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.BTN_ReserveRoom.Location = new System.Drawing.Point(296, 329);
            this.BTN_ReserveRoom.Margin = new System.Windows.Forms.Padding(1);
            this.BTN_ReserveRoom.Name = "BTN_ReserveRoom";
            this.BTN_ReserveRoom.Size = new System.Drawing.Size(46, 20);
            this.BTN_ReserveRoom.TabIndex = 55;
            this.BTN_ReserveRoom.Text = "預訂";
            this.BTN_ReserveRoom.UseVisualStyleBackColor = true;
            this.BTN_ReserveRoom.Visible = false;
            // 
            // BTN_MapLog
            // 
            this.BTN_MapLog.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.BTN_MapLog.Location = new System.Drawing.Point(296, 389);
            this.BTN_MapLog.Margin = new System.Windows.Forms.Padding(1);
            this.BTN_MapLog.Name = "BTN_MapLog";
            this.BTN_MapLog.Size = new System.Drawing.Size(46, 20);
            this.BTN_MapLog.TabIndex = 56;
            this.BTN_MapLog.Text = "紀錄";
            this.BTN_MapLog.UseVisualStyleBackColor = true;
            this.BTN_MapLog.Click += new System.EventHandler(this.BTN_MapLog_Click);
            // 
            // BTN_RoomJoin
            // 
            this.BTN_RoomJoin.Enabled = false;
            this.BTN_RoomJoin.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.BTN_RoomJoin.Location = new System.Drawing.Point(296, 409);
            this.BTN_RoomJoin.Margin = new System.Windows.Forms.Padding(1);
            this.BTN_RoomJoin.Name = "BTN_RoomJoin";
            this.BTN_RoomJoin.Size = new System.Drawing.Size(46, 20);
            this.BTN_RoomJoin.TabIndex = 57;
            this.BTN_RoomJoin.Text = "加入";
            this.BTN_RoomJoin.UseVisualStyleBackColor = true;
            this.BTN_RoomJoin.Click += new System.EventHandler(this.BTN_RoomJoin_Click);
            // 
            // RTB_Name
            // 
            this.RTB_Name.BackColor = System.Drawing.Color.White;
            this.RTB_Name.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.RTB_Name.DetectUrls = false;
            this.RTB_Name.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.RTB_Name.Location = new System.Drawing.Point(168, 49);
            this.RTB_Name.Margin = new System.Windows.Forms.Padding(1);
            this.RTB_Name.Multiline = false;
            this.RTB_Name.Name = "RTB_Name";
            this.RTB_Name.ReadOnly = true;
            this.RTB_Name.ScrollBars = System.Windows.Forms.RichTextBoxScrollBars.None;
            this.RTB_Name.Size = new System.Drawing.Size(172, 15);
            this.RTB_Name.TabIndex = 58;
            this.RTB_Name.Text = "";
            // 
            // Label_ServiceStatus
            // 
            this.Label_ServiceStatus.AutoEllipsis = true;
            this.Label_ServiceStatus.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.Label_ServiceStatus.ForeColor = System.Drawing.Color.DimGray;
            this.Label_ServiceStatus.Location = new System.Drawing.Point(7, 474);
            this.Label_ServiceStatus.Name = "Label_ServiceStatus";
            this.Label_ServiceStatus.Size = new System.Drawing.Size(336, 18);
            this.Label_ServiceStatus.TabIndex = 59;
            this.Label_ServiceStatus.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // ElapsedTimer
            // 
            this.ElapsedTimer.Interval = 1000;
            this.ElapsedTimer.Tick += new System.EventHandler(this.ElapsedTimer_Tick);
            // 
            // RoomListForm
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(350, 497);
            this.Controls.Add(this.Label_ServiceStatus);
            this.Controls.Add(this.RTB_Name);
            this.Controls.Add(this.BTN_RoomJoin);
            this.Controls.Add(this.BTN_MapLog);
            this.Controls.Add(this.BTN_ReserveRoom);
            this.Controls.Add(this.BTN_Statistics);
            this.Controls.Add(this.BTN_SearchPlayer);
            this.Controls.Add(this.BTN_ChangeType);
            this.Controls.Add(this.Label_Loading);
            this.Controls.Add(this.Label_MapExist);
            this.Controls.Add(this.TB_Search);
            this.Controls.Add(this.Label_Search);
            this.Controls.Add(this.TB_Room);
            this.Controls.Add(this.Label_Room);
            this.Controls.Add(this.TB_WaitRoom);
            this.Controls.Add(this.Label_WaitRoom);
            this.Controls.Add(this.Label_Current);
            this.Controls.Add(this.CB_ShowPrivate);
            this.Controls.Add(this.CB_DisplayAll);
            this.Controls.Add(this.CB_RealTimeSet);
            this.Controls.Add(this.BTN_Refresh);
            this.Controls.Add(this.Label_RosterNote);
            this.Controls.Add(this.LB_Players);
            this.Controls.Add(this.TB_Player);
            this.Controls.Add(this.Label_Player);
            this.Controls.Add(this.TB_StartTime);
            this.Controls.Add(this.Label_StartTime);
            this.Controls.Add(this.TB_RegDate);
            this.Controls.Add(this.Label_RegDate);
            this.Controls.Add(this.RTB_MapName);
            this.Controls.Add(this.MapImage);
            this.Controls.Add(this.Label_Flag);
            this.Controls.Add(this.Label_ID);
            this.Controls.Add(this.TB_ID);
            this.Controls.Add(this.Label_Status);
            this.Controls.Add(this.RoomList);
            this.Controls.Add(this.Label_Title);
            this.DisplayHeader = false;
            this.MaximizeBox = false;
            this.Name = "RoomListForm";
            this.Padding = new System.Windows.Forms.Padding(4, 30, 4, 5);
            this.Resizable = false;
            this.ShadowType = MetroFramework.Forms.MetroFormShadowType.AeroShadow;
            this.Text = "FateAnother - 房間清單列表";
            this.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.RoomListForm_FormClosing);
            this.Shown += new System.EventHandler(this.RoomListForm_Shown);
            ((System.ComponentModel.ISupportInitialize)(this.MapImage)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Label Label_Title;
        private System.Windows.Forms.ListBox RoomList;
        private System.Windows.Forms.TextBox TB_ID;
        private System.Windows.Forms.Label Label_ID;
        private System.Windows.Forms.Label Label_Flag;
        private System.Windows.Forms.PictureBox MapImage;
        private System.Windows.Forms.RichTextBox RTB_MapName;
        private System.Windows.Forms.Label Label_Status;
        private System.Windows.Forms.Label Label_RegDate;
        private System.Windows.Forms.TextBox TB_RegDate;
        private System.Windows.Forms.ListBox LB_Players;
        private System.Windows.Forms.Label Label_RosterNote;
        private System.Windows.Forms.Label Label_Player;
        private System.Windows.Forms.TextBox TB_Player;
        private System.Windows.Forms.Button BTN_Refresh;
        private System.Windows.Forms.CheckBox CB_RealTimeSet;
        private System.Windows.Forms.CheckBox CB_DisplayAll;
        private System.Windows.Forms.CheckBox CB_ShowPrivate;
        private System.Windows.Forms.Label Label_Current;
        private System.Windows.Forms.TextBox TB_WaitRoom;
        private System.Windows.Forms.Label Label_WaitRoom;
        private System.Windows.Forms.TextBox TB_Room;
        private System.Windows.Forms.Label Label_Room;
        private System.Windows.Forms.TextBox TB_Search;
        private System.Windows.Forms.Label Label_Search;
        private System.Windows.Forms.Label Label_MapExist;
        private System.Windows.Forms.Label Label_Loading;
        private System.Windows.Forms.Button BTN_ChangeType;
        private System.Windows.Forms.TextBox TB_StartTime;
        private System.Windows.Forms.Label Label_StartTime;
        private System.Windows.Forms.Button BTN_SearchPlayer;
        private System.Windows.Forms.Button BTN_Statistics;
        private System.Windows.Forms.Button BTN_ReserveRoom;
        private System.Windows.Forms.Button BTN_MapLog;
        private System.Windows.Forms.Button BTN_RoomJoin;
        private System.Windows.Forms.RichTextBox RTB_Name;
        private System.Windows.Forms.Label Label_ServiceStatus;
        private System.Windows.Forms.Timer ElapsedTimer;
        private System.Windows.Forms.ToolTip ServiceToolTip;
    }
}
