using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace LenovoController
{
    public sealed class ThemeManager : IDisposable
    {
        private const string PersonalizeRegistryPath =
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AppsUseLightThemeValue = "AppsUseLightTheme";

        private const uint DarkBackgroundColorRef = 0x00181818;
        private const uint LightBackgroundColorRef = 0x00F3F3F3;
        private const int UncloakFallbackMs = 250;

        private static bool _isDarkMode;
        private static bool _isHighContrast;
        private static IntPtr _darkBackgroundBrush;
        private static IntPtr _lightBackgroundBrush;
        private static ResourceDictionary _darkThemeDictionary;
        private static ResourceDictionary _lightThemeDictionary;
        private static readonly Dictionary<Window, PendingUncloak> PendingUncloaks =
            new Dictionary<Window, PendingUncloak>();

        private sealed class PendingUncloak
        {
            internal EventHandler RenderingHandler;
            internal EventHandler ClosedHandler;
            internal EventHandler TimerTickHandler;
            internal DispatcherTimer FallbackTimer;
            internal bool Completed;
        }

        private readonly Application _application;
        private ResourceDictionary _activeThemeDictionary;
        private volatile bool _isDisposed;

        public ThemeManager()
        {
            _application = Application.Current;
            if (_application == null)
                throw new InvalidOperationException("The theme manager requires a running WPF application.");

            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            ApplyTheme();
        }

        public static void ApplyWindowTitleBarTheme(Window window)
        {
            if (window == null)
                throw new ArgumentNullException("window");

            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            int attributeValue = _isDarkMode && !_isHighContrast ? 1 : 0;
            int attributeSize = sizeof(int);
            int result = Native.DwmSetWindowAttribute(
                hwnd,
                Native.DWMWA_USE_IMMERSIVE_DARK_MODE,
                ref attributeValue,
                attributeSize);

            if (result != 0)
            {
                result = Native.DwmSetWindowAttribute(
                    hwnd,
                    Native.DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1,
                    ref attributeValue,
                    attributeSize);
            }

            if (result != 0)
                Trace.TraceWarning("Could not set the window title bar theme (HRESULT 0x{0:X8}).", unchecked((uint) result));
        }

        public static void SetWindowCloak(Window window, bool cloak)
        {
            if (window == null)
                throw new ArgumentNullException("window");

            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            int attributeValue = cloak ? 1 : 0;
            int result = Native.DwmSetWindowAttribute(
                hwnd,
                Native.DWMWA_CLOAK,
                ref attributeValue,
                sizeof(int));

            if (result != 0)
                Trace.TraceWarning("Could not set the window cloak state (HRESULT 0x{0:X8}).", unchecked((uint) result));
        }

        public static bool TryHandleEraseBackground(IntPtr hwnd, IntPtr hdc)
        {
            if (_isHighContrast || SystemParameters.HighContrast ||
                hwnd == IntPtr.Zero || hdc == IntPtr.Zero)
            {
                return false;
            }

            IntPtr brush = GetBackgroundBrush(_isDarkMode);
            if (brush == IntPtr.Zero)
                return false;

            Native.RECT rect;
            if (!Native.GetClientRect(hwnd, out rect))
                return false;

            Native.FillRect(hdc, ref rect, brush);
            return true;
        }

        public static void ScheduleUncloak(Window window)
        {
            if (window == null)
                throw new ArgumentNullException("window");

            CancelPendingUncloak(window);

            var pending = new PendingUncloak();
            var fallbackTimer = new DispatcherTimer(DispatcherPriority.Normal, window.Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(UncloakFallbackMs)
            };

            Action<bool> complete = flushDwm =>
            {
                if (pending.Completed)
                    return;

                pending.Completed = true;
                CleanupPendingUncloak(window, pending);
                if (flushDwm)
                    FlushDwmIfLocal();

                SetWindowCloak(window, false);
            };

            pending.RenderingHandler = (sender, args) => complete(true);
            pending.TimerTickHandler = (sender, args) => complete(false);
            pending.ClosedHandler = (sender, args) => CancelPendingUncloak(window);
            pending.FallbackTimer = fallbackTimer;

            PendingUncloaks[window] = pending;
            window.Closed += pending.ClosedHandler;
            fallbackTimer.Tick += pending.TimerTickHandler;
            CompositionTarget.Rendering += pending.RenderingHandler;
            fallbackTimer.Start();
        }

        public static void CancelPendingUncloak(Window window)
        {
            if (window == null)
                return;

            PendingUncloak pending;
            if (!PendingUncloaks.TryGetValue(window, out pending))
                return;

            pending.Completed = true;
            CleanupPendingUncloak(window, pending);
        }

        private static void CleanupPendingUncloak(Window window, PendingUncloak pending)
        {
            PendingUncloaks.Remove(window);

            if (pending.RenderingHandler != null)
            {
                CompositionTarget.Rendering -= pending.RenderingHandler;
                pending.RenderingHandler = null;
            }

            if (pending.ClosedHandler != null)
            {
                window.Closed -= pending.ClosedHandler;
                pending.ClosedHandler = null;
            }

            if (pending.FallbackTimer != null)
            {
                pending.FallbackTimer.Stop();
                if (pending.TimerTickHandler != null)
                {
                    pending.FallbackTimer.Tick -= pending.TimerTickHandler;
                    pending.TimerTickHandler = null;
                }

                pending.FallbackTimer = null;
            }
        }

        private static void FlushDwmIfLocal()
        {
            if (Native.GetSystemMetrics(Native.SM_REMOTESESSION) != 0)
                return;

            int result = Native.DwmFlush();
            if (result != 0)
                Trace.TraceWarning("Could not flush DWM composition (HRESULT 0x{0:X8}).", unchecked((uint) result));
        }

        private static IntPtr GetBackgroundBrush(bool isDarkMode)
        {
            if (isDarkMode)
            {
                if (_darkBackgroundBrush == IntPtr.Zero)
                    _darkBackgroundBrush = Native.CreateSolidBrush(DarkBackgroundColorRef);
                return _darkBackgroundBrush;
            }

            if (_lightBackgroundBrush == IntPtr.Zero)
                _lightBackgroundBrush = Native.CreateSolidBrush(LightBackgroundColorRef);
            return _lightBackgroundBrush;
        }

        private static void DeleteBackgroundBrushes()
        {
            if (_darkBackgroundBrush != IntPtr.Zero)
            {
                Native.DeleteObject(_darkBackgroundBrush);
                _darkBackgroundBrush = IntPtr.Zero;
            }

            if (_lightBackgroundBrush != IntPtr.Zero)
            {
                Native.DeleteObject(_lightBackgroundBrush);
                _lightBackgroundBrush = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            if (_isDisposed)
                return;

            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            if (PendingUncloaks.Count > 0)
            {
                var windows = new List<Window>(PendingUncloaks.Keys);
                foreach (Window window in windows)
                    CancelPendingUncloak(window);
            }

            DeleteBackgroundBrushes();
            _isDisposed = true;
        }

        private static bool IsDarkModePreference()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeRegistryPath))
                {
                    object value = key == null ? null : key.GetValue(AppsUseLightThemeValue);
                    return value is int && (int) value == 0;
                }
            }
            catch (Exception exception)
            {
                Trace.TraceWarning("Could not read Windows theme preference: {0}", exception);
                return false;
            }
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (_isDisposed)
                return;

            Dispatcher dispatcher = _application.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                return;

            try
            {
                dispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(ApplyTheme));
            }
            catch (ObjectDisposedException)
            {
            }
            catch (TaskCanceledException)
            {
            }
        }

        private static ResourceDictionary GetThemeDictionary(bool isDarkMode)
        {
            if (isDarkMode)
            {
                if (_darkThemeDictionary == null)
                    _darkThemeDictionary = LoadThemeDictionary("DarkTheme.xaml");
                return _darkThemeDictionary;
            }

            if (_lightThemeDictionary == null)
                _lightThemeDictionary = LoadThemeDictionary("LightTheme.xaml");
            return _lightThemeDictionary;
        }

        private static ResourceDictionary LoadThemeDictionary(string themeName)
        {
            string assemblyName = Assembly.GetExecutingAssembly().GetName().Name;
            return new ResourceDictionary
            {
                Source = new Uri(
                    "/" + assemblyName + ";component/Themes/" + themeName,
                    UriKind.Relative)
            };
        }

        private void ApplyTheme()
        {
            if (_isDisposed || _application.Dispatcher.HasShutdownStarted ||
                _application.Dispatcher.HasShutdownFinished)
                return;

            _isDarkMode = IsDarkModePreference();
            _isHighContrast = SystemParameters.HighContrast;

            ResourceDictionary nextTheme = _isHighContrast ? null : GetThemeDictionary(_isDarkMode);

            if (!ReferenceEquals(_activeThemeDictionary, nextTheme))
            {
                if (_activeThemeDictionary != null)
                {
                    _application.Resources.MergedDictionaries.Remove(_activeThemeDictionary);
                    _activeThemeDictionary = null;
                }

                if (nextTheme != null)
                {
                    _application.Resources.MergedDictionaries.Add(nextTheme);
                    _activeThemeDictionary = nextTheme;
                }
            }

            foreach (Window window in _application.Windows)
                ApplyWindowTitleBarTheme(window);
        }
    }
}
