using Cirnix.Global;
using Cirnix.Global.Localization;
using Cirnix.Memory;
using MetroFramework.Forms;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
using static Cirnix.Memory.Component;

namespace Cirnix.Forms
{
    internal sealed partial class SelectProcess : MetroForm, ILocalizable
    {
        private readonly List<Process> procs = new List<Process>();
        private bool _localeSubscribed;

        internal SelectProcess()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;

            SubscribeLocale();
            ApplyLocale();

            procs.AddRange(Process.GetProcessesByName("Warcraft III"));
            procs.AddRange(Process.GetProcessesByName("war3"));

            ProcessList.BeginUpdate();
            try
            {
                foreach (Process p in procs)
                {
                    try
                    {
                        string[] row = { p.Id.ToString(), p.ProcessName };
                        ListViewItem newitem = new ListViewItem(row) { Tag = p };
                        ProcessList.Items.Add(newitem);
                    }
                    catch
                    {
                        // Process may have exited between enumeration and inspection.
                    }
                }
            }
            finally
            {
                ProcessList.EndUpdate();
            }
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

            Text = Locale.T("SelectProcess.Title");
            metroLabel1.Text = Locale.T("SelectProcess.Hint1");
            metroLabel2.Text = Locale.T("SelectProcess.Hint2");
            metroLabel3.Text = Locale.T("SelectProcess.Hint3");
            SelectButton.Text = Locale.T("SelectProcess.BtnSelect");
        }

        private void Select_Click(object sender, EventArgs e)
        {
            ListViewItem item = ProcessList.FocusedItem;
            if (item == null && ProcessList.SelectedItems.Count > 0)
                item = ProcessList.SelectedItems[0];

            if (item == null || !(item.Tag is Process proc))
                return;

            string procName;
            int procId;
            try
            {
                procName = proc.ProcessName;
                procId = proc.Id;
            }
            catch
            {
                MetroDialog.OK(Locale.T("Common.Error"), Locale.T("SelectProcess.InitFailMsg"));
                Close();
                return;
            }

            // InitWarcraft3Info takes ownership on OK and disposes proc on Closed/Error.
            procs.Remove(proc);
            WarcraftState state = GameModule.InitWarcraft3Info(proc);

            switch (state)
            {
                case WarcraftState.OK:
                    Warcraft3Info.Refresh();
                    GameModule.GetOffset();
                    MetroDialog.OK(
                        Locale.T("SelectProcess.AssignedTitle"),
                        Locale.T("SelectProcess.AssignedMsg", procName, procId));
                    break;
                case WarcraftState.Closed:
                    MetroDialog.OK(
                        Locale.T("Common.Error"),
                        Locale.T("SelectProcess.TerminatedMsg", procName, procId));
                    break;
                case WarcraftState.Error:
                    MetroDialog.OK(
                        Locale.T("Common.Error"),
                        Locale.T("SelectProcess.InitFailMsg"));
                    break;
            }

            Close();
        }

        private void SelectProcess_FormClosing(object sender, FormClosingEventArgs e)
        {
            CleanupLocaleSubscription();
            for (int i = 0; i < procs.Count; i++)
            {
                try { procs[i]?.Dispose(); } catch { }
            }
            procs.Clear();
        }
    }
}
