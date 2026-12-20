using Cirnix.Global;
using Cirnix.Global.Localization;
using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cirnix.Forms
{
    internal partial class HistoryForm : Global.DraggableLabelForm, ILocalizable
    {
        private readonly string URL;
        private bool _localeSubscribed;

        internal HistoryForm(string URL)
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);
            this.URL = URL;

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

            Label_Title.Text = Text = Locale.T("History.Title", Global.Theme.Title);
        }

        private async void HistoryForm_Load(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(URL)) return;
            string content = await Task.Run(() => Global.Globals.GetStringFromServer(URL));
            if (!IsDisposed && !Disposing && content != null)
                TB_History.Text = content;
        }
    }
}
