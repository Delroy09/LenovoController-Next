using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace LenovoController
{
    /// <summary>
    ///     Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private ThemeManager _themeManager;

        protected override void OnStartup(StartupEventArgs e)
        {
            _themeManager = new ThemeManager();
            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_themeManager != null)
            {
                _themeManager.Dispose();
                _themeManager = null;
            }

            base.OnExit(e);
        }

        private void Application_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            var errorText = e.Exception.ToString();
            Trace.TraceError(errorText);
            MessageBox.Show(errorText, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Environment.Exit(-1);
        }
    }
}