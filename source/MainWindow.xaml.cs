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
        private AlwaysOnUsbFeature _alwaysOnUsbFeature;
        private readonly RadioButton[] _batteryButtons;
        private BatteryFeature _batteryFeature;
        private readonly RadioButton[] _powerModeButtons;
        private readonly PowerModeFeature _powerModeFeature = new PowerModeFeature();
        private FnLockFeature _fnLockFeature;
        private readonly OverDriveFeature _overDriveFeature = new OverDriveFeature();
        private readonly TouchpadLockFeature _touchpadLockFeature = new TouchpadLockFeature();
        private AcPowerStatusMonitor _acPowerStatusMonitor;
        private HwndSource _windowSizingHwndSource;
        private bool _autoSwitchEnabled;
        private bool _batteryOverrideEnabled;
        private bool _autoRestorePending;
        private bool _isOverrideLockActive;
        private bool _overrideWriteFailedLatched;
        private bool _batteryFeatureAvailable;
        private BatteryState? _lastKnownBatteryState;
        private bool _powerMonitoringAvailable;
        private bool _isSyncingBatteryUi;
        private bool _isSyncingNonBatteryUi;
        private bool _isAutomationBusy;
        private bool _manualBatteryChangeDuringAutomation;
        private bool _reconcilePowerAfterBusy;
        private bool _reconcilePendingAcChanged;
        private bool _reconcilePendingAllowProbe;
        private bool _isSettingsDialogOpen;
        private bool _overrideEnabledWhileSettingsOpen;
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

        private const string AutoStatusToolTip =
            "Switched from Conservation to Normal on unplug. Keep LenovoController-Next open (or minimized) " +
            "to auto-restore Conservation on AC; closing the app leaves Normal active.";
        private const string OverrideActiveToolTip =
            "Battery Override is active above 76% on AC. Disable Override in Settings to select Normal or Rapid Charge.";
        private const string OverrideLockedModeToolTip =
            "Locked by Battery Override (>76% on AC). Disable Override in Settings to change.";

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ThemeManager.SetWindowCloak(this, true);
            ThemeManager.ApplyWindowTitleBarTheme(this);

            IntPtr windowHandle = new WindowInteropHelper(this).Handle;
            _windowSizingHwndSource = HwndSource.FromHwnd(windowHandle);
            if (_windowSizingHwndSource != null)
                _windowSizingHwndSource.AddHook(WindowSizingWindowProc);

            _acPowerStatusMonitor = new AcPowerStatusMonitor(Dispatcher);
            _acPowerStatusMonitor.PowerSnapshotChanged += AcPowerStatusMonitor_PowerSnapshotChanged;
            _powerMonitoringAvailable = windowHandle != IntPtr.Zero && _windowSizingHwndSource != null;
            if (!_powerMonitoringAvailable)
            {
                _autoSwitchEnabled = false;
                _isOverrideLockActive = false;
                chkAutoBatterySwitch.IsChecked = false;
                ApplyBatteryButtonsEnabledState();
                SetStatusMessage("Auto-switch unavailable", "Could not attach to the window message source.");
                return;
            }

            if (!SyncPowerMonitoringState())
                return;

            if (_batteryOverrideEnabled)
            {
                UpdateOverrideLockFromCurrentSnapshot(_lastKnownBatteryState);
            }
            else
            {
                _isOverrideLockActive = false;
                ApplyBatteryButtonsEnabledState();
                UpdateAutoStatus();
            }

            Dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(() =>
                {
                    if (_isClosing || !_powerMonitoringAvailable || _acPowerStatusMonitor == null)
                        return;

                    if (!_batteryOverrideEnabled && _batteryFeatureAvailable)
                        return;

                    if (!_autoSwitchEnabled && !_batteryOverrideEnabled)
                        return;

                    PowerSnapshot snapshot;
                    if (_acPowerStatusMonitor.TryGetCurrentPowerSnapshot(out snapshot))
                    {
                        EvaluateBatteryAutomationAsync(
                            snapshot,
                            false,
                            _manualOverrideGeneration,
                            true);
                    }
                }));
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
            _isOverrideLockActive = false;
            _reconcilePowerAfterBusy = false;
            _reconcilePendingAcChanged = false;
            _reconcilePendingAllowProbe = false;

            if (_acPowerStatusMonitor != null)
            {
                _acPowerStatusMonitor.PowerSnapshotChanged -= AcPowerStatusMonitor_PowerSnapshotChanged;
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
            _batteryOverrideEnabled = BatteryAutomationPolicy.ReadForceConservationAbove76();
            chkAutoBatterySwitch.IsChecked = _autoSwitchEnabled;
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
                        AlwaysOnUsbState state = TryGetAlwaysOnUsbFeature().GetState();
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
                        bool isChecked = TryGetFnLockFeature().GetState() == FnLockState.On;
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

        private BatteryFeature TryGetBatteryFeature()
        {
            if (_batteryFeature == null)
                _batteryFeature = new BatteryFeature();

            return _batteryFeature;
        }

        private AlwaysOnUsbFeature TryGetAlwaysOnUsbFeature()
        {
            if (_alwaysOnUsbFeature == null)
                _alwaysOnUsbFeature = new AlwaysOnUsbFeature();

            return _alwaysOnUsbFeature;
        }

        private FnLockFeature TryGetFnLockFeature()
        {
            if (_fnLockFeature == null)
                _fnLockFeature = new FnLockFeature();

            return _fnLockFeature;
        }

        private void ApplyBatteryButtonsEnabledState()
        {
            if (!_batteryFeatureAvailable)
            {
                DisableControls(_batteryButtons);
                chkAutoBatterySwitch.IsEnabled = false;
                radioNormalCharge.ToolTip = null;
                radioRapidCharge.ToolTip = null;
                return;
            }

            chkAutoBatterySwitch.IsEnabled = _powerMonitoringAvailable;
            if (_isOverrideLockActive)
            {
                radioConservation.IsEnabled = true;
                radioNormalCharge.IsEnabled = false;
                radioRapidCharge.IsEnabled = false;
                radioNormalCharge.ToolTip = OverrideLockedModeToolTip;
                radioRapidCharge.ToolTip = OverrideLockedModeToolTip;
                return;
            }

            radioNormalCharge.ToolTip = null;
            radioRapidCharge.ToolTip = null;
            SetControlsEnabled(_batteryButtons, true);
        }

        private void UpdateOverrideLockFromCurrentSnapshot(BatteryState? hardwareState)
        {
            PowerSnapshot snapshot;
            if (_acPowerStatusMonitor == null ||
                !_acPowerStatusMonitor.TryGetCurrentPowerSnapshot(out snapshot))
            {
                _isOverrideLockActive = false;
                ApplyBatteryButtonsEnabledState();
                UpdateAutoStatus();
                return;
            }

            UpdateOverrideLockState(hardwareState, snapshot, true);
        }

        private void UpdateOverrideLockState(
            BatteryState? hardwareState,
            PowerSnapshot snapshot,
            bool hasSnapshot)
        {
            if (!hasSnapshot)
            {
                _isOverrideLockActive = false;
                ApplyBatteryButtonsEnabledState();
                UpdateAutoStatus();
                return;
            }

            _isOverrideLockActive = BatteryAutomationPolicy.ShouldLockNonConservationModes(
                _batteryOverrideEnabled,
                _batteryFeatureAvailable,
                hardwareState,
                snapshot.AcLineStatus,
                snapshot.BatteryLifePercent,
                _overrideWriteFailedLatched);
            ApplyBatteryButtonsEnabledState();
            UpdateAutoStatus();
        }

        private void RefreshBatteryState()
        {
            if (_isAutomationBusy)
                return;

            _overrideWriteFailedLatched = false;
            try
            {
                BatteryState state = TryGetBatteryFeature().GetState();
                _batteryFeatureAvailable = true;
                _lastKnownBatteryState = state;
                SetBatterySelection(state);

                if (_autoRestorePending && state != BatteryState.Normal)
                {
                    _autoRestorePending = false;
                    ClearStatusMessage();
                }

                if (_powerMonitoringAvailable)
                    ClearStatusMessage();

                UpdateOverrideLockFromCurrentSnapshot(state);
            }
            catch (Exception exception)
            {
                Trace.TraceInformation("Could not refresh battery mode: " + exception);
                _batteryFeatureAvailable = false;
                _lastKnownBatteryState = null;
                _isOverrideLockActive = false;
                _autoRestorePending = false;
                ApplyBatteryButtonsEnabledState();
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

        private bool SyncPowerMonitoringState()
        {
            if (_isClosing || _acPowerStatusMonitor == null)
                return false;

            bool shouldMonitor = _autoSwitchEnabled || _batteryOverrideEnabled;
            if (!shouldMonitor)
            {
                _acPowerStatusMonitor.Stop();
                return true;
            }

            if (!_powerMonitoringAvailable)
                return false;

            if (_acPowerStatusMonitor.IsRunning)
                return true;

            try
            {
                IntPtr windowHandle = new WindowInteropHelper(this).Handle;
                _acPowerStatusMonitor.Start(windowHandle);
                return true;
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not start AC power monitoring: {0}", exception);
                _powerMonitoringAvailable = false;
                _autoSwitchEnabled = false;
                _isOverrideLockActive = false;
                chkAutoBatterySwitch.IsChecked = false;
                ApplyBatteryButtonsEnabledState();
                SetStatusMessage("Auto-switch unavailable", exception.Message);
                return false;
            }
        }

        private void btnSettings_Click(object sender, RoutedEventArgs e)
        {
            _isSettingsDialogOpen = true;
            _overrideEnabledWhileSettingsOpen = _batteryOverrideEnabled;
            var settingsWindow = new SettingsWindow
            {
                Owner = this
            };
            Action<bool> overrideChangedHandler = enabled =>
            {
                _overrideEnabledWhileSettingsOpen = enabled;
            };
            settingsWindow.ForceConservationAbove76Changed += overrideChangedHandler;
            try
            {
                settingsWindow.ShowDialog();
            }
            finally
            {
                settingsWindow.ForceConservationAbove76Changed -= overrideChangedHandler;
                _isSettingsDialogOpen = false;
            }

            bool updatedOverrideEnabled = BatteryAutomationPolicy.ReadForceConservationAbove76();
            if (updatedOverrideEnabled != _batteryOverrideEnabled)
            {
                _batteryOverrideEnabled = updatedOverrideEnabled;
                _overrideWriteFailedLatched = false;
                _manualOverrideGeneration++;
                ClearStatusMessage();

                if (!_batteryOverrideEnabled)
                {
                    _isOverrideLockActive = false;
                    SyncPowerMonitoringState();
                    ApplyBatteryButtonsEnabledState();
                    UpdateAutoStatus();
                }
                else if (SyncPowerMonitoringState())
                {
                    if (_isAutomationBusy)
                    {
                        _reconcilePowerAfterBusy = true;
                        _reconcilePendingAllowProbe = true;
                        _reconcileGeneration = _manualOverrideGeneration;
                    }
                    else if (_powerMonitoringAvailable && _acPowerStatusMonitor != null)
                    {
                        PowerSnapshot snapshot;
                        if (_acPowerStatusMonitor.TryGetCurrentPowerSnapshot(out snapshot))
                        {
                            EvaluateBatteryAutomationAsync(
                                snapshot,
                                false,
                                _manualOverrideGeneration,
                                true);
                        }
                    }
                }
            }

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
            _overrideWriteFailedLatched = false;
            _isOverrideLockActive = false;
            ClearStatusMessage();
            CancelPendingPowerReconciliation();

            BatteryState requestedState = (BatteryState) Array.IndexOf(_batteryButtons, sender);
            try
            {
                BatteryFeature batteryFeature = TryGetBatteryFeature();
                BatteryState currentState = batteryFeature.GetState();
                if (currentState != requestedState)
                    batteryFeature.SetState(requestedState);

                _batteryFeatureAvailable = true;
                _lastKnownBatteryState = requestedState;
                UpdateOverrideLockFromCurrentSnapshot(requestedState);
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
            _overrideWriteFailedLatched = false;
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

            if (!SyncPowerMonitoringState())
                return;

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

        private void AcPowerStatusMonitor_PowerSnapshotChanged(
            object sender,
            PowerSnapshotChangedEventArgs e)
        {
            if (_isClosing)
                return;

            if (e.AcChanged || e.IsResume)
                _overrideWriteFailedLatched = false;

            bool overrideSuppressed = _isSettingsDialogOpen && !_overrideEnabledWhileSettingsOpen;
            bool effectiveOverrideEnabled = _batteryOverrideEnabled && !overrideSuppressed;

            if (!_autoSwitchEnabled && !effectiveOverrideEnabled)
            {
                if (overrideSuppressed)
                    return;

                _isOverrideLockActive = false;
                ApplyBatteryButtonsEnabledState();
                UpdateAutoStatus();
                return;
            }

            if (_isAutomationBusy)
            {
                _reconcilePowerAfterBusy = true;
                _reconcilePendingAcChanged = _reconcilePendingAcChanged || e.AcChanged;
                _reconcilePendingAllowProbe = _reconcilePendingAllowProbe || e.AcChanged || e.IsResume;
                _reconcileGeneration = _manualOverrideGeneration;
                return;
            }

            bool allowBatteryProbe = e.AcChanged || e.IsResume;
            EvaluateBatteryAutomationAsync(
                e.Snapshot,
                e.AcChanged,
                _manualOverrideGeneration,
                allowBatteryProbe);
        }

        private async void EvaluateBatteryAutomationAsync(
            PowerSnapshot snapshot,
            bool acChanged,
            int generation,
            bool allowBatteryProbe)
        {
            if (_isClosing || _isAutomationBusy || generation != _manualOverrideGeneration)
                return;

            bool overrideSuppressed = _isSettingsDialogOpen && !_overrideEnabledWhileSettingsOpen;
            bool effectiveOverrideEnabled = _batteryOverrideEnabled && !overrideSuppressed;

            if (!_autoSwitchEnabled && !effectiveOverrideEnabled)
            {
                if (overrideSuppressed)
                    return;

                _isOverrideLockActive = false;
                ApplyBatteryButtonsEnabledState();
                UpdateAutoStatus();
                return;
            }

            if (!_batteryFeatureAvailable && !allowBatteryProbe)
                return;

            bool needsColdBootProbe = !_batteryFeatureAvailable && allowBatteryProbe;

            if (!needsColdBootProbe &&
                snapshot.AcLineStatus != AcPowerStatusMonitor.AcLineOffline &&
                snapshot.AcLineStatus != AcPowerStatusMonitor.AcLineOnline)
            {
                if (!overrideSuppressed)
                {
                    _isOverrideLockActive = false;
                    ApplyBatteryButtonsEnabledState();
                    UpdateAutoStatus();
                }

                return;
            }

            bool overrideEligible = BatteryAutomationPolicy.IsOverrideEligible(
                effectiveOverrideEnabled,
                snapshot.AcLineStatus,
                snapshot.BatteryLifePercent);

            if (!needsColdBootProbe &&
                snapshot.AcLineStatus == AcPowerStatusMonitor.AcLineOnline &&
                (!overrideEligible || _overrideWriteFailedLatched) &&
                (!_autoSwitchEnabled || !_autoRestorePending))
            {
                if (!overrideSuppressed)
                {
                    _isOverrideLockActive = false;
                    ApplyBatteryButtonsEnabledState();
                    UpdateAutoStatus();
                }

                return;
            }

            if (!needsColdBootProbe &&
                snapshot.AcLineStatus == AcPowerStatusMonitor.AcLineOffline &&
                (!_autoSwitchEnabled || !acChanged))
            {
                if (!overrideSuppressed)
                {
                    _isOverrideLockActive = false;
                    ApplyBatteryButtonsEnabledState();
                    UpdateAutoStatus();
                }

                return;
            }

            _isAutomationBusy = true;
            BatteryAutomationReason decisionReason = BatteryAutomationReason.None;
            BatteryState? attemptedTarget = null;
            try
            {
                bool wasBatteryFeatureUnavailable = !_batteryFeatureAvailable;
                BatteryFeature batteryFeature = TryGetBatteryFeature();
                BatteryState currentState = batteryFeature.GetState();
                _batteryFeatureAvailable = true;
                _lastKnownBatteryState = currentState;

                if (wasBatteryFeatureUnavailable && _powerMonitoringAvailable)
                    ClearStatusMessage();

                if (_isClosing || generation != _manualOverrideGeneration)
                    return;

                BatteryAutomationDecision decision = BatteryAutomationPolicy.Evaluate(
                    effectiveOverrideEnabled,
                    _autoSwitchEnabled,
                    _autoRestorePending,
                    _overrideWriteFailedLatched,
                    snapshot.AcLineStatus,
                    snapshot.BatteryLifePercent,
                    acChanged,
                    currentState);

                decisionReason = decision.Reason;
                attemptedTarget = decision.TargetState;

                if (!decision.TargetState.HasValue)
                {
                    if (_autoRestorePending != decision.AutoRestorePending)
                    {
                        _autoRestorePending = decision.AutoRestorePending;
                        if (!_autoRestorePending)
                            ClearStatusMessage();
                    }

                    SetBatterySelection(currentState);
                    if (overrideSuppressed)
                    {
                        if (wasBatteryFeatureUnavailable)
                        {
                            ApplyBatteryButtonsEnabledState();
                            UpdateAutoStatus();
                        }
                    }
                    else
                    {
                        UpdateOverrideLockState(currentState, snapshot, true);
                    }

                    return;
                }

                BatteryState targetState = decision.TargetState.Value;
                batteryFeature.SetState(targetState);
                await Task.Delay(AcPowerStatusMonitor.VerifyDelayMs);

                if (_isClosing)
                    return;

                if (generation != _manualOverrideGeneration)
                {
                    if (!_manualBatteryChangeDuringAutomation)
                        TryRefreshBatterySelection();
                    return;
                }

                BatteryState verifiedState = batteryFeature.GetState();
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

                    verifiedState = batteryFeature.GetState();
                }

                _batteryFeatureAvailable = true;
                _lastKnownBatteryState = verifiedState;
                SetBatterySelection(verifiedState);

                if (verifiedState == targetState)
                {
                    _autoRestorePending = decision.AutoRestorePending;
                    if (decisionReason == BatteryAutomationReason.OverrideAbove76)
                        _overrideWriteFailedLatched = false;

                    ClearStatusMessage();
                    if (!overrideSuppressed)
                        UpdateOverrideLockState(verifiedState, snapshot, true);
                    else if (wasBatteryFeatureUnavailable)
                        ApplyBatteryButtonsEnabledState();
                }
                else
                {
                    _autoRestorePending = false;
                    if (decisionReason == BatteryAutomationReason.OverrideAbove76)
                    {
                        _overrideWriteFailedLatched = true;
                        _isOverrideLockActive = false;
                        ApplyBatteryButtonsEnabledState();
                        SetStatusMessage(
                            "Override failed",
                            "Battery mode did not switch to Conservation above 76% on AC. Check the selected mode manually.");
                    }
                    else
                    {
                        if (!overrideSuppressed)
                            UpdateOverrideLockState(verifiedState, snapshot, true);
                        SetStatusMessage(
                            "Auto: Check mode",
                            "The battery mode did not match the requested automatic change. Check the selected mode manually.");
                    }
                }
            }
            catch (Exception exception)
            {
                Trace.TraceError(
                    "Automatic battery mode evaluation ({0}, target: {1}) failed: {2}",
                    decisionReason,
                    attemptedTarget.HasValue ? attemptedTarget.Value.ToString() : "none",
                    exception);

                if (decisionReason == BatteryAutomationReason.OverrideAbove76)
                {
                    _overrideWriteFailedLatched = true;
                    _isOverrideLockActive = false;
                }

                if (attemptedTarget.HasValue)
                    _autoRestorePending = false;

                if (_isClosing)
                    return;

                if (decisionReason == BatteryAutomationReason.OverrideAbove76)
                {
                    ApplyBatteryButtonsEnabledState();
                    SetStatusMessage("Override failed", exception.Message);
                    TryRefreshBatterySelection();
                }
                else if (decisionReason == BatteryAutomationReason.AutoSwitchUnplug)
                {
                    SetStatusMessage("Auto-switch failed", exception.ToString());
                    TryRefreshBatterySelection();
                }
                else if (decisionReason == BatteryAutomationReason.AutoSwitchRestore)
                {
                    SetStatusMessage("Auto-restore failed", exception.ToString());
                    TryRefreshBatterySelection();
                }
                else
                {
                    _batteryFeatureAvailable = false;
                    _lastKnownBatteryState = null;
                    _isOverrideLockActive = false;
                    ApplyBatteryButtonsEnabledState();
                    SetStatusMessage("Battery mode unavailable", exception.Message);
                }
            }
            finally
            {
                _isAutomationBusy = false;
                _manualBatteryChangeDuringAutomation = false;
                ScheduleDeferredPowerReconciliation();
            }
        }

        private void ScheduleDeferredPowerReconciliation()
        {
            if (!_reconcilePowerAfterBusy || _isClosing)
                return;

            int generation = _reconcileGeneration;
            bool acChanged = _reconcilePendingAcChanged;
            bool allowProbe = _reconcilePendingAllowProbe || acChanged;
            _reconcilePowerAfterBusy = false;
            _reconcilePendingAcChanged = false;
            _reconcilePendingAllowProbe = false;
            if (generation != _manualOverrideGeneration ||
                (!_autoSwitchEnabled && !_batteryOverrideEnabled) ||
                _acPowerStatusMonitor == null)
            {
                return;
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_isClosing || generation != _manualOverrideGeneration ||
                    (!_autoSwitchEnabled && !_batteryOverrideEnabled) ||
                    _acPowerStatusMonitor == null)
                {
                    return;
                }

                PowerSnapshot snapshot;
                if (!_acPowerStatusMonitor.TryGetCurrentPowerSnapshot(out snapshot))
                    return;

                EvaluateBatteryAutomationAsync(snapshot, acChanged, generation, allowProbe);
            }));
        }

        private void CancelPendingPowerReconciliation()
        {
            _reconcilePowerAfterBusy = false;
            _reconcilePendingAcChanged = false;
            _reconcilePendingAllowProbe = false;
            if (_acPowerStatusMonitor != null)
                _acPowerStatusMonitor.CancelPendingCheckAndRefreshBaseline();
        }

        private void TryRefreshBatterySelection()
        {
            if (_isClosing)
                return;

            try
            {
                BatteryState state = TryGetBatteryFeature().GetState();
                _batteryFeatureAvailable = true;
                _lastKnownBatteryState = state;
                SetBatterySelection(state);
                UpdateOverrideLockFromCurrentSnapshot(state);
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

            if (_isOverrideLockActive)
            {
                txtBatteryAutoStatus.Text = "Override active (>76%)";
                txtBatteryAutoStatus.ToolTip = OverrideActiveToolTip;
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
                TryGetAlwaysOnUsbFeature().SetState(requestedState);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not set Always on USB to {0}: {1}", requestedState, exception);
                TryResyncRadioGroup(
                    _alwaysOnUsbButtons,
                    () => (int) TryGetAlwaysOnUsbFeature().GetState(),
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
                TryGetFnLockFeature().SetState(state);
            }
            catch (Exception exception)
            {
                Trace.TraceError("Could not set Fn Lock to {0}: {1}", state, exception);
                TryResyncCheckBox(
                    chkFnLock,
                    () => TryGetFnLockFeature().GetState() == FnLockState.On,
                    "Fn Lock");
            }
        }
    }
}