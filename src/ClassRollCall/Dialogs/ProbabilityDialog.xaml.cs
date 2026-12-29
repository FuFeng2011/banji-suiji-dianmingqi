using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ClassRollCall.Core;
using ClassRollCall.Themes;

namespace ClassRollCall.Dialogs
{
    public sealed class WeightRow : INotifyPropertyChanged
    {
        private string _weightText;
        private string _effectiveText = "—";

        public WeightRow(string name, int weight)
        {
            Name = name;
            _weightText = weight.ToString(CultureInfo.InvariantCulture);
        }

        public string Name { get; private set; }
        public event PropertyChangedEventHandler PropertyChanged;

        public string WeightText
        {
            get { return _weightText; }
            set
            {
                if (_weightText == value) return;
                _weightText = value;
                Raise("WeightText");
            }
        }

        public string EffectiveText
        {
            get { return _effectiveText; }
            set
            {
                if (_effectiveText == value) return;
                _effectiveText = value;
                Raise("EffectiveText");
            }
        }

        public bool TryGetWeight(out int weight)
        {
            return int.TryParse((_weightText ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out weight);
        }

        private void Raise(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public partial class ProbabilityDialog : Window
    {
        private readonly Func<Dictionary<string, int>, string> _save;
        private readonly ObservableCollection<WeightRow> _rows = new ObservableCollection<WeightRow>();
        private bool _ready;

        private ProbabilityDialog(IEnumerable<string> names, IDictionary<string, int> weights, Func<Dictionary<string, int>, string> save)
        {
            _save = save;
            foreach (string name in names) _rows.Add(new WeightRow(name, WeightRules.ForName(weights, name)));
            InitializeComponent();
            SourceInitialized += delegate { WindowFrame.ApplyRoundedCorners(this, false); };
            Loaded += Dialog_Loaded;
            WeightItemsControl.ItemsSource = _rows;
            _ready = true;
            Recalculate();
        }

        public static bool Edit(Window owner, IEnumerable<string> names, IDictionary<string, int> weights, Func<Dictionary<string, int>, string> save)
        {
            var dialog = new ProbabilityDialog(names, weights, save);
            if (owner != null && owner.IsVisible) dialog.Owner = owner;
            return dialog.ShowDialog() == true;
        }

        private void Dialog_Loaded(object sender, RoutedEventArgs e)
        {
            Recalculate();
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, fade);
            var slide = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(210));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            SlideTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private void Recalculate()
        {
            long total = 0;
            foreach (WeightRow row in _rows)
            {
                int weight;
                if (row.TryGetWeight(out weight) && weight >= WeightRules.MinWeight && weight <= WeightRules.MaxWeight) total += weight;
            }
            foreach (WeightRow row in _rows)
            {
                int weight;
                bool valid = row.TryGetWeight(out weight) && weight >= WeightRules.MinWeight && weight <= WeightRules.MaxWeight;
                row.EffectiveText = valid && total > 0
                    ? (weight * 100.0 / total).ToString("0.0", CultureInfo.InvariantCulture) + "%"
                    : "—";
            }
            bool empty = _rows.Count == 0;
            ListHeader.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            EmptyProbabilityPanel.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            RestoreDefaultsButton.IsEnabled = !empty;
        }

        private void WeightText_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_ready) return;
            Recalculate();
            ProbabilityFeedbackText.Visibility = Visibility.Collapsed;
        }

        private void WeightText_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = e.Text.Any(delegate(char c) { return c < '0' || c > '9'; });
        }

        private void WeightText_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!e.DataObject.GetDataPresent(typeof(string)))
            {
                e.CancelCommand();
                return;
            }
            string pasted = (string)e.DataObject.GetData(typeof(string)) ?? string.Empty;
            if (pasted.Length == 0 || pasted.Any(delegate(char c) { return c < '0' || c > '9'; })) e.CancelCommand();
        }

        private void WeightText_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            var box = sender as TextBox;
            if (box != null) box.SelectAll();
        }

        private void RestoreDefaults_Click(object sender, RoutedEventArgs e)
        {
            _ready = false;
            foreach (WeightRow row in _rows) row.WeightText = WeightRules.DefaultWeight.ToString(CultureInfo.InvariantCulture);
            _ready = true;
            ProbabilityFeedbackText.Visibility = Visibility.Collapsed;
            Recalculate();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ProbabilityFeedbackText.Visibility = Visibility.Collapsed;
            if (_rows.Count == 0)
            {
                ShowError("名单里还没有人，暂时没有可以保存的权重。");
                return;
            }
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (WeightRow row in _rows)
            {
                int weight;
                if (!row.TryGetWeight(out weight) || weight < WeightRules.MinWeight || weight > WeightRules.MaxWeight)
                {
                    ShowError("请把权重填写为 0 到 " + WeightRules.MaxWeight + " 之间的整数。");
                    return;
                }
                result[row.Name] = weight;
                total += weight;
            }
            if (total <= 0)
            {
                ShowError("至少需要保留一位权重高于 0 的同学。");
                return;
            }
            string error;
            try
            {
                error = _save == null ? "本次没有保存设置。" : _save(result);
            }
            catch (Exception)
            {
                error = "保存时遇到意外情况，本次设置还没有生效。请稍后重试。";
            }
            if (!string.IsNullOrEmpty(error))
            {
                ShowError(error);
                return;
            }
            DialogResult = true;
        }

        private void ShowError(string message)
        {
            ProbabilityFeedbackText.Foreground = (Brush)FindResource("DangerBrush");
            ProbabilityFeedbackText.Text = message;
            ProbabilityFeedbackText.Visibility = Visibility.Visible;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            DialogResult = false;
        }
    }
}
