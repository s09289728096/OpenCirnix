using System;
using System.Diagnostics;
using System.Windows.Forms;

using Cirnix.Global;
using Cirnix.Global.Localization;

namespace Cirnix.Forms
{
    internal partial class DonateForm : DraggableLabelForm, ILocalizable
    {
        private bool _localeSubscribed;

        internal DonateForm()
        {
            InitializeComponent();
            Icon = Global.Properties.Resources.CirnixIcon;
            Label_Title.MouseDown += new MouseEventHandler(Label_Title_MouseDown);
            Label_Title.MouseMove += new MouseEventHandler(Label_Title_MouseMove);
            Label_Title.MouseUp += new MouseEventHandler(Label_Title_MouseUp);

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

            Label_Title.Text = Text = Locale.T("Donate.Title");
            BTN_Paypal.Text = Locale.T("Donate.BtnPaypal");
            Label_Toonation.Text = Locale.T("Donate.LabelToonation");
            BTN_Toonation.Text = Locale.T("Donate.BtnToonation");
            label1.Text = Locale.T("Donate.LabelPaypal");
            label2.Text = Locale.T("Donate.LabelPatreon");
            TB_Bank.Text = Locale.T("Donate.BankInfo");
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore browser launch failures.
            }
        }

        private void BTN_Toonation_Click(object sender, EventArgs e)
        {
            OpenUrl("https://toon.at/donate/637131255322131449");
        }

        private void BTN_Paypal_Click(object sender, EventArgs e)
        {
            OpenUrl("https://www.paypal.me/BlacklightsC");
        }

        private void BTN_Patreon_Click(object sender, EventArgs e)
        {
            OpenUrl("https://www.patreon.com/cirnix");
        }
    }
}
