using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace LenovoController
{
    public partial class SettingsWindow : Window
    {
        private HwndSource _hwndSource;
        private ComboBoxItem _customDelayItem;
        private int _currentDelaySeconds;
        private bool _isSyncingUi;
        private bool _isCheckingUpdates;
        private bool _isClosing;

        internal event Action<bool> ForceConservationAbove76Changed;

        public SettingsWindow()
        {
            InitializeComponent();
            LoadStartupStatus(null);
            _isSyncingUi = true;
            try
            {
                chkForceConservationAbove76.IsChecked = BatteryAutomationPolicy.ReadForceConservationAbove76();
            }
            finally
            {
                _isSyncingUi = false;
            }

            SelectUpdateFrequency(UpdateChecker.ReadUpdateCheckFrequency());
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
            bool controlsEnabled = status.IsEnabled && status.MatchesCurrentExecutable;

            _isSyncingUi = true;
            try
            {
                chkStartWithWindows.IsChecked = status.IsEnabled;
                chkStartMinimized.IsChecked = status.StartMinimized;
                chkStartMinimized.IsEnabled = controlsEnabled;

                SelectStartupDelay(status.DelaySeconds);
                cmbStartupDelay.IsEnabled = controlsEnabled;
                _currentDelaySeconds = status.DelaySeconds;
            }
            finally
            {
                _isSyncingUi = false;
            }

            if (status.IsEnabled &&
                !status.MatchesCurrentExecutable &&
                string.IsNullOrEmpty(status.ErrorMessage) &&
                !string.IsNullOrEmpty(status.RegisteredExePath))
            {
                txtPathMismatch.Text = "Startup task points to a different folder.";
                txtPathMismatch.ToolTip = "Current task path: " + status.RegisteredExePath;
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

        private void SelectStartupDelay(int delaySeconds)
        {
            if (_customDelayItem != null)
            {
                cmbStartupDelay.Items.Remove(_customDelayItem);
                _customDelayItem = null;
            }

            int targetSeconds = delaySeconds < 0 ? 0 : delaySeconds;
            foreach (object obj in cmbStartupDelay.Items)
            {
                var item = obj as ComboBoxItem;
                int itemSeconds;
                if (item != null && TryParseTagInt(item.Tag, out itemSeconds) && itemSeconds == targetSeconds)
                {
                    cmbStartupDelay.SelectedItem = item;
                    return;
                }
            }

            _customDelayItem = new ComboBoxItem
            {
                Content = "Custom (" + targetSeconds.ToString(CultureInfo.InvariantCulture) + "s)",
                Tag = targetSeconds.ToString(CultureInfo.InvariantCulture)
            };
            cmbStartupDelay.Items.Add(_customDelayItem);
            cmbStartupDelay.SelectedItem = _customDelayItem;
        }

        private void SelectUpdateFrequency(UpdateCheckFrequency frequency)
        {
            bool previous = _isSyncingUi;
            _isSyncingUi = true;
            try
            {
                int targetValue = (int) frequency;
                foreach (object obj in cmbUpdateFrequency.Items)
                {
                    var item = obj as ComboBoxItem;
                    int itemValue;
                    if (item != null && TryParseTagInt(item.Tag, out itemValue) && itemValue == targetValue)
                    {
                        cmbUpdateFrequency.SelectedItem = item;
                        return;
                    }
                }

                cmbUpdateFrequency.SelectedIndex = 0;
            }
            finally
            {
                _isSyncingUi = previous;
            }
        }

        private int GetSelectedDelaySeconds()
        {
            var item = cmbStartupDelay.SelectedItem as ComboBoxItem;
            int seconds;
            if (item != null && TryParseTagInt(item.Tag, out seconds) && seconds >= 0)
                return seconds;

            return _currentDelaySeconds < 0 ? 0 : _currentDelaySeconds;
        }

        private UpdateCheckFrequency GetSelectedUpdateFrequency()
        {
            var item = cmbUpdateFrequency.SelectedItem as ComboBoxItem;
            int rawValue;
            if (item != null && TryParseTagInt(item.Tag, out rawValue))
            {
                if (rawValue == (int) UpdateCheckFrequency.Off ||
                    rawValue == (int) UpdateCheckFrequency.Daily ||
                    rawValue == (int) UpdateCheckFrequency.Weekly)
                {
                    return (UpdateCheckFrequency) rawValue;
                }
            }

            return UpdateCheckFrequency.Off;
        }

        private static bool TryParseTagInt(object tag, out int value)
        {
            value = 0;
            if (tag == null)
                return false;

            return int.TryParse(
                tag.ToString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value);
        }

        private void chkStartWithWindows_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingUi)
                return;

            bool enable = chkStartWithWindows.IsChecked.GetValueOrDefault(false);
            bool startMinimized = chkStartMinimized.IsChecked.GetValueOrDefault(false);
            int delaySeconds = GetSelectedDelaySeconds();

            try
            {
                if (enable)
                    StartupTaskManager.Enable(startMinimized, delaySeconds);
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
            if (_isSyncingUi || !chkStartWithWindows.IsChecked.GetValueOrDefault(false))
                return;

            bool startMinimized = chkStartMinimized.IsChecked.GetValueOrDefault(false);
            int delaySeconds = GetSelectedDelaySeconds();
            try
            {
                StartupTaskManager.Enable(startMinimized, delaySeconds);
                LoadStartupStatus(null);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not update startup task arguments: {0}", exception);
                LoadStartupStatus(exception.Message);
            }
        }

        private void cmbStartupDelay_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingUi ||
                !chkStartWithWindows.IsChecked.GetValueOrDefault(false) ||
                !cmbStartupDelay.IsEnabled)
            {
                return;
            }

            bool startMinimized = chkStartMinimized.IsChecked.GetValueOrDefault(false);
            int delaySeconds = GetSelectedDelaySeconds();
            try
            {
                StartupTaskManager.Enable(startMinimized, delaySeconds);
                LoadStartupStatus(null);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not update startup task delay: {0}", exception);
                LoadStartupStatus(exception.Message);
            }
        }

        private void btnUpdateTaskPath_Click(object sender, RoutedEventArgs e)
        {
            bool startMinimized = chkStartMinimized.IsChecked.GetValueOrDefault(false);
            int delaySeconds = GetSelectedDelaySeconds();
            try
            {
                StartupTaskManager.Enable(startMinimized, delaySeconds);
                LoadStartupStatus(null);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not migrate startup task path: {0}", exception);
                LoadStartupStatus(exception.Message);
            }
        }

        private void chkForceConservationAbove76_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingUi)
                return;

            bool enabled = chkForceConservationAbove76.IsChecked.GetValueOrDefault(false);
            try
            {
                BatteryAutomationPolicy.WriteForceConservationAbove76(enabled);
                txtBatteryError.Text = string.Empty;
                txtBatteryError.ToolTip = null;
                txtBatteryError.Visibility = Visibility.Collapsed;

                Action<bool> handler = ForceConservationAbove76Changed;
                if (handler != null)
                    handler(enabled);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not save battery override preference: {0}", exception);
                _isSyncingUi = true;
                try
                {
                    chkForceConservationAbove76.IsChecked = BatteryAutomationPolicy.ReadForceConservationAbove76();
                }
                finally
                {
                    _isSyncingUi = false;
                }

                txtBatteryError.Text = "Could not save setting";
                txtBatteryError.ToolTip = exception.Message;
                txtBatteryError.Visibility = Visibility.Visible;
            }
        }

        private void cmbUpdateFrequency_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingUi)
                return;

            UpdateCheckFrequency frequency = GetSelectedUpdateFrequency();
            try
            {
                UpdateChecker.WriteUpdateCheckFrequency(frequency);
                txtUpdateStatus.Text = string.Empty;
                txtUpdateStatus.ToolTip = null;
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not save update check preference: {0}", exception);
                SelectUpdateFrequency(UpdateChecker.ReadUpdateCheckFrequency());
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
