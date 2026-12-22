using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using LenovoController.Features;

namespace LenovoController
{
    /// <summary>
    ///     Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly RadioButton[] _alwaysOnUsbButtons;
        private readonly AlwaysOnUsbFeature _alwaysOnUsbFeature = new AlwaysOnUsbFeature();
        private readonly RadioButton[] _batteryButtons;
        private readonly BatteryFeature _batteryFeature = new BatteryFeature();
        private readonly RadioButton[] _powerModeButtons;
        private readonly PowerModeFeature _powerModeFeature = new PowerModeFeature();
        private readonly FnLockFeature _fnLockFeature = new FnLockFeature();
        private readonly OverDriveFeature _overDriveFeature = new OverDriveFeature();
        private readonly TouchpadLockFeature _touchpadLockFeature = new TouchpadLockFeature();
        private AcPowerStatusMonitor _acPowerStatusMonitor;
        private HwndSource _windowSizingHwndSource;
        private bool _autoSwitchEnabled;
        private bool _autoRestorePending;
        private bool _batteryFeatureAvailable;
        private bool _powerMonitoringAvailable;
        private bool _isSyncingBatteryUi;
        private bool _isSyncingNonBatteryUi;
        private bool _isAutomationBusy;
        private bool _manualBatteryChangeDuringAutomation;
        private bool _reconcileAcAfterBusy;
        private bool _isClosing;
        private bool _isWindowSizeResyncQueued;
        private bool _hasStartedStartupUpdateCheck;
        private UpdateCheckResult _pendingUpdateResult;
        private int _manualOverrideGeneration;
        private int _reconcileGeneration;
        private string _preferenceError;
        private bool _preferenceWriteFailed;
        private string _statusMessage;
        private string _statusToolTip;

        private const string AutoSwitchRegistryPath = @"Software\LenovoController-Next";
        private const string AutoSwitchRegistryValue = "AutoSwitchBatteryOnAc";
        private const int WmDisplayChange = 0x007E;
        private const int WmDpiChanged = 0x02E0;
        private const int WmPowerBroadcast = 0x0218;
        private const int PbtApmResumeSuspend = 0x0007;
        private const int PbtApmResumeAutomatic = 0x0012;

        private const string AutoSwitchToolTip =
            "Switches Conservation to Normal when unplugged and restores Conservation when plugged back in. " +
            "Requires LenovoController-Next to remain open; minimized is fine. Closing the app clears auto-restore " +
            "and leaves Normal active when charging resumes. Manual changes always take priority.";
        private const string AutoStatusToolTip =
            "Switched from Conservation to Normal on unplug. Keep LenovoController-Next open (or minimized) " +
            "to auto-restore Conservation on AC; closing the app leaves Normal active.";

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ThemeManager.SetWindowCloak(this, true);
            ThemeManager.ApplyWindowTitleBarTheme(this);

            _windowSizingHwndSource = HwndSource.FromHwnd(
                new WindowInteropHelper(this).Handle);
            if (_windowSizingHwndSource != null)
                _windowSizingHwndSource.AddHook(WindowSizingWindowProc);

            _acPowerStatusMonitor = new AcPowerStatusMonitor(Dispatcher);
            _acPowerStatusMonitor.StatusChanged += AcPowerStatusMonitor_StatusChanged;
            try
            {
                _acPowerStatusMonitor.Start(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                _powerMonitoringAvailable = true;
                chkAutoBatterySwitch.IsEnabled = _batteryFeatureAvailable;
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not start AC power monitoring: {0}", exception);
                _powerMonitoringAvailable = false;
                _autoSwitchEnabled = false;
                chkAutoBatterySwitch.IsChecked = false;
                chkAutoBatterySwitch.IsEnabled = false;
                SetStatusMessage("Auto-switch unavailable", exception.Message);
            }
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

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState == WindowState.Normal)
            {
                ThemeManager.CancelPendingUncloak(this);
                ThemeManager.SetWindowCloak(this, false);
                ScheduleWindowSizeResync();
                if (_pendingUpdateResult != null && !_isClosing && IsLoaded)
                {
                    UpdateCheckResult pending = _pendingUpdateResult;
                    _pendingUpdateResult = null;
                    Dispatcher.BeginInvoke(
                        DispatcherPriority.Background,
                        new Action(() => ShowUpdatePrompt(pending)));
                }
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _isClosing = true;
            ThemeManager.CancelPendingUncloak(this);
            _pendingUpdateResult = null;
            _manualOverrideGeneration++;
            _autoRestorePending = false;
            _reconcileAcAfterBusy = false;

            if (_acPowerStatusMonitor != null)
            {
                _acPowerStatusMonitor.StatusChanged -= AcPowerStatusMonitor_StatusChanged;
                _acPowerStatusMonitor.Dispose();
                _acPowerStatusMonitor = null;
            }

            if (_windowSizingHwndSource != null)
            {
                _windowSizingHwndSource.RemoveHook(WindowSizingWindowProc);
                _windowSizingHwndSource = null;
            }

            base.OnClosed(e);
        }

