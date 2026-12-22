using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;

namespace LenovoController
{
    internal enum UpdateDialogAction
    {
        Later,
        OpenRelease,
        SkipVersion
    }

    public partial class UpdateDialog : Window
    {
        private HwndSource _hwndSource;

        internal UpdateDialogAction SelectedAction { get; private set; }

        public UpdateDialog(string currentVersionText, string latestVersionText)
        {
            InitializeComponent();
            SelectedAction = UpdateDialogAction.Later;
            txtCurrentVersion.Text = currentVersionText ?? string.Empty;
            txtLatestVersion.Text = latestVersionText ?? string.Empty;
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

        private void btnOpenRelease_Click(object sender, RoutedEventArgs e)
        {
            SelectedAction = UpdateDialogAction.OpenRelease;
            DialogResult = true;
        }

        private void btnSkipVersion_Click(object sender, RoutedEventArgs e)
        {
            SelectedAction = UpdateDialogAction.SkipVersion;
            DialogResult = true;
        }

        private void btnLater_Click(object sender, RoutedEventArgs e)
        {
            SelectedAction = UpdateDialogAction.Later;
            DialogResult = false;
        }
    }
}
