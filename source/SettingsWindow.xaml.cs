using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;

namespace LenovoController
{
    public partial class SettingsWindow : Window
    {
        private HwndSource _hwndSource;
        private bool _isCheckingUpdates;
        private bool _isClosing;

        public SettingsWindow()
        {
            InitializeComponent();
            LoadStartupStatus(null);
            chkCheckUpdatesOnStartup.IsChecked = UpdateChecker.ReadCheckUpdatesOnStartup();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ThemeManager.SetWindowCloak(this, true);
            ThemeManager.ApplyWindowTitleBarTheme(this);

            _hwndSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            if (_hwndSource != null)
                _hwndSource.AddHook(WindowProc);
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            ThemeManager.ScheduleUncloak(this);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!e.Cancel)
                ThemeManager.SetWindowCloak(this, true);
        }

        protected override void OnClosed(EventArgs e)
        {
            _isClosing = true;
            ThemeManager.CancelPendingUncloak(this);
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WindowProc);
                _hwndSource = null;
            }

            base.OnClosed(e);
        }

        private IntPtr WindowProc(
            IntPtr hwnd,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (message == Native.WM_ERASEBKGND && ThemeManager.TryHandleEraseBackground(hwnd, wParam))
            {
                handled = true;
                return new IntPtr(1);
            }

            return IntPtr.Zero;
        }

        private void LoadStartupStatus(string operationError)
        {
            StartupTaskStatus status = StartupTaskManager.QueryStatus();
            chkStartWithWindows.IsChecked = status.IsEnabled;
            chkStartMinimized.IsChecked = status.StartMinimized;
            chkStartMinimized.IsEnabled = status.IsEnabled && status.MatchesCurrentExecutable;

            if (status.IsEnabled && !status.MatchesCurrentExecutable)
            {
                txtPathMismatch.Text = "Startup task points to a different folder.";
                txtPathMismatch.ToolTip = string.IsNullOrEmpty(status.RegisteredExePath)
                    ? null
                    : "Current task path: " + status.RegisteredExePath;
                pnlPathMismatch.Visibility = Visibility.Visible;
            }
            else
            {
                txtPathMismatch.ToolTip = null;
                pnlPathMismatch.Visibility = Visibility.Collapsed;
            }

            string errorToShow = !string.IsNullOrEmpty(operationError)
                ? operationError
                : status.ErrorMessage;

            if (!string.IsNullOrEmpty(errorToShow))
            {
                txtStartupError.Text = errorToShow;
                txtStartupError.ToolTip = errorToShow;
                txtStartupError.Visibility = Visibility.Visible;
            }
            else
            {
                txtStartupError.Text = string.Empty;
                txtStartupError.ToolTip = null;
                txtStartupError.Visibility = Visibility.Collapsed;
            }
        }

        private void chkStartWithWindows_Click(object sender, RoutedEventArgs e)
        {
            bool enable = chkStartWithWindows.IsChecked.GetValueOrDefault(false);
            bool startMinimized = chkStartMinimized.IsChecked.GetValueOrDefault(false);

            try
            {
                if (enable)
                    StartupTaskManager.Enable(startMinimized);
                else
                    StartupTaskManager.Disable();

                LoadStartupStatus(null);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not update startup task: {0}", exception);
                LoadStartupStatus(exception.Message);
            }
        }

        private void chkStartMinimized_Click(object sender, RoutedEventArgs e)
        {
            if (!chkStartWithWindows.IsChecked.GetValueOrDefault(false))
                return;

            bool startMinimized = chkStartMinimized.IsChecked.GetValueOrDefault(false);
            try
            {
                StartupTaskManager.Enable(startMinimized);
                LoadStartupStatus(null);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not update startup task arguments: {0}", exception);
                LoadStartupStatus(exception.Message);
            }
        }

        private void btnUpdateTaskPath_Click(object sender, RoutedEventArgs e)
        {
            bool startMinimized = chkStartMinimized.IsChecked.GetValueOrDefault(false);
            try
            {
                StartupTaskManager.Enable(startMinimized);
                LoadStartupStatus(null);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not migrate startup task path: {0}", exception);
                LoadStartupStatus(exception.Message);
            }
        }

        private void chkCheckUpdatesOnStartup_Click(object sender, RoutedEventArgs e)
        {
            bool enabled = chkCheckUpdatesOnStartup.IsChecked.GetValueOrDefault(false);
            try
            {
                UpdateChecker.WriteCheckUpdatesOnStartup(enabled);
                txtUpdateStatus.Text = string.Empty;
                txtUpdateStatus.ToolTip = null;
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not save update check preference: {0}", exception);
                chkCheckUpdatesOnStartup.IsChecked = UpdateChecker.ReadCheckUpdatesOnStartup();
                txtUpdateStatus.Text = "Could not save setting";
                txtUpdateStatus.ToolTip = exception.Message;
            }
        }

        private async void btnCheckNow_Click(object sender, RoutedEventArgs e)
        {
            if (_isCheckingUpdates)
                return;

            _isCheckingUpdates = true;
            btnCheckNow.IsEnabled = false;
            txtUpdateStatus.Text = "Checking...";
            txtUpdateStatus.ToolTip = null;

            try
            {
                UpdateCheckResult result = await UpdateChecker.CheckForUpdateAsync();
                if (result.Status == UpdateCheckStatus.UpToDate ||
                    result.Status == UpdateCheckStatus.UpdateAvailable)
                {
                    UpdateChecker.TryWriteLastUpdateCheckUtc(DateTime.UtcNow);
                }

                if (_isClosing)
                    return;

                if (result.Status == UpdateCheckStatus.UpToDate)
                {
                    txtUpdateStatus.Text = "You're up to date (" + result.CurrentVersionText + ")";
                }
                else if (result.Status == UpdateCheckStatus.UpdateAvailable)
                {
                    txtUpdateStatus.Text = "Update available: " + result.LatestVersionText;

                    var dialog = new UpdateDialog(result.CurrentVersionText, result.LatestVersionText)
                    {
                        Owner = this
                    };
                    dialog.ShowDialog();

                    if (dialog.SelectedAction == UpdateDialogAction.OpenRelease)
                    {
                        try
                        {
                            UpdateChecker.OpenReleasePage(result.ReleaseUrl);
                        }
                        catch (Exception launchException)
                        {
                            Trace.TraceError("Could not open release page: {0}", launchException);
                            txtUpdateStatus.Text = "Could not open release page";
                            txtUpdateStatus.ToolTip = launchException.Message;
                        }
                    }
                    else if (dialog.SelectedAction == UpdateDialogAction.SkipVersion)
                    {
                        try
                        {
                            UpdateChecker.WriteSkippedVersion(result.LatestVersion.ToString(3));
                            txtUpdateStatus.Text = "Skipped " + result.LatestVersionText;
                        }
                        catch (Exception skipException)
                        {
                            Trace.TraceError("Could not save skipped version: {0}", skipException);
                            txtUpdateStatus.Text = "Could not save skipped version";
                            txtUpdateStatus.ToolTip = skipException.Message;
                        }
                    }
                }
                else
                {
                    txtUpdateStatus.Text = "Could not check for updates";
                    txtUpdateStatus.ToolTip = result.ErrorMessage;
                }
            }
            catch (Exception exception)
            {
                Trace.TraceError("Manual update check failed: {0}", exception);
                if (!_isClosing)
                {
                    txtUpdateStatus.Text = "Could not check for updates";
                    txtUpdateStatus.ToolTip = exception.Message;
                }
            }
            finally
            {
                _isCheckingUpdates = false;
                if (!_isClosing)
                    btnCheckNow.IsEnabled = true;
            }
        }
    }
}