        private void ScheduleWindowSizeResync()
        {
            if (_isClosing || _isWindowSizeResyncQueued)
                return;

            _isWindowSizeResyncQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                _isWindowSizeResyncQueued = false;
                if (_isClosing || !IsLoaded || WindowState != WindowState.Normal)
                    return;

                SizeToContent = SizeToContent.Manual;
                SizeToContent = SizeToContent.WidthAndHeight;
                InvalidateMeasure();
                UpdateLayout();
            }));
        }

        private IntPtr WindowSizingWindowProc(
            IntPtr hwnd,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (message == Native.WM_ERASEBKGND)
            {
                if (ThemeManager.TryHandleEraseBackground(hwnd, wParam))
                {
                    handled = true;
                    return new IntPtr(1);
                }

                return IntPtr.Zero;
            }

            bool shouldResync = message == WmDisplayChange || message == WmDpiChanged;
            if (message == WmPowerBroadcast)
            {
                int powerEvent = unchecked((int) wParam.ToInt64());
                shouldResync = powerEvent == PbtApmResumeAutomatic ||
                               powerEvent == PbtApmResumeSuspend;
            }

            if (shouldResync && WindowState == WindowState.Normal)
                ScheduleWindowSizeResync();

            return IntPtr.Zero;
        }

        public MainWindow()
        {
            InitializeComponent();

            mainWindow.Title += $" v{Assembly.GetExecutingAssembly().GetName().Version.ToString(3)}";
            _powerModeButtons = new[] {radioQuiet, radioBalance, radioPerformance};
            _batteryButtons = new[] {radioConservation, radioNormalCharge, radioRapidCharge};
            _alwaysOnUsbButtons = new[] {radioAlwaysOnUsbOff, radioAlwaysOnUsbOnWhenSleeping, radioAlwaysOnUsbOnAlways};
            _autoSwitchEnabled = ReadAutoSwitchPreference();
            chkAutoBatterySwitch.IsChecked = _autoSwitchEnabled;
            chkAutoBatterySwitch.ToolTip = AutoSwitchToolTip;
            Loaded += MainWindow_Loaded;
            Refresh();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_hasStartedStartupUpdateCheck || _isClosing)
                return;

            _hasStartedStartupUpdateCheck = true;
            UpdateCheckFrequency frequency = UpdateChecker.ReadUpdateCheckFrequency();
            if (!UpdateChecker.IsCheckDue(frequency, DateTime.UtcNow))
                return;

            CheckForUpdatesOnStartupAsync();
        }

        private async void CheckForUpdatesOnStartupAsync()
        {
            try
            {
                UpdateCheckResult result = await UpdateChecker.CheckForUpdateAsync();
                if (result != null &&
                    (result.Status == UpdateCheckStatus.UpToDate ||
                     result.Status == UpdateCheckStatus.UpdateAvailable))
                {
                    UpdateChecker.TryWriteLastUpdateCheckUtc(DateTime.UtcNow);
                }

                if (_isClosing || result == null || result.Status != UpdateCheckStatus.UpdateAvailable)
                    return;

                string skippedVersion = UpdateChecker.ReadSkippedVersion();
                if (!string.IsNullOrEmpty(skippedVersion) &&
                    string.Equals(skippedVersion, result.LatestVersion.ToString(3), StringComparison.OrdinalIgnoreCase))
                    return;

                if (WindowState == WindowState.Normal && IsVisible)
                    ShowUpdatePrompt(result);
                else
                    _pendingUpdateResult = result;
            }
            catch (Exception exception)
            {
                Trace.TraceInformation("Startup update check failed silently: {0}", exception);
            }
        }

        private void ShowUpdatePrompt(UpdateCheckResult result)
        {
            if (_isClosing || result == null || result.Status != UpdateCheckStatus.UpdateAvailable)
                return;

            if (WindowState != WindowState.Normal || !IsVisible || OwnedWindows.Count > 0)
            {
                _pendingUpdateResult = result;
                return;
            }

            string skippedVersion = UpdateChecker.ReadSkippedVersion();
            if (!string.IsNullOrEmpty(skippedVersion) &&
                string.Equals(skippedVersion, result.LatestVersion.ToString(3), StringComparison.OrdinalIgnoreCase))
                return;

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
                catch (Exception exception)
                {
                    Trace.TraceWarning("Could not open release page: {0}", exception);
                }
            }
            else if (dialog.SelectedAction == UpdateDialogAction.SkipVersion)
            {
                try
                {
                    UpdateChecker.WriteSkippedVersion(result.LatestVersion.ToString(3));
                }
                catch (Exception exception)
                {
                    Trace.TraceWarning("Could not save skipped version: {0}", exception);
                }
            }
        }

        private class FeatureCheck
        {
            private readonly Action _check;
            private readonly Action _disable;

            internal FeatureCheck(Action check, Action disable)
            {
                _check = check;
                _disable = disable;
            }

            internal void Check() => _check();
            internal void Disable() => _disable();
        }

        private void Refresh()
        {
            RefreshBatteryState();

            var features = new[]
            {
                new FeatureCheck(
                    () =>
                    {
                        PowerModeState state = _powerModeFeature.GetState();
                        int index = (int) state;
                        if (index < 0 || index >= _powerModeButtons.Length)
                            throw new InvalidOperationException("Unexpected power mode state: " + state);

                        SetControlsEnabled(_powerModeButtons, true);
                        SyncNonBatteryUi(() => _powerModeButtons[index].IsChecked = true);
                    },
                    () => DisableControls(_powerModeButtons)),
                new FeatureCheck(
                    () =>
                    {
                        AlwaysOnUsbState state = _alwaysOnUsbFeature.GetState();
                        int index = (int) state;
                        if (index < 0 || index >= _alwaysOnUsbButtons.Length)
                            throw new InvalidOperationException("Unexpected Always on USB state: " + state);

                        SetControlsEnabled(_alwaysOnUsbButtons, true);
                        SyncNonBatteryUi(() => _alwaysOnUsbButtons[index].IsChecked = true);
                    },
                    () => DisableControls(_alwaysOnUsbButtons)),
                new FeatureCheck(
                    () =>
                    {
                        bool isChecked = _overDriveFeature.GetState() == OverDriveState.On;
                        chkOverDrive.IsEnabled = true;
                        SyncNonBatteryUi(() => chkOverDrive.IsChecked = isChecked);
                    },
                    () => chkOverDrive.IsEnabled = false),
                new FeatureCheck(
                    () =>
                    {
                        bool isChecked = _touchpadLockFeature.GetState() == TouchpadLockState.On;
                        chkTouchpadLock.IsEnabled = true;
                        SyncNonBatteryUi(() => chkTouchpadLock.IsChecked = isChecked);
                    },
                    () => chkTouchpadLock.IsEnabled = false),
                new FeatureCheck(
                    () =>
                    {
                        bool isChecked = _fnLockFeature.GetState() == FnLockState.On;
                        chkFnLock.IsEnabled = true;
                        SyncNonBatteryUi(() => chkFnLock.IsChecked = isChecked);
                    },
                    () => chkFnLock.IsEnabled = false)
            };

            foreach (var feature in features)
            {
                try
                {
                    feature.Check();
                }
                catch (Exception e)
                {
                    Trace.TraceInformation("Could not refresh feature: " + e);
                    feature.Disable();
                }
            }
        }

        private void RefreshBatteryState()
        {
            if (_isAutomationBusy)
                return;

            try
            {
                BatteryState state = _batteryFeature.GetState();
                _batteryFeatureAvailable = true;
                SetControlsEnabled(_batteryButtons, true);
                chkAutoBatterySwitch.IsEnabled = _powerMonitoringAvailable;
                SetBatterySelection(state);

                if (_autoRestorePending && state != BatteryState.Normal)
                {
                    _autoRestorePending = false;
                    ClearStatusMessage();
                }

                if (_powerMonitoringAvailable)
                    ClearStatusMessage();

                UpdateAutoStatus();
            }
            catch (Exception exception)
            {
                Trace.TraceInformation("Could not refresh battery mode: " + exception);
                _batteryFeatureAvailable = false;
                _autoRestorePending = false;
                SetControlsEnabled(_batteryButtons, false);
                chkAutoBatterySwitch.IsEnabled = false;
                ClearStatusMessage();
                SetStatusMessage("Battery mode unavailable", exception.Message);
                if (_acPowerStatusMonitor != null)
                    _acPowerStatusMonitor.CancelPendingCheckAndRefreshBaseline();
            }
        }

        private void DisableControls(Control[] buttons)
        {
            foreach (var btn in buttons)
                btn.IsEnabled = false;
        }

        private void SetControlsEnabled(Control[] controls, bool enabled)
        {
            foreach (Control control in controls)
                control.IsEnabled = enabled;
        }

        private void SetBatterySelection(BatteryState state)
        {
            _isSyncingBatteryUi = true;
            try
            {
                _batteryButtons[(int) state].IsChecked = true;
            }
            finally
            {
                _isSyncingBatteryUi = false;
            }
        }

        private void SyncNonBatteryUi(Action update)
        {
            bool previous = _isSyncingNonBatteryUi;
            _isSyncingNonBatteryUi = true;
            try
            {
                update();
            }
            finally
            {
                _isSyncingNonBatteryUi = previous;
            }
        }

        private void TryResyncRadioGroup(RadioButton[] buttons, Func<int> readStateIndex, string featureName)
        {
            try
            {
                int index = readStateIndex();
                if (index < 0 || index >= buttons.Length)
                    throw new InvalidOperationException("Unexpected " + featureName + " state index: " + index);

                SetControlsEnabled(buttons, true);
                SyncNonBatteryUi(() => buttons[index].IsChecked = true);
            }
            catch (Exception exception)
            {
                Trace.TraceWarning("Could not resynchronize {0} controls: {1}", featureName, exception);
                DisableControls(buttons);
            }
        }

        private void TryResyncCheckBox(CheckBox checkBox, Func<bool> readIsChecked, string featureName)
        {
            try
            {
                bool isChecked = readIsChecked();
                checkBox.IsEnabled = true;
                SyncNonBatteryUi(() => checkBox.IsChecked = isChecked);
            }
            catch (Exception exception)
            {
                Trace.TraceWarning("Could not resynchronize {0} control: {1}", featureName, exception);
                checkBox.IsEnabled = false;
            }
        }

        private void btnRefresh_Click(object sender, RoutedEventArgs e)
        {
            Refresh();
            ScheduleWindowSizeResync();
        }

        private void btnSettings_Click(object sender, RoutedEventArgs e)
        {
            var settingsWindow = new SettingsWindow
            {
                Owner = this
            };
            settingsWindow.ShowDialog();

            if (_pendingUpdateResult != null && !_isClosing && WindowState == WindowState.Normal && IsVisible)
            {
                UpdateCheckResult pending = _pendingUpdateResult;
                _pendingUpdateResult = null;
                ShowUpdatePrompt(pending);
            }
        }

        private void radioPowerMode_Checked(object sender, RoutedEventArgs e)
        {
            if (_isSyncingNonBatteryUi)
                return;

            int index = Array.IndexOf(_powerModeButtons, sender);
            if (index < 0)
                return;

            PowerModeState requestedState = (PowerModeState) index;
            try
            {
                _powerModeFeature.SetState(requestedState);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not set power mode to {0}: {1}", requestedState, exception);
                TryResyncRadioGroup(
                    _powerModeButtons,
                    () => (int) _powerModeFeature.GetState(),
                    "power mode");
            }
        }

        private void radioBattery_Checked(object sender, RoutedEventArgs e)
        {
            if (_isSyncingBatteryUi)
                return;

            _manualOverrideGeneration++;
            _manualBatteryChangeDuringAutomation = _isAutomationBusy;
            _autoRestorePending = false;
            ClearStatusMessage();
            CancelPendingPowerReconciliation();

            BatteryState requestedState = (BatteryState) Array.IndexOf(_batteryButtons, sender);
            try
            {
                BatteryState currentState = _batteryFeature.GetState();
                if (currentState != requestedState)
                    _batteryFeature.SetState(requestedState);

                _batteryFeatureAvailable = true;
                UpdateAutoStatus();
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not set battery mode to {0}: {1}", requestedState, exception);
                SetStatusMessage("Battery mode change failed", exception.Message);
                TryRefreshBatterySelection();
            }
        }

        private void radioBattery_Click(object sender, RoutedEventArgs e)
        {
            if (sender != radioNormalCharge || !radioNormalCharge.IsChecked.GetValueOrDefault(false) ||
                !_autoRestorePending)
                return;

            _manualOverrideGeneration++;
            _manualBatteryChangeDuringAutomation = _isAutomationBusy;
            _autoRestorePending = false;
            ClearStatusMessage();
            CancelPendingPowerReconciliation();
            UpdateAutoStatus();
        }

        private void chkAutoBatterySwitch_Click(object sender, RoutedEventArgs e)
        {
            _manualOverrideGeneration++;
            _autoSwitchEnabled = chkAutoBatterySwitch.IsChecked.GetValueOrDefault(false);
            _autoRestorePending = false;
            ClearStatusMessage();
            CancelPendingPowerReconciliation();

            try
            {
                SaveAutoSwitchPreference(_autoSwitchEnabled);
                _preferenceError = null;
                _preferenceWriteFailed = false;
                UpdateAutoStatus();
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException ||
                exception is SecurityException ||
                exception is IOException ||
                exception is ArgumentException ||
                exception is ObjectDisposedException)
            {
                Trace.TraceError("Could not save the auto-switch preference: {0}", exception);
                _preferenceError = exception.ToString();
                _preferenceWriteFailed = true;
                UpdateAutoStatus();
            }
        }

        private bool ReadAutoSwitchPreference()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AutoSwitchRegistryPath))
                {
                    if (key == null)
                        return false;

                    object value = key.GetValue(AutoSwitchRegistryValue);
                    if (value == null)
                        return false;
                    if (value is int)
                        return (int) value != 0;

                    Trace.TraceWarning("Auto-switch registry preference has an unexpected value type.");
                    return false;
                }
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException ||
                exception is SecurityException ||
                exception is IOException ||
                exception is ArgumentException)
            {
                Trace.TraceError("Could not read the auto-switch preference: {0}", exception);
                _preferenceError = exception.ToString();
                _preferenceWriteFailed = false;
                return false;
            }
        }

        private static void SaveAutoSwitchPreference(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AutoSwitchRegistryPath))
            {
                if (key == null)
                    throw new IOException("Could not create the auto-switch registry key.");

                key.SetValue(AutoSwitchRegistryValue, enabled ? 1 : 0, RegistryValueKind.DWord);
            }
        }

        private void AcPowerStatusMonitor_StatusChanged(
            object sender,
            AcPowerStatusChangedEventArgs e)
        {
            if (!_autoSwitchEnabled || !_batteryFeatureAvailable || _isClosing)
                return;

            if (_isAutomationBusy)
            {
                _reconcileAcAfterBusy = true;
                _reconcileGeneration = _manualOverrideGeneration;
                return;
            }

            ProcessAcTransitionAsync(e.CurrentStatus, _manualOverrideGeneration);
        }

        private async void ProcessAcTransitionAsync(byte acStatus, int generation)
        {
            if (_isClosing || _isAutomationBusy || generation != _manualOverrideGeneration ||
                !_autoSwitchEnabled || !_batteryFeatureAvailable)
                return;

            bool isUnplugTransition = acStatus == 0;
            BatteryState expectedState = isUnplugTransition
                ? BatteryState.Conservation
                : BatteryState.Normal;
            BatteryState targetState = isUnplugTransition
                ? BatteryState.Normal
                : BatteryState.Conservation;

            if (!isUnplugTransition && !_autoRestorePending)
                return;

            _isAutomationBusy = true;
            try
            {
                BatteryState currentState = _batteryFeature.GetState();
                if (_isClosing || generation != _manualOverrideGeneration ||
                    !_autoSwitchEnabled || !_batteryFeatureAvailable)
                    return;

                if (currentState != expectedState)
                {
                    if (!isUnplugTransition && _autoRestorePending)
                    {
                        _autoRestorePending = false;
                        ClearStatusMessage();
                    }

                    return;
                }

                _batteryFeature.SetState(targetState);
                await Task.Delay(AcPowerStatusMonitor.VerifyDelayMs);

                if (_isClosing)
                    return;

                if (generation != _manualOverrideGeneration)
                {
                    if (!_manualBatteryChangeDuringAutomation)
                        TryRefreshBatterySelection();
                    return;
                }

                BatteryState verifiedState = _batteryFeature.GetState();
                if (verifiedState != targetState)
                {
                    await Task.Delay(AcPowerStatusMonitor.VerifyRetryDelayMs);
                    if (_isClosing)
                        return;
                    if (generation != _manualOverrideGeneration)
                    {
                        if (!_manualBatteryChangeDuringAutomation)
                            TryRefreshBatterySelection();
                        return;
                    }

                    verifiedState = _batteryFeature.GetState();
                }

                if (verifiedState == targetState)
                {
                    _batteryFeatureAvailable = true;
                    SetBatterySelection(verifiedState);
                    if (isUnplugTransition)
                    {
                        _autoRestorePending = true;
                        ClearStatusMessage();
                    }
                    else
                    {
                        _autoRestorePending = false;
                        ClearStatusMessage();
                    }

                    UpdateAutoStatus();
                }
                else
                {
                    _autoRestorePending = false;
                    SetBatterySelection(verifiedState);
                    SetStatusMessage(
                        "Auto: Check mode",
                        "The battery mode did not match the requested automatic change. Check the selected mode manually.");
                }
            }
            catch (Exception exception)
            {
                Trace.TraceError(
                    "Automatic battery mode change to {0} failed: {1}",
                    targetState,
                    exception);
                _autoRestorePending = false;
                if (_isClosing)
                    return;

                SetStatusMessage(
                    isUnplugTransition ? "Auto-switch failed" : "Auto-restore failed",
                    exception.ToString());
                TryRefreshBatterySelection();
            }
            finally
            {
                _isAutomationBusy = false;
                _manualBatteryChangeDuringAutomation = false;
                ScheduleDeferredAcReconciliation();
            }
        }

        private void ScheduleDeferredAcReconciliation()
        {
            if (!_reconcileAcAfterBusy || _isClosing)
                return;

            int generation = _reconcileGeneration;
            _reconcileAcAfterBusy = false;
            if (generation != _manualOverrideGeneration || !_autoSwitchEnabled ||
                !_batteryFeatureAvailable || _acPowerStatusMonitor == null)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing || generation != _manualOverrideGeneration ||
                    !_autoSwitchEnabled || !_batteryFeatureAvailable ||
                    _acPowerStatusMonitor == null)
                    return;

                byte currentStatus;
                if (!_acPowerStatusMonitor.TryGetCurrentStatus(out currentStatus) ||
                    (currentStatus != 0 && currentStatus != 1))
                    return;

                ProcessAcTransitionAsync(currentStatus, generation);
            }));
        }

        private void CancelPendingPowerReconciliation()
        {
            _reconcileAcAfterBusy = false;
            if (_acPowerStatusMonitor != null)
                _acPowerStatusMonitor.CancelPendingCheckAndRefreshBaseline();
        }

        private void TryRefreshBatterySelection()
        {
            if (_isClosing)
                return;

            try
            {
                BatteryState state = _batteryFeature.GetState();
                _batteryFeatureAvailable = true;
                SetControlsEnabled(_batteryButtons, true);
                chkAutoBatterySwitch.IsEnabled = _powerMonitoringAvailable;
                SetBatterySelection(state);
            }
            catch (Exception exception)
            {
                Trace.TraceWarning("Could not resynchronize battery mode controls: {0}", exception);
            }
        }

        private void SetStatusMessage(string message, string toolTip)
        {
            _statusMessage = message;
            _statusToolTip = toolTip;
            UpdateAutoStatus();
        }

        private void ClearStatusMessage()
        {
            _statusMessage = null;
            _statusToolTip = null;
            UpdateAutoStatus();
        }

        private void UpdateAutoStatus()
        {
            if (_statusMessage != null)
            {
                txtBatteryAutoStatus.Text = _statusMessage;
                txtBatteryAutoStatus.ToolTip = _statusToolTip;
                txtBatteryAutoStatus.Visibility = Visibility.Visible;
                return;
            }

            if (_autoRestorePending)
            {
                txtBatteryAutoStatus.Text = "Auto: Normal (keep open)";
                txtBatteryAutoStatus.ToolTip = AutoStatusToolTip;
                txtBatteryAutoStatus.Visibility = Visibility.Visible;
                return;
            }

            if (_preferenceError != null)
            {
                txtBatteryAutoStatus.Text = _preferenceWriteFailed
                    ? "Not saved (session only)"
                    : "Auto setting unavailable";
                txtBatteryAutoStatus.ToolTip = _preferenceWriteFailed
                    ? "The auto-switch preference could not be saved. The current choice applies only for this session. " +
                      _preferenceError
                    : "The saved auto-switch preference could not be read. Auto-switch is off for this session. " +
                      _preferenceError;
                txtBatteryAutoStatus.Visibility = Visibility.Visible;
                return;
            }

            txtBatteryAutoStatus.Text = string.Empty;
            txtBatteryAutoStatus.ToolTip = null;
            txtBatteryAutoStatus.Visibility = Visibility.Collapsed;
        }

        private void radioAlwaysOnUsb_Checked(object sender, RoutedEventArgs e)
        {
            if (_isSyncingNonBatteryUi)
                return;

            int index = Array.IndexOf(_alwaysOnUsbButtons, sender);
            if (index < 0)
                return;

            AlwaysOnUsbState requestedState = (AlwaysOnUsbState) index;
            try
            {
                _alwaysOnUsbFeature.SetState(requestedState);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not set Always on USB to {0}: {1}", requestedState, exception);
                TryResyncRadioGroup(
                    _alwaysOnUsbButtons,
                    () => (int) _alwaysOnUsbFeature.GetState(),
                    "Always on USB");
            }
        }

        private void chkOverDrive_Checked(object sender, RoutedEventArgs e)
        {
            if (_isSyncingNonBatteryUi)
                return;

            var state = chkOverDrive.IsChecked.GetValueOrDefault(false)
                ? OverDriveState.On
                : OverDriveState.Off;
            try
            {
                _overDriveFeature.SetState(state);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not set Over Drive to {0}: {1}", state, exception);
                TryResyncCheckBox(
                    chkOverDrive,
                    () => _overDriveFeature.GetState() == OverDriveState.On,
                    "Over Drive");
            }
        }

        private void chkTouchpadLock_Checked(object sender, RoutedEventArgs e)
        {
            if (_isSyncingNonBatteryUi)
                return;

            var state = chkTouchpadLock.IsChecked.GetValueOrDefault(false)
                ? TouchpadLockState.On
                : TouchpadLockState.Off;
            try
            {
                _touchpadLockFeature.SetState(state);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not set Touchpad Lock to {0}: {1}", state, exception);
                TryResyncCheckBox(
                    chkTouchpadLock,
                    () => _touchpadLockFeature.GetState() == TouchpadLockState.On,
                    "Touchpad Lock");
            }
        }

        private void chkFnLock_Checked(object sender, RoutedEventArgs e)
        {
            if (_isSyncingNonBatteryUi)
                return;

            var state = chkFnLock.IsChecked.GetValueOrDefault(false)
                ? FnLockState.On
                : FnLockState.Off;
            try
            {
                _fnLockFeature.SetState(state);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not set Fn Lock to {0}: {1}", state, exception);
                TryResyncCheckBox(
                    chkFnLock,
                    () => _fnLockFeature.GetState() == FnLockState.On,
                    "Fn Lock");
            }
        }
    }
}