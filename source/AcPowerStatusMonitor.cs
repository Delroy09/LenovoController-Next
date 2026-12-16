using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LenovoController
{
    internal sealed class AcPowerStatusChangedEventArgs : EventArgs
    {
        internal AcPowerStatusChangedEventArgs(byte previousStatus, byte currentStatus)
        {
            PreviousStatus = previousStatus;
            CurrentStatus = currentStatus;
        }

        internal byte PreviousStatus { get; private set; }
        internal byte CurrentStatus { get; private set; }
    }

    internal sealed class AcPowerStatusMonitor : IDisposable
    {
        internal const int AcDebounceMs = 750;
        internal const int ResumeDebounceMs = 1500;
        internal const int VerifyDelayMs = 200;
        internal const int VerifyRetryDelayMs = 250;

        private const int WmPowerBroadcast = 0x0218;
        private const int PbtApmPowerStatusChange = 0x000A;
        private const int PbtApmResumeAutomatic = 0x0012;
        private const int PbtPowerSettingChange = 0x8013;
        private const int DeviceNotifyWindowHandle = 0;
        private const byte AcLineOffline = 0;
        private const byte AcLineOnline = 1;
        private const byte AcLineUnknown = 255;

        private static readonly Guid AcDcPowerSource =
            new Guid("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");

        private readonly DispatcherTimer _debounceTimer;
        private HwndSource _source;
        private IntPtr _notificationHandle;
        private DateTime _debounceDeadlineUtc;
        private byte? _lastKnownAcStatus;
        private bool _awaitingInitialAcNotification;
        private bool _isDisposed;

        internal AcPowerStatusMonitor(Dispatcher dispatcher)
        {
            _debounceTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            _debounceTimer.Tick += DebounceTimer_Tick;
        }

        internal event EventHandler<AcPowerStatusChangedEventArgs> StatusChanged;

        internal byte? CurrentStatus
        {
            get { return _lastKnownAcStatus; }
        }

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

            Guid powerSettingGuid = AcDcPowerSource;
            _awaitingInitialAcNotification = true;
            _notificationHandle = RegisterPowerSettingNotification(
                windowHandle,
                ref powerSettingGuid,
                DeviceNotifyWindowHandle);

            if (_notificationHandle == IntPtr.Zero)
            {
                _awaitingInitialAcNotification = false;
                Trace.TraceWarning(
                    "Could not register for AC power notifications. Win32 error: {0}",
                    Marshal.GetLastWin32Error());
            }
        }

        internal void CancelPendingCheckAndRefreshBaseline()
        {
            _debounceTimer.Stop();
            _debounceDeadlineUtc = DateTime.MinValue;
            RefreshBaseline();
        }

        internal bool TryGetCurrentStatus(out byte status)
        {
            return TryReadAcLineStatus(out status);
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

            if (_source != null)
            {
                _source.RemoveHook(WindowProc);
                _source = null;
            }
        }

        private static bool TryReadAcLineStatus(out byte status)
        {
            SystemPowerStatus powerStatus;
            if (!GetSystemPowerStatus(out powerStatus))
            {
                Trace.TraceWarning(
                    "Could not read AC power status. Win32 error: {0}",
                    Marshal.GetLastWin32Error());
                status = AcLineUnknown;
                return false;
            }

            status = powerStatus.ACLineStatus;
            return true;
        }

        private void RefreshBaseline()
        {
            byte status;
            if (TryReadAcLineStatus(out status) &&
                (status == AcLineOffline || status == AcLineOnline))
            {
                _lastKnownAcStatus = status;
            }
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

                try
                {
                    var setting = (PowerBroadcastSetting) Marshal.PtrToStructure(
                        lParam,
                        typeof(PowerBroadcastSetting));
                    if (setting.PowerSetting != AcDcPowerSource)
                        return IntPtr.Zero;
                }
                catch (Exception exception)
                {
                    Trace.TraceWarning("Could not read a power notification: {0}", exception);
                    return IntPtr.Zero;
                }

                if (_awaitingInitialAcNotification)
                {
                    _awaitingInitialAcNotification = false;
                    RefreshBaseline();
                    return IntPtr.Zero;
                }

                ScheduleDebounce(AcDebounceMs);
            }
            else if (powerEvent == PbtApmPowerStatusChange)
            {
                if (!_awaitingInitialAcNotification)
                    ScheduleDebounce(AcDebounceMs);
            }
            else if (powerEvent == PbtApmResumeAutomatic)
            {
                if (!_awaitingInitialAcNotification)
                    ScheduleDebounce(ResumeDebounceMs);
            }

            return IntPtr.Zero;
        }

        private void ScheduleDebounce(int delayMilliseconds)
        {
            DateTime proposedDeadline = DateTime.UtcNow.AddMilliseconds(delayMilliseconds);
            if (!_debounceTimer.IsEnabled || proposedDeadline > _debounceDeadlineUtc)
                _debounceDeadlineUtc = proposedDeadline;

            TimeSpan remaining = _debounceDeadlineUtc - DateTime.UtcNow;
            _debounceTimer.Interval = remaining > TimeSpan.Zero
                ? remaining
                : TimeSpan.FromMilliseconds(1);

            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        private void DebounceTimer_Tick(object sender, EventArgs e)
        {
            _debounceTimer.Stop();
            _debounceDeadlineUtc = DateTime.MinValue;

            byte currentStatus;
            if (!TryReadAcLineStatus(out currentStatus) ||
                (currentStatus != AcLineOffline && currentStatus != AcLineOnline))
                return;

            if (!_lastKnownAcStatus.HasValue)
            {
                _lastKnownAcStatus = currentStatus;
                return;
            }

            byte previousStatus = _lastKnownAcStatus.Value;
            if (previousStatus == currentStatus)
                return;

            _lastKnownAcStatus = currentStatus;
            EventHandler<AcPowerStatusChangedEventArgs> handler = StatusChanged;
            if (handler != null)
                handler(this, new AcPowerStatusChangedEventArgs(previousStatus, currentStatus));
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
