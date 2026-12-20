using Cirnix.Global;
using Cirnix.Global.Localization;

using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cirnix.Forms
{
    internal partial class AdditionalToolForm : DraggableLabelForm, ILocalizable
    {
        private bool _localeSubscribed;
        private CancellationTokenSource _convertCts;
        private bool _isConverting;

        internal AdditionalToolForm()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);
            Combo_ScreenShotExtension.Text = Settings.ConvertExtention;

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

        private void CancelConversion()
        {
            CancellationTokenSource cts = _convertCts;
            if (cts == null) return;
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
        }

        private void OnLanguageChanged()
        {
            RunOnUiThread(ApplyLocale);
        }

        public void ApplyLocale()
        {
            if (IsDisposed || Disposing) return;

            Label_Title.Text = Text = Locale.T("AdditionalTool.Title", Global.Theme.Title);
            BTN_CheatMapCheck.Text = Locale.T("AdditionalTool.BtnCheatCheck");
            BTN_ConvertScreenShot.Text = Locale.T("AdditionalTool.BtnConvertScreenShot");
            FileName.HeaderText = Locale.T("AdditionalTool.ColFileName");
            States.HeaderText = Locale.T("AdditionalTool.ColStatus");

            for (int i = 0; i < List_Data.Rows.Count; i++)
            {
                DataGridViewCell cell = List_Data.Rows[i].Cells[1];
                if (cell.Tag is string statusKey && !string.IsNullOrEmpty(statusKey))
                    cell.Value = Locale.T(statusKey);
            }
        }

        private bool IsFormEnabled
        {
            get => Combo_ScreenShotExtension.Enabled;
            set
            {
                BTN_CheatMapCheck.Enabled = value;
                BTN_ConvertScreenShot.Enabled = value;
                Combo_ScreenShotExtension.Enabled = value;
            }
        }

        private void SetRowStatus(int rowIndex, string statusKey, Color? backColor = null)
        {
            if (IsDisposed || Disposing || rowIndex < 0 || rowIndex >= List_Data.Rows.Count)
                return;

            DataGridViewCell cell = List_Data.Rows[rowIndex].Cells[1];
            cell.Tag = statusKey;
            cell.Value = Locale.T(statusKey);
            if (backColor.HasValue)
                cell.Style.BackColor = backColor.Value;
        }

        private void RunOnUiThread(Action action)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                if (!IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (!IsDisposed && !Disposing)
                            action();
                    }));
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
                return;
            }
            action();
        }

        private void BTN_CheatMapCheck_Click(object sender, EventArgs e)
        {
            if (_isConverting || Worker.IsBusy) return;

            string[] fileNames;
            string[] safeFileNames;
            using (OpenFileDialog ofd = new OpenFileDialog
            {
                Title = Locale.T("AdditionalTool.SelectMapsTitle"),
                InitialDirectory = $"{Globals.DocumentPath}\\Maps",
                CheckFileExists = true,
                Multiselect = true,
                Filter = Locale.T("AdditionalTool.SelectMapsFilter")
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                fileNames = ofd.FileNames;
                safeFileNames = ofd.SafeFileNames;
            }

            IsFormEnabled = false;
            List_Data.Rows.Clear();
            for (int i = 0; i < safeFileNames.Length; i++)
            {
                int rowIndex = List_Data.Rows.Add(safeFileNames[i], string.Empty);
                SetRowStatus(rowIndex, "AdditionalTool.StatusCheckPending");
            }
            Worker.RunWorkerAsync(fileNames);
        }

        private void Worker_DoWork(object sender, DoWorkEventArgs e)
        {
            string[] fileNames = (string[])e.Argument;
            for (int i = 0; i < fileNames.Length; i++)
            {
                if (Worker.CancellationPending)
                {
                    e.Cancel = true;
                    return;
                }

                Worker.ReportProgress(i, 0);
                try
                {
                    int value = Globals.IsCheatMap(fileNames[i]) ? 1 : 2;
                    if (Worker.CancellationPending)
                    {
                        e.Cancel = true;
                        return;
                    }
                    Worker.ReportProgress(i, value);
                }
                catch
                {
                    Worker.ReportProgress(i, 3);
                }
            }
        }

        private void Worker_ProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            if (Worker.CancellationPending || IsDisposed || Disposing) return;
            if (e.ProgressPercentage < 0 || e.ProgressPercentage >= List_Data.Rows.Count) return;

            switch ((int)e.UserState)
            {
                case 0:
                    SetRowStatus(e.ProgressPercentage, "AdditionalTool.StatusChecking", Color.Yellow);
                    break;
                case 1:
                    SetRowStatus(e.ProgressPercentage, "AdditionalTool.StatusCheatFound", Color.Orange);
                    break;
                case 2:
                    SetRowStatus(e.ProgressPercentage, "AdditionalTool.StatusClean", Color.LightGreen);
                    break;
                case 3:
                    SetRowStatus(e.ProgressPercentage, "AdditionalTool.StatusReadError", Color.Violet);
                    break;
            }
        }

        private void Worker_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            if (e.Cancelled || IsDisposed || Disposing) return;
            IsFormEnabled = true;
        }

        private async void BTN_ConvertScreenShot_Click(object sender, EventArgs e)
        {
            if (_isConverting || Worker.IsBusy) return;

            string[] fileNames;
            string[] safeFileNames;
            using (OpenFileDialog ofd = new OpenFileDialog
            {
                Title = Locale.T("AdditionalTool.SelectTgaTitle"),
                InitialDirectory = $"{Globals.DocumentPath}\\ScreenShots",
                CheckFileExists = true,
                Multiselect = true,
                Filter = Locale.T("AdditionalTool.SelectTgaFilter")
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                fileNames = ofd.FileNames;
                safeFileNames = ofd.SafeFileNames;
            }

            string extension = string.IsNullOrWhiteSpace(Combo_ScreenShotExtension.Text)
                ? Settings.ConvertExtention
                : Combo_ScreenShotExtension.Text;

            _isConverting = true;
            IsFormEnabled = false;
            List_Data.Rows.Clear();
            for (int i = 0; i < safeFileNames.Length; i++)
            {
                int rowIndex = List_Data.Rows.Add(safeFileNames[i], string.Empty);
                SetRowStatus(rowIndex, "AdditionalTool.StatusConvertPending");
            }

            CancellationTokenSource cts = new CancellationTokenSource();
            _convertCts = cts;
            CancellationToken ct = cts.Token;

            try
            {
                int maxConcurrency = Math.Max(1, Environment.ProcessorCount);
                await Task.Run(async () =>
                {
                    using (SemaphoreSlim gate = new SemaphoreSlim(maxConcurrency, maxConcurrency))
                    {
                        Task[] tasks = new Task[fileNames.Length];
                        for (int idx = 0; idx < fileNames.Length; idx++)
                        {
                            int rowIndex = idx;
                            string filePath = fileNames[idx];
                            tasks[idx] = Task.Run(async () =>
                            {
                                await gate.WaitAsync(ct).ConfigureAwait(false);
                                try
                                {
                                    if (ct.IsCancellationRequested)
                                        return;

                                    RunOnUiThread(() => SetRowStatus(rowIndex, "AdditionalTool.StatusConverting", Color.Yellow));

                                    bool ok = false;
                                    try
                                    {
                                        byte[] data = await Globals.ReadFile(filePath).ConfigureAwait(false);
                                        if (ct.IsCancellationRequested)
                                            return;

                                        if (data != null && data.Length > 0)
                                        {
                                            string dir = Path.GetDirectoryName(filePath) ?? string.Empty;
                                            string outputBase = Path.Combine(dir, Path.GetFileNameWithoutExtension(filePath));
                                            ok = TgaReader.SaveTo(data, outputBase, extension);
                                        }
                                    }
                                    catch
                                    {
                                        ok = false;
                                    }

                                    if (ct.IsCancellationRequested)
                                        return;

                                    if (ok)
                                        RunOnUiThread(() => SetRowStatus(rowIndex, "AdditionalTool.StatusConvertDone", Color.LightGreen));
                                    else
                                        RunOnUiThread(() => SetRowStatus(rowIndex, "AdditionalTool.StatusConvertFail", Color.Violet));
                                }
                                finally
                                {
                                    gate.Release();
                                }
                            }, ct);
                        }

                        await Task.WhenAll(tasks).ConfigureAwait(false);
                    }
                }, ct);
            }
            catch (OperationCanceledException)
            {
                // Form closed while converting.
            }
            finally
            {
                if (ReferenceEquals(_convertCts, cts))
                    _convertCts = null;
                cts.Dispose();
                _isConverting = false;

                if (!IsDisposed && !Disposing)
                    IsFormEnabled = true;
            }
        }

        private void AdditionalToolForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            Worker.CancelAsync();
            CancelConversion();
        }
    }
}
