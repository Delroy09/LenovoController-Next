using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LenovoController
{
    internal struct PowerSnapshot
    {
        internal PowerSnapshot(byte acLineStatus, byte batteryLifePercent)
        {
            AcLineStatus = acLineStatus;
            BatteryLifePercent = batteryLifePercent;
        }

        internal byte AcLineStatus { get; private set; }
        internal byte BatteryLifePercent { get; private set; }
    }

    internal sealed class AcPowerStatusChangedEventArgs : EventArgs
    {
        internal AcPowerStatusChangedEventArgs(byte currentStatus)
        {
            CurrentStatus = currentStatus;
        }

        internal byte CurrentStatus { get; private set; }
    }

    internal sealed class PowerSnapshotChangedEventArgs : EventArgs
    {
        internal PowerSnapshotChangedEventArgs(
            PowerSnapshot snapshot,
            byte previousAcLineStatus,
            bool acChanged,
            bool batteryPercentChanged,
            bool isResume)
        {
            Snapshot = snapshot;
            PreviousAcLineStatus = previousAcLineStatus;
            AcChanged = acChanged;
            BatteryPercentChanged = batteryPercentChanged;
            IsResume = isResume;
        }

        internal PowerSnapshot Snapshot { get; private set; }
        internal byte PreviousAcLineStatus { get; private set; }
        internal bool AcChanged { get; private set; }
        internal bool BatteryPercentChanged { get; private set; }
        internal bool IsResume { get; private set; }
    }

    internal sealed class AcPowerStatusMonitor : IDisposable
    {
        internal const int AcDebounceMs = 750;
        internal const int ResumeDebounceMs = 1500;
        internal const int VerifyDelayMs = 200;
        internal const int VerifyRetryDelayMs = 250;
        internal const byte AcLineOffline = 0;
        internal const byte AcLineOnline = 1;
        internal const byte AcLineUnknown = 255;
        internal const byte BatteryPercentUnknown = 255;

        private const int WmPowerBroadcast = 0x0218;
        private const int PbtApmResumeSuspend = 0x0007;
        private const int PbtApmPowerStatusChange = 0x000A;
        private const int PbtApmResumeAutomatic = 0x0012;
        private const int PbtPowerSettingChange = 0x8013;
        private const int DeviceNotifyWindowHandle = 0;

        private static readonly Guid AcDcPowerSource =
            new Guid("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");
        private static readonly Guid BatteryPercentageRemaining =
            new Guid("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1");

        private readonly DispatcherTimer _debounceTimer;
        private HwndSource _source;
        private IntPtr _notificationHandle;
        private IntPtr _batteryPercentNotificationHandle;
        private long _debounceDeadlineTicks;
        private byte? _lastKnownAcStatus;
        private byte? _lastKnownBatteryPercent;
        private bool _awaitingInitialAcNotification;
        private bool _awaitingInitialBatteryPercentNotification;
        private bool _pendingResume;
        private bool _isDisposed;

        internal AcPowerStatusMonitor(Dispatcher dispatcher)
        {
            _debounceTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            _debounceTimer.Tick += DebounceTimer_Tick;
        }

        internal event EventHandler<AcPowerStatusChangedEventArgs> StatusChanged;
        internal event EventHandler<PowerSnapshotChangedEventArgs> PowerSnapshotChanged;

        internal void Start(IntPtr windowHandle)
        {
            if (_isDisposed)
                throw new ObjectDisposedException("AcPowerStatusMonitor");
            if (_source != null)
                return;
            if (windowHandle == IntPtr.Zero)
                throw new InvalidOperationException("The window handle is not available.");

            _source = HwndSource.FromHwnd(windowHandle);
            if (_source == null)
                throw new InvalidOperationException("Could not attach to the window message source.");

            _source.AddHook(WindowProc);
            RefreshBaseline();

            Guid acGuid = AcDcPowerSource;
            _awaitingInitialAcNotification = true;
            _notificationHandle = RegisterPowerSettingNotification(
                windowHandle,
                ref acGuid,
                DeviceNotifyWindowHandle);

            if (_notificationHandle == IntPtr.Zero)
            {
                _awaitingInitialAcNotification = false;
                Trace.TraceWarning(
                    "Could not register for AC power notifications. Win32 error: {0}",
                    Marshal.GetLastWin32Error());
            }

            Guid batteryPercentGuid = BatteryPercentageRemaining;
            _awaitingInitialBatteryPercentNotification = true;
            _batteryPercentNotificationHandle = RegisterPowerSettingNotification(
                windowHandle,
                ref batteryPercentGuid,
                DeviceNotifyWindowHandle);

            if (_batteryPercentNotificationHandle == IntPtr.Zero)
            {
                _awaitingInitialBatteryPercentNotification = false;
                Trace.TraceWarning(
                    "Could not register for battery percentage notifications. Win32 error: {0}",
                    Marshal.GetLastWin32Error());
            }
        }

        internal void CancelPendingCheckAndRefreshBaseline()
        {
            _debounceTimer.Stop();
            _debounceDeadlineTicks = 0;
            _pendingResume = false;
            RefreshBaseline();
        }

        internal bool TryGetCurrentStatus(out byte status)
        {
            PowerSnapshot snapshot;
            if (!TryGetCurrentPowerSnapshot(out snapshot))
            {
                status = AcLineUnknown;
                return false;
            }

            status = snapshot.AcLineStatus;
            return true;
        }

        internal bool TryGetCurrentPowerSnapshot(out PowerSnapshot snapshot)
        {
            return TryReadPowerSnapshot(out snapshot);
        }

        public void Dispose()
        {
            if (_isDisposed)
                return;

            _isDisposed = true;
            _debounceTimer.Stop();
            _debounceTimer.Tick -= DebounceTimer_Tick;

            if (_notificationHandle != IntPtr.Zero)
            {
                if (!UnregisterPowerSettingNotification(_notificationHandle))
                {
                    Trace.TraceWarning(
                        "Could not unregister AC power notifications. Win32 error: {0}",
                        Marshal.GetLastWin32Error());
                }

                _notificationHandle = IntPtr.Zero;
            }

            if (_batteryPercentNotificationHandle != IntPtr.Zero)
            {
                if (!UnregisterPowerSettingNotification(_batteryPercentNotificationHandle))
                {
                    Trace.TraceWarning(
                        "Could not unregister battery percentage notifications. Win32 error: {0}",
                        Marshal.GetLastWin32Error());
                }

                _batteryPercentNotificationHandle = IntPtr.Zero;
            }

            if (_source != null)
            {
                _source.RemoveHook(WindowProc);
                _source = null;
            }
        }

        private static bool TryReadPowerSnapshot(out PowerSnapshot snapshot)
        {
            SystemPowerStatus powerStatus;
            if (!GetSystemPowerStatus(out powerStatus))
            {
                Trace.TraceWarning(
                    "Could not read AC power status. Win32 error: {0}",
                    Marshal.GetLastWin32Error());
                snapshot = new PowerSnapshot(AcLineUnknown, BatteryPercentUnknown);
                return false;
            }

            snapshot = new PowerSnapshot(powerStatus.ACLineStatus, powerStatus.BatteryLifePercent);
            return true;
        }

        private void RefreshBaseline()
        {
            PowerSnapshot snapshot;
            if (!TryReadPowerSnapshot(out snapshot))
                return;

            if (snapshot.AcLineStatus == AcLineOffline || snapshot.AcLineStatus == AcLineOnline)
                _lastKnownAcStatus = snapshot.AcLineStatus;
            if (snapshot.BatteryLifePercent <= 100)
                _lastKnownBatteryPercent = snapshot.BatteryLifePercent;
        }

        private IntPtr WindowProc(
            IntPtr hwnd,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (_isDisposed || message != WmPowerBroadcast)
                return IntPtr.Zero;

            int powerEvent = unchecked((int) wParam.ToInt64());
            if (powerEvent == PbtPowerSettingChange)
            {
                if (lParam == IntPtr.Zero)
                    return IntPtr.Zero;

                Guid powerSetting;
                try
                {
                    var setting = (PowerBroadcastSetting) Marshal.PtrToStructure(
                        lParam,
                        typeof(PowerBroadcastSetting));
                    powerSetting = setting.PowerSetting;
                }
                catch (Exception exception)
                {
                    Trace.TraceWarning("Could not read a power notification: {0}", exception);
                    return IntPtr.Zero;
                }

                if (powerSetting == AcDcPowerSource)
                {
                    if (_awaitingInitialAcNotification)
                    {
                        _awaitingInitialAcNotification = false;
                        RefreshBaseline();
                        return IntPtr.Zero;
                    }

                    ScheduleDebounce(AcDebounceMs);
                }
                else if (powerSetting == BatteryPercentageRemaining)
                {
                    if (_awaitingInitialBatteryPercentNotification)
                    {
                        _awaitingInitialBatteryPercentNotification = false;
                        RefreshBaseline();
                        return IntPtr.Zero;
                    }

                    ScheduleDebounce(AcDebounceMs);
                }
            }
            else if (powerEvent == PbtApmPowerStatusChange)
            {
                if (!_awaitingInitialAcNotification || !_awaitingInitialBatteryPercentNotification)
                    ScheduleDebounce(AcDebounceMs);
            }
            else if (powerEvent == PbtApmResumeAutomatic || powerEvent == PbtApmResumeSuspend)
            {
                _pendingResume = true;
                ScheduleDebounce(ResumeDebounceMs);
            }

            return IntPtr.Zero;
        }

        private void ScheduleDebounce(int delayMilliseconds)
        {
            long nowTicks = Stopwatch.GetTimestamp();
            long delayTicks = (long) Math.Round(delayMilliseconds * (Stopwatch.Frequency / 1000.0));
            long proposedDeadlineTicks = nowTicks + delayTicks;
            if (!_debounceTimer.IsEnabled || proposedDeadlineTicks > _debounceDeadlineTicks)
                _debounceDeadlineTicks = proposedDeadlineTicks;

            long remainingTicks = _debounceDeadlineTicks - nowTicks;
            double remainingMs = remainingTicks * 1000.0 / Stopwatch.Frequency;
            _debounceTimer.Interval = remainingMs >= 1.0
                ? TimeSpan.FromMilliseconds(remainingMs)
                : TimeSpan.FromMilliseconds(1);

            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        private void DebounceTimer_Tick(object sender, EventArgs e)
        {
            _debounceTimer.Stop();
            _debounceDeadlineTicks = 0;

            bool isResume = _pendingResume;
            _pendingResume = false;

            PowerSnapshot snapshot;
            if (!TryReadPowerSnapshot(out snapshot))
                return;

            bool hasValidAc = snapshot.AcLineStatus == AcLineOffline ||
                              snapshot.AcLineStatus == AcLineOnline;
            bool hasValidPercent = snapshot.BatteryLifePercent <= 100;

            byte previousAc = _lastKnownAcStatus.HasValue
                ? _lastKnownAcStatus.Value
                : AcLineUnknown;
            bool acChanged = false;
            if (hasValidAc)
            {
                if (!_lastKnownAcStatus.HasValue)
                {
                    _lastKnownAcStatus = snapshot.AcLineStatus;
                }
                else if (_lastKnownAcStatus.Value != snapshot.AcLineStatus)
                {
                    _lastKnownAcStatus = snapshot.AcLineStatus;
                    acChanged = true;
                }
            }

            bool batteryPercentChanged = false;
            if (hasValidPercent)
            {
                if (!_lastKnownBatteryPercent.HasValue)
                {
                    _lastKnownBatteryPercent = snapshot.BatteryLifePercent;
                }
                else if (_lastKnownBatteryPercent.Value != snapshot.BatteryLifePercent)
                {
                    _lastKnownBatteryPercent = snapshot.BatteryLifePercent;
                    batteryPercentChanged = true;
                }
            }

            if (acChanged)
            {
                EventHandler<AcPowerStatusChangedEventArgs> acHandler = StatusChanged;
                if (acHandler != null)
                    acHandler(this, new AcPowerStatusChangedEventArgs(snapshot.AcLineStatus));
            }

            if (acChanged || batteryPercentChanged || isResume)
            {
                EventHandler<PowerSnapshotChangedEventArgs> snapshotHandler = PowerSnapshotChanged;
                if (snapshotHandler != null)
                {
                    snapshotHandler(
                        this,
                        new PowerSnapshotChangedEventArgs(
                            snapshot,
                            previousAc,
                            acChanged,
                            batteryPercentChanged,
                            isResume));
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemPowerStatus
        {
            internal byte ACLineStatus;
            internal byte BatteryFlag;
            internal byte BatteryLifePercent;
            internal byte SystemStatusFlag;
            internal uint BatteryLifeTime;
            internal uint BatteryFullLifeTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerBroadcastSetting
        {
            internal Guid PowerSetting;
            internal uint DataLength;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out SystemPowerStatus systemPowerStatus);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterPowerSettingNotification(
            IntPtr hRecipient,
            ref Guid powerSettingGuid,
            int flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    }
}
