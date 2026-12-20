namespace Cirnix.Forms.ServerStatus
{
    partial class RoomListSearchPlayerDialog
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
                DetachEvents();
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
            this.Label_Title = new System.Windows.Forms.Label();
            this.BTN_Search = new System.Windows.Forms.Button();
            this.BTN_Cancel = new System.Windows.Forms.Button();
            this.TB_ID = new System.Windows.Forms.TextBox();
            this.Label_PvpgnNote = new System.Windows.Forms.Label();
            this.SuspendLayout();
            // 
            // Label_Title
            // 
            this.Label_Title.BackColor = System.Drawing.Color.Transparent;
            this.Label_Title.Font = new System.Drawing.Font("Malgun Gothic", 9F);
            this.Label_Title.Location = new System.Drawing.Point(8, 10);
            this.Label_Title.Name = "Label_Title";
            this.Label_Title.Size = new System.Drawing.Size(174, 20);
            this.Label_Title.TabIndex = 9;
            this.Label_Title.Text = "玩家搜尋";
            this.Label_Title.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // BTN_Search
            // 
            this.BTN_Search.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.BTN_Search.Location = new System.Drawing.Point(9, 60);
            this.BTN_Search.Name = "BTN_Search";
            this.BTN_Search.Size = new System.Drawing.Size(84, 23);
            this.BTN_Search.TabIndex = 2;
            this.BTN_Search.Text = "搜尋";
            this.BTN_Search.UseVisualStyleBackColor = true;
            this.BTN_Search.Click += new System.EventHandler(this.BTN_Search_Click);
            // 
            // BTN_Cancel
            // 
            this.BTN_Cancel.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.BTN_Cancel.Location = new System.Drawing.Point(97, 60);
            this.BTN_Cancel.Name = "BTN_Cancel";
            this.BTN_Cancel.Size = new System.Drawing.Size(84, 23);
            this.BTN_Cancel.TabIndex = 3;
            this.BTN_Cancel.Text = "取消";
            this.BTN_Cancel.UseVisualStyleBackColor = true;
            this.BTN_Cancel.Click += new System.EventHandler(this.BTN_Cancel_Click);
            // 
            // TB_ID
            // 
            this.TB_ID.Font = new System.Drawing.Font("Malgun Gothic", 8F);
            this.TB_ID.Location = new System.Drawing.Point(9, 34);
            this.TB_ID.MaxLength = 32;
            this.TB_ID.Name = "TB_ID";
            this.TB_ID.Size = new System.Drawing.Size(172, 22);
            this.TB_ID.TabIndex = 1;
            this.TB_ID.KeyDown += new System.Windows.Forms.KeyEventHandler(this.RoomListSearchPlayerDialog_KeyDown);
            // 
            // Label_PvpgnNote
            // 
            this.Label_PvpgnNote.BackColor = System.Drawing.Color.Transparent;
            this.Label_PvpgnNote.Font = new System.Drawing.Font("Malgun Gothic", 7.5F);
            this.Label_PvpgnNote.ForeColor = System.Drawing.Color.DimGray;
            this.Label_PvpgnNote.Location = new System.Drawing.Point(9, 87);
            this.Label_PvpgnNote.Name = "Label_PvpgnNote";
            this.Label_PvpgnNote.Size = new System.Drawing.Size(172, 30);
            this.Label_PvpgnNote.TabIndex = 10;
            this.Label_PvpgnNote.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // RoomListSearchPlayerDialog
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(190, 124);
            this.Controls.Add(this.Label_PvpgnNote);
            this.Controls.Add(this.TB_ID);
            this.Controls.Add(this.BTN_Cancel);
            this.Controls.Add(this.BTN_Search);
            this.Controls.Add(this.Label_Title);
            this.DisplayHeader = false;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "RoomListSearchPlayerDialog";
            this.Padding = new System.Windows.Forms.Padding(4, 30, 4, 5);
            this.Resizable = false;
            this.ShadowType = MetroFramework.Forms.MetroFormShadowType.AeroShadow;
            this.Text = "玩家搜尋";
            this.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.RoomListSearchPlayerDialog_FormClosing);
            this.KeyDown += new System.Windows.Forms.KeyEventHandler(this.RoomListSearchPlayerDialog_KeyDown);
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Label Label_Title;
        private System.Windows.Forms.Button BTN_Search;
        private System.Windows.Forms.Button BTN_Cancel;
        private System.Windows.Forms.TextBox TB_ID;
        private System.Windows.Forms.Label Label_PvpgnNote;
    }
}
