using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Navigation;
using ClassRollCall.Themes;

namespace ClassRollCall.Dialogs
{
    public partial class AboutDialog : Window
    {
        private AboutDialog()
        {
            InitializeComponent();
            SourceInitialized += delegate { WindowFrame.ApplyRoundedCorners(this, false); };
            Loaded += Dialog_Loaded;
            ProductNameText.Text = AppInfo.DisplayName;
            AboutVersionText.Text = "版本 " + AppInfo.Version;
            AuthorText.Text = AppInfo.Author;
            ConfigureRepositoryLink();
        }

        public static void ShowAbout(Window owner)
        {
            var dialog = new AboutDialog();
            if (owner != null && owner.IsVisible) dialog.Owner = owner;
            dialog.ShowDialog();
        }

        private void ConfigureRepositoryLink()
        {
            string address = (AppInfo.GitHubUrl ?? string.Empty).Trim();
            if (address.Length == 0)
            {
                GitHubPendingText.Visibility = Visibility.Visible;
                GitHubLinkHost.Visibility = Visibility.Collapsed;
                return;
            }
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                GitHubPendingText.Text = "地址待更新";
                return;
            }
            GitHubPendingText.Visibility = Visibility.Collapsed;
            GitHubLinkHost.Visibility = Visibility.Visible;
            GitHubLinkHost.ToolTip = uri.AbsoluteUri;
            GitHubLink.NavigateUri = uri;
            GitHubLink.Inlines.Clear();
            GitHubLink.Inlines.Add(new System.Windows.Documents.Run(uri.AbsoluteUri));
        }

        private void Dialog_Loaded(object sender, RoutedEventArgs e)
        {
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, fade);
            var slide = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(210));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            SlideTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private void GitHubLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            e.Handled = true;
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception)
            {
                AppDialog.Notify(this, "没能打开浏览器", "没有成功打开浏览器。可以在浏览器中手动访问：\n\n" + e.Uri.AbsoluteUri, true);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        }
    }
}
