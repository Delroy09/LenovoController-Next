using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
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
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            _themeManager = new ThemeManager();
            base.OnStartup(e);

            bool startMinimized = false;
            if (e.Args != null)
            {
                foreach (string arg in e.Args)
                {
                    if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                        break;
                    }
                }
            }

            var mainWindow = new MainWindow();
            MainWindow = mainWindow;
            if (startMinimized)
            {
                mainWindow.ShowActivated = false;
                mainWindow.WindowState = WindowState.Minimized;
            }

            mainWindow.Show();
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