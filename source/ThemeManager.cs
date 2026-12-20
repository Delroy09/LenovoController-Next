using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace LenovoController
{
    public sealed class ThemeManager : IDisposable
    {
        private const string PersonalizeRegistryPath =
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AppsUseLightThemeValue = "AppsUseLightTheme";

        private static bool _isDarkMode;
        private static bool _isHighContrast;
        private static ResourceDictionary _darkThemeDictionary;
        private static ResourceDictionary _lightThemeDictionary;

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

        public void Dispose()
        {
            if (_isDisposed)
                return;

            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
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
