using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Cirnix.Global
{
    public static class ExceptionSender
    {
        public struct ExceptionSendState
        {
            public Exception ex;
            public bool IsSendSettingDump;

            public ExceptionSendState(Exception ex, bool IsSendSettingDump)
            {
                this.ex = ex;
                this.IsSendSettingDump = IsSendSettingDump;
            }
        }

        private static int _isBusy;
        private static SynchronizationContext _uiContext;

        internal static void Init()
        {
            if (_uiContext == null && SynchronizationContext.Current != null)
                _uiContext = SynchronizationContext.Current;
        }

        public static void SetUiContext(SynchronizationContext context)
        {
            if (context != null)
                _uiContext = context;
        }

        private static void RunOnUiThread(Action action)
        {
            if (action == null) return;
            SynchronizationContext ctx = _uiContext;
            if (ctx != null && SynchronizationContext.Current != ctx)
            {
                try
                {
                    ctx.Post(_ =>
                    {
                        try { action(); } catch { }
                    }, null);
                    return;
                }
                catch { }
            }

            try
            {
                if (Application.OpenForms.Count > 0)
                {
                    Form form = Application.OpenForms[0];
                    if (form != null && !form.IsDisposed && form.IsHandleCreated && form.InvokeRequired)
                    {
                        form.BeginInvoke(action);
                        return;
                    }
                }
            }
            catch { }

            try { action(); } catch { }
        }

        private static void HandleException(Exception ex)
        {
            try
            {
                if (ex is FileLoadException || ex is BadImageFormatException)
                {
                    RunOnUiThread(() =>
                    {
                        MetroDialog.OK(Locale.T("Exception.AntivirusTitle"), Locale.T("Exception.AntivirusMsg"));
                        Application.Exit();
                    });
                }
                else if (ex is MissingMethodException)
                {
                    RunOnUiThread(() =>
                    {
                        MetroDialog.OK(Locale.T("Exception.DotNetMissingTitle"), Locale.T("Exception.DotNetMissingMsg"));
                        try
                        {
                            Process.Start("https://dotnet.microsoft.com/en-us/download/dotnet-framework/net462");
                        }
                        catch { }
                        Globals.ProgramShutDown?.Invoke();
                        Application.Exit();
                    });
                }
                else
                {
                    LogManager.Write($"{ex.GetType().Name}: {ex.Message}\r\n{ex.StackTrace}");
                }
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _isBusy, 0);
            }
        }

        internal static void Application_ThreadException(object sender, ThreadExceptionEventArgs e)
        {
            ExceptionSendAsync(e.Exception);
        }

        internal static void Application_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex) ExceptionSendAsync(ex);
        }

        public static void ExceptionSendAsync(Exception ex, bool IsSendSettingDump = false)
        {
            if (ex == null) return;
            if (Interlocked.CompareExchange(ref _isBusy, 1, 0) != 0)
                return;

            ThreadPool.QueueUserWorkItem(_ => HandleException(ex));
        }
    }
}
