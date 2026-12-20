using System;
using System.ComponentModel;
using System.Windows;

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
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            ThemeManager.SetWindowCloak(this, false);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!e.Cancel)
                ThemeManager.SetWindowCloak(this, true);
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
