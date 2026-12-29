using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ClassRollCall.Themes;

namespace ClassRollCall.Dialogs
{
    public partial class AppDialog : Window
    {
        private bool _confirmed;

        private AppDialog()
        {
            InitializeComponent();
            SourceInitialized += delegate { WindowFrame.ApplyRoundedCorners(this, true); };
            Loaded += delegate { BeginEntrance(); };
        }

        public static bool Confirm(Window owner, string title, string message, string confirmText, string cancelText, bool danger)
        {
            var dialog = new AppDialog();
            dialog.Configure(owner, title, message, confirmText, cancelText, danger);
            return dialog.ShowDialog() == true && dialog._confirmed;
        }

        public static void Notify(Window owner, string title, string message, bool warning)
        {
            var dialog = new AppDialog();
            dialog.Configure(owner, title, message, "知道了", null, warning);
            dialog.ShowDialog();
        }

        private void Configure(Window owner, string title, string message, string confirmText, string cancelText, bool warning)
        {
            if (owner != null && owner.IsVisible) Owner = owner;
            DialogTitle.Text = title;
            DialogMessage.Text = message;
            ConfirmButton.Content = confirmText;
            CancelButton.Visibility = cancelText == null ? Visibility.Collapsed : Visibility.Visible;
            CancelButton.Content = cancelText;
            if (warning)
            {
                IconDisc.Background = (Brush)FindResource("DangerSoftBrush");
                IconGlyph.Stroke = (Brush)FindResource("DangerBrush");
            }
            if (warning && cancelText != null) ConfirmButton.Style = (Style)FindResource("RollCallDialogDangerButtonStyle");
        }

        private void BeginEntrance()
        {
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, fade);
            var slide = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(210));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            SlideTransform.BeginAnimation(TranslateTransform.YProperty, slide);
            if (CancelButton.Visibility == Visibility.Visible)
            {
                // Destructive actions start on the safe choice. Enter should not erase a roster by accident.
                CancelButton.IsDefault = ConfirmButton.Style == (Style)FindResource("RollCallDialogDangerButtonStyle");
                ConfirmButton.IsDefault = !CancelButton.IsDefault;
            }
            else
            {
                ConfirmButton.IsDefault = true;
            }
            if (ConfirmButton.IsDefault) ConfirmButton.Focus(); else CancelButton.Focus();
        }

        private void AppDialog_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            e.Handled = true;
            if (CancelButton.Visibility == Visibility.Visible)
            {
                _confirmed = false;
                DialogResult = false;
            }
            else
            {
                _confirmed = true;
                DialogResult = true;
            }
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            _confirmed = true;
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _confirmed = false;
            DialogResult = false;
        }
    }
}