using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.ObjectModel;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClassRollCall;
using ClassRollCall.Dialogs;
using ClassRollCall.Services;
using ClassRollCall.Themes;

namespace UiSnapshots
{
    internal static class Program
    {
        private static string _outDir;
        private static int _checks;
        private static Exception _deferredError;

        [STAThread]
        private static int Main(string[] args)
        {
            _outDir = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "snapshots");
            try
            {
                if (Directory.Exists(_outDir)) Directory.Delete(_outDir, true);
                Directory.CreateDirectory(_outDir);
                var app = new ClassRollCall.App();
                app.InitializeComponent();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var store = new AppStore(Path.Combine(_outDir, "profile"));
                ThemeManager.Apply(false);
                var window = new MainWindow(store);
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = -20000; window.Top = -20000; window.ShowInTaskbar = false;
                window.Show();
                Pump(400);

                var input = Find<TextBox>(window, "NamesInputBox");
                var add = Find<Button>(window, "AddNamesButton");
                var count = Find<TextBlock>(window, "RosterCountText");
                var feedback = Find<TextBlock>(window, "RosterFeedbackText");
                var primary = Find<Button>(window, "PrimaryActionButton");
                var primaryLabel = Find<TextBlock>(window, "PrimaryActionLabel");
                var status = Find<TextBlock>(window, "PhaseStatusText");
                var drawCount = Find<TextBlock>(window, "DrawCountText");
                var winner = Find<TextBlock>(window, "WinnerNameText");
                var meta = Find<Border>(window, "WinnerMetaPanel");
                var ready = Find<StackPanel>(window, "ReadyPanel");
                var result = Find<StackPanel>(window, "ResultPanel");
                var reset = Find<Button>(window, "ResetButton");
                var excluded = Find<CheckBox>(window, "ExcludeDrawnCheckBox");
                var sidebar = Find<Border>(window, "SidebarSurface");
                var openRoster = Find<Button>(window, "OpenRosterButton");
                var collapse = Find<Button>(window, "CollapseRosterButton");
                var clear = Find<Button>(window, "ClearRosterButton");
                var items = Find<ItemsControl>(window, "RosterItemsControl");
                var inputPanel = Find<StackPanel>(window, "RosterInputPanel");

                Check(Find<TextBlock>(window, "VersionText").Text == "1.0.0", "visible test version: " + Find<TextBlock>(window, "VersionText").Text + " / " + AppInfo.Version);
                Check(!window.AllowsTransparency, "main window uses an opaque native frame");
                Check(window.FindName("ThemeLightRadio") == null && window.FindName("ThemeDarkRadio") == null && !FindVisualChildren<RadioButton>(window).Any(), "title bar offers no manual theme switch");
                Check(count.Text == "0 人", "initial roster count");
                Check(ready.Visibility == Visibility.Visible && result.Visibility == Visibility.Collapsed, "initial ready panel");
                Check(!primary.IsEnabled == false, "initial primary enabled");
                Check(!reset.IsEnabled, "initial reset disabled");
                Check(excluded.IsChecked != true, "exclude default unchecked");
                Save(window, "01-light-empty.png");

                var aboutButton = Find<Button>(window, "AboutButton");
                var aboutOrigin = aboutButton.TranslatePoint(new Point(0, 0), window);
                Check(aboutButton.IsEnabled && Math.Abs(aboutButton.ActualWidth - 30) < 0.1 && Math.Abs(aboutButton.ActualHeight - 30) < 0.1 && Math.Abs(aboutButton.Opacity - 0.72) < 0.01, "quiet circular info entry is visible");
                Check(aboutOrigin.X > window.ActualWidth - 65 && aboutOrigin.Y > window.ActualHeight - 75, "info entry sits in bottom-right corner: origin=" + aboutOrigin + " window=" + window.ActualWidth + "x" + window.ActualHeight + " button=" + aboutButton.ActualWidth + "x" + aboutButton.ActualHeight);
                _deferredError = null;
                ScheduleAboutDialog(delegate(AboutDialog dialog)
                {
                    Check(!dialog.AllowsTransparency, "About page has opaque native frame");
                    Check(Find<TextBlock>(dialog, "ProductNameText").Text == "班级随机点名器", "About shows app name");
                    Check(Find<TextBlock>(dialog, "AboutVersionText").Text == "版本 1.0.0", "About shows current version");
                    Check(Find<TextBlock>(dialog, "AuthorText").Text == "扶风", "About shows author Fond");
                    Check(AppInfo.Version == "1.0.0" && AppInfo.Author == "扶风", "About metadata matches build");
                    var repositoryLink = Find<Hyperlink>(dialog, "GitHubLink");
                    Check(AppInfo.GitHubUrl == "https://github.com/FuFeng2011/banji-suiji-dianmingqi" && Find<TextBlock>(dialog, "GitHubPendingText").Visibility == Visibility.Collapsed && Find<TextBlock>(dialog, "GitHubLinkHost").Visibility == Visibility.Visible && repositoryLink.NavigateUri != null && repositoryLink.NavigateUri.AbsoluteUri == AppInfo.GitHubUrl && ((Run)repositoryLink.Inlines.FirstInline).Text == AppInfo.GitHubUrl, "About shows clickable public repository address");
                    Save(dialog, "30-about.png");
                    Click(Find<Button>(dialog, "AboutCloseButton"));
                });
                Click(aboutButton);
                Pump(180);
                if (_deferredError != null) throw new InvalidOperationException("About dialog interaction failed", _deferredError);
                Check(!Application.Current.Windows.OfType<AboutDialog>().Any(), "About page closes cleanly");

                // The drag-restore calculation keeps the grabbed point on the title bar and restores normal size.
                double dragWidth = window.ActualWidth, dragHeight = window.ActualHeight;
                var restoreForDrag = typeof(MainWindow).GetMethod("RestoreForDragAt", BindingFlags.Instance | BindingFlags.NonPublic);
                Check(restoreForDrag != null && window.WindowState == WindowState.Normal, "drag restore helper available in normal state");
                var grabbed = new Point(dragWidth * 0.25, 29);
                var desiredScreenPoint = new Point(-17500 + dragWidth * 0.25, -19500 + 29);
                restoreForDrag.Invoke(window, new object[] { grabbed, desiredScreenPoint });
                Pump(160);
                Check(window.WindowState == WindowState.Normal, "drag after maximized or snapped returns to normal state");
                Check(Math.Abs(window.ActualWidth - dragWidth) < 1.1 && Math.Abs(window.ActualHeight - dragHeight) < 1.1, "drag restore keeps previous normal size");
                Check(Math.Abs(window.Left - (-17500)) < 1.6 && Math.Abs(window.Top - (-19500)) < 1.6, "drag restore anchors title bar under pointer: " + window.Left + "," + window.Top);

                // Placeholder must show only while empty and unfocused; it must never sit underneath the caret.
                input.ApplyTemplate();
                var hint = input.Template.FindName("Hint", input) as TextBlock;
                Check(hint != null, "input hint part exists");
                Check(!input.IsKeyboardFocused && hint.Visibility == Visibility.Visible, "empty unfocused input shows hint");
                Check(input.Focus(), "name input can receive focus");
                Pump(80);
                Check(input.IsKeyboardFocused, "name input owns keyboard focus");
                Check(hint.Visibility == Visibility.Collapsed, "focused empty input hides hint under caret");
                Save(window, "00-input-focused.png");
                input.Text = "临时姓名";
                Pump(40);
                Check(hint.Visibility == Visibility.Collapsed, "typing hides hint");
                input.Clear();
                Pump(40);
                Check(input.IsKeyboardFocused && hint.Visibility == Visibility.Collapsed, "clearing while focused keeps hint hidden");
                add.Focus();
                Pump(80);
                Check(!input.IsKeyboardFocused && hint.Visibility == Visibility.Visible, "empty input restores hint after leaving it");

                input.Text = "林晚晴, 顾星辞、沈青禾\n林晚晴\n";
                Click(add);
                Pump(250);
                Check(count.Text == "3 人", "deduplicated roster count");
                Check(feedback.Text == "已加入 3 位，跳过 1 位重复姓名。", "add feedback: " + feedback.Text);
                Check(File.Exists(store.RosterPath), "roster persisted");
                Check(File.ReadAllLines(store.RosterPath).SequenceEqual(new[] { "林晚晴", "顾星辞", "沈青禾" }), "roster file content");
                Save(window, "02-light-roster.png");

                Click(primary);
                Pump(280);
                Check(primaryLabel.Text == "停止", "rolling label");
                Check(status.Text == "正在点名", "rolling status");
                Check(drawCount.Text == "0", "count waits for freeze");
                Check(!items.IsEnabled && !inputPanel.IsEnabled && !excluded.IsEnabled && !reset.IsEnabled && !aboutButton.IsEnabled, "editing and About stay locked while rolling");
                Check(result.Visibility == Visibility.Visible && ready.Visibility == Visibility.Collapsed, "rolling stage visible");
                Check(Math.Abs(winner.FontSize - 32) < 0.01, "rolling size 32");
                string earlyPreview = winner.Text;
                Save(window, "03-light-rolling.png");
                var sw = Stopwatch.StartNew();
                Check(WaitUntil(delegate { return status.Text == "已定格"; }, 2600), "automatic stop arrived");
                long autoMs = sw.ElapsedMilliseconds + 280;
                Console.WriteLine("auto roll approx ms=" + autoMs + " sample=" + earlyPreview);
                Check(drawCount.Text == "1", "first draw counted at freeze");
                Check(primaryLabel.Text == "继续点名", "continue label after freeze");
                Check(reset.IsEnabled && items.IsEnabled && inputPanel.IsEnabled && excluded.IsEnabled && aboutButton.IsEnabled, "controls restored after freeze");
                Check(meta.Visibility == Visibility.Visible, "winner metadata visible");
                Check(Math.Abs(winner.FontSize - 96) < 0.01, "short winner size 96: " + winner.FontSize);
                Check(Find<TextBlock>(window, "DrawOrdinalText").Text == "第 1 次点名", "draw ordinal text");
                Pump(360);
                string first = winner.Text;
                Console.WriteLine("first winner=" + first + " ordinal=" + Find<TextBlock>(window, "RosterOrdinalText").Text);
                Save(window, "04-light-winner.png");

                excluded.IsChecked = true;
                Click(primary);
                Check(status.Text == "正在点名" && drawCount.Text == "1", "second roll not counted early");
                Pump(180);
                sw.Restart();
                Click(primary);
                Check(WaitUntil(delegate { return status.Text == "已定格"; }, 800), "manual stop froze");
                long manualMs = sw.ElapsedMilliseconds;
                Console.WriteLine("manual stop ms=" + manualMs + " second=" + winner.Text);
                Check(manualMs >= 170 && manualMs <= 380, "manual slowdown near 0.22s: " + manualMs);
                Check(drawCount.Text == "2", "second draw counted");
                Check(winner.Text != first, "exclude drawn avoids first winner");
                Pump(320);
                string second = winner.Text;

                excluded.IsChecked = false;
                Click(primary);
                Check(WaitUntil(delegate { return status.Text == "已定格"; }, 3200), "third draw stopped");
                Check(drawCount.Text == "3", "third draw count");
                Pump(300);
                excluded.IsChecked = true;
                excluded.IsChecked = false;
                excluded.IsChecked = true;

                Click(reset);
                Pump(120);
                Check(drawCount.Text == "0" && status.Text == "准备就绪" && primaryLabel.Text == "开始点名", "reset stage state");
                Check(count.Text == "3 人" && items.IsEnabled && reset.IsEnabled == false && ready.Visibility == Visibility.Visible && result.Visibility == Visibility.Collapsed, "reset preserves roster");
                Check(excluded.IsChecked == true, "reset preserves exclude preference");

                ThemeManager.Apply(true);
                Pump(320);
                Check(Application.Current.Resources.MergedDictionaries.OfType<ResourceDictionary>().Any(d => d.Source != null && d.Source.OriginalString.EndsWith("/Dark.xaml", StringComparison.OrdinalIgnoreCase)), "dark palette applied for dark screenshot checks");
                Click(primary);
                Check(WaitUntil(delegate { return status.Text == "已定格"; }, 3200), "dark theme draw froze");
                Pump(360);
                string darkWinner = winner.Text;
                Console.WriteLine("dark winner=" + darkWinner);
                Save(window, "05-dark-winner.png");

                Click(collapse);
                Pump(360);
                Check(sidebar.Visibility == Visibility.Collapsed && openRoster.Visibility == Visibility.Visible, "drawer collapses");
                Save(window, "06-dark-collapsed.png");
                Click(openRoster);
                Pump(400);
                Check(sidebar.Visibility == Visibility.Visible && Math.Abs(sidebar.ActualWidth - 332) < 1.1 && openRoster.Visibility == Visibility.Collapsed, "drawer reopens at 332: " + sidebar.ActualWidth);
                Save(window, "07-dark-reopened.png");

                // Confirm dialog: first cancel, then approve. A roster edit never resets the round.
                string beforeClear = drawCount.Text;
                ScheduleDialogResponse(false, "08-dialog-clear.png");
                Click(clear);
                Pump(80);
                Check(count.Text == "3 人" && drawCount.Text == beforeClear, "cancelled clear keeps roster and round");
                ScheduleDialogResponse(true, null);
                Click(clear);
                Pump(300);
                Check(count.Text == "0 人" && winner.Text == darkWinner && drawCount.Text == beforeClear && status.Text == "已定格", "confirmed clear removes names but keeps the recorded round on stage");
                Check(File.ReadAllText(store.RosterPath).Trim().Length == 0, "cleared roster persisted");
                Save(window, "09-dark-after-clear.png");

                // Text fit checks on the same real window.
                window.Width = 1024; window.Height = 640; Pump(300);
                input.Text = "欧阳长名字测试同学\n阿卜杜勒·热合曼·买买提明\n"; Click(add); Pump(350);
                Check(count.Text == "2 人", "new roster after clear");
                excluded.IsChecked = false; Click(primary);
                Check(WaitUntil(delegate { return status.Text == "已定格"; }, 3200), "long name draw froze"); Pump(420);
                Console.WriteLine("long-name candidate font=" + winner.FontSize + " text=" + winner.Text + " rendered=" + winner.ActualWidth + "x" + winner.ActualHeight + " meta maxwidth=" + winner.MaxWidth + " desired=" + winner.DesiredSize + " wrap=" + winner.TextWrapping + " stage=" + Find<Grid>(window, "StageArea").ActualWidth + "x" + Find<Grid>(window, "StageArea").ActualHeight);
                Check(winner.FontSize >= 48, "winner never below 48");
                Save(window, "10-compact-long-name.png");

                Console.WriteLine("UI_SNAPSHOT_CHECKS_PASSED=" + _checks);
                window.Close(); Pump(200);
                RunHiddenProbabilityChecks();
                RunStorageFailureChecks();
                Console.WriteLine("UI_CHECKS_PASSED_TOTAL=" + _checks);
                app.Shutdown();
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("UI_SNAPSHOT_FAILED: " + ex);
                return 1;
            }
        }

        private static void RunHiddenProbabilityChecks()
        {
            string profile = Path.Combine(_outDir, "probability-profile");
            var store = new AppStore(profile);
            ThemeManager.Apply(false);
            var window = new MainWindow(store);
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000; window.Top = -20000; window.ShowInTaskbar = false;
            window.Show(); Pump(400);
            var input = Find<TextBox>(window, "NamesInputBox");
            var add = Find<Button>(window, "AddNamesButton");
            var title = Find<Button>(window, "RosterTitleButton");
            var count = Find<TextBlock>(window, "RosterCountText");
            input.Text = "甲同学\n乙同学\n丙同学"; Click(add); Pump(250);
            Check(count.Text == "3 人", "probability test roster loaded");
            Check(!File.Exists(store.WeightsPath), "no hidden weights before any save");

            // Nine taps do nothing visible and never open a dialog.
            for (int i = 0; i < 9; i++) Click(title);
            Pump(80);
            Check(!Application.Current.Windows.OfType<ProbabilityDialog>().Any(), "nine taps stay hidden");
            var rowsSeen = new List<string>();
            _deferredError = null;
            ScheduleProbabilityDialog(delegate(ProbabilityDialog dialog)
            {
                Check(!dialog.AllowsTransparency, "probability page has opaque native frame");
                var items = Find<ItemsControl>(dialog, "WeightItemsControl");
                var rows = items.ItemsSource.Cast<WeightRow>().ToList();
                Check(rows.Count == 3 && rows.Select(r => r.Name).SequenceEqual(new[] { "甲同学", "乙同学", "丙同学" }), "probability rows follow roster order");
                Check(rows.All(r => r.WeightText == "100" && r.EffectiveText == "33.3%"), "default weights show equal odds");
                rows[0].WeightText = "300";
                Pump(40);
                Check(rows[0].EffectiveText == "60.0%" && rows[1].EffectiveText == "20.0%" && rows[2].EffectiveText == "20.0%", "live preview recalculates after weight edit: " + string.Join(",", rows.Select(r => r.EffectiveText)));
                Save(dialog, "20-probability-editor.png");
                Click(Find<Button>(dialog, "DialogCancelButton"));
            });
            Click(title);
            Pump(180);
            if (_deferredError != null) throw new InvalidOperationException("Probability editor interaction failed", _deferredError);
            Check(!Application.Current.Windows.OfType<ProbabilityDialog>().Any(), "cancel closes probability page");
            Check(!File.Exists(store.WeightsPath), "cancel does not save hidden weights");

            // Reopen with ten fresh taps; validate empty-total error, then save a custom distribution.
            for (int i = 0; i < 9; i++) Click(title);
            ScheduleProbabilityDialog(delegate(ProbabilityDialog dialog)
            {
                var rows = ((ItemsControl)Find<ItemsControl>(dialog, "WeightItemsControl")).ItemsSource.Cast<WeightRow>().ToList();
                foreach (WeightRow row in rows) row.WeightText = "0";
                Pump(40);
                Click(Find<Button>(dialog, "SaveWeightsButton"));
                Pump(40);
                var error = Find<TextBlock>(dialog, "ProbabilityFeedbackText");
                Check(error.Visibility == Visibility.Visible && error.Text == "至少需要保留一位权重高于 0 的同学。", "all zero weights rejected in Chinese");
                Check(Application.Current.Windows.OfType<ProbabilityDialog>().Any(), "invalid weights keep editor open");
                Save(dialog, "21-probability-zero-error.png");
                rows[0].WeightText = "300"; rows[1].WeightText = "100"; rows[2].WeightText = "100";
                Pump(40);
                Check(rows[0].EffectiveText == "60.0%" && rows[1].EffectiveText == "20.0%", "preview recovers after correcting weights");
                Click(Find<Button>(dialog, "SaveWeightsButton"));
            });
            Click(title);
            Pump(220);
            if (_deferredError != null) throw new InvalidOperationException("Probability editor save failed", _deferredError);
            Check(File.Exists(store.WeightsPath), "saved hidden weights persisted");
            var savedWeights = store.LoadWeights();
            Check(savedWeights.Count == 3 && savedWeights["甲同学"] == 300 && savedWeights["乙同学"] == 100 && savedWeights["丙同学"] == 100, "custom distribution persisted exactly");
            Check(!Application.Current.Windows.OfType<ProbabilityDialog>().Any(), "valid save closes probability page");
            Check(window.IsEnabled && title.IsEnabled, "main interface resumes after closing hidden page");

            // A fresh window must load those hidden weights and show them again.
            window.Close(); Pump(220);
            window = new MainWindow(store);
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000; window.Top = -20000; window.ShowInTaskbar = false;
            window.Show(); Pump(400);
            title = Find<Button>(window, "RosterTitleButton");
            Check(Find<TextBlock>(window, "RosterCountText").Text == "3 人", "roster restored with hidden weights");
            ScheduleProbabilityDialog(delegate(ProbabilityDialog dialog)
            {
                var rows = ((ItemsControl)Find<ItemsControl>(dialog, "WeightItemsControl")).ItemsSource.Cast<WeightRow>().ToList();
                Check(rows[0].WeightText == "300" && rows[1].WeightText == "100" && rows[2].WeightText == "100", "saved weights reload into editor");
                Check(rows[0].EffectiveText == "60.0%" && rows[1].EffectiveText == "20.0%", "reloaded probabilities are recalculated");
                rows[0].WeightText = "0"; rows[1].WeightText = "100"; rows[2].WeightText = "0";
                Pump(40);
                Check(rows[1].EffectiveText == "100.0%" && rows[0].EffectiveText == "0.0%" && rows[2].EffectiveText == "0.0%", "zero weights preview as zero chance");
                Save(dialog, "22-probability-custom.png");
                Click(Find<Button>(dialog, "SaveWeightsButton"));
            });
            for (int i = 0; i < 10; i++) Click(title);
            Pump(220);
            if (_deferredError != null) throw new InvalidOperationException("Reloaded probability interaction failed", _deferredError);
            savedWeights = store.LoadWeights();
            Check(savedWeights["甲同学"] == 0 && savedWeights["乙同学"] == 100 && savedWeights["丙同学"] == 0, "zero probability persisted for specific names");

            // Only the positive-weight student can win, proving the main draw uses the hidden weights.
            var primary = Find<Button>(window, "PrimaryActionButton");
            var status = Find<TextBlock>(window, "PhaseStatusText");
            var winner = Find<TextBlock>(window, "WinnerNameText");
            Click(primary);
            Check(WaitUntil(delegate { return status.Text == "已定格"; }, 3200), "weighted draw froze");
            Pump(330);
            Check(winner.Text == "乙同学", "zero-weight students never win and only positive student is selected: " + winner.Text);
            Save(window, "24-probability-hidden-in-main.png");

            // Removing someone also forgets that person's hidden weight.
            var rosterItems = Find<ItemsControl>(window, "RosterItemsControl");
            var removeButton = FindVisualChildren<Button>(rosterItems).First(b => (b.CommandParameter as string) == "甲同学");
            Click(removeButton); Pump(180);
            savedWeights = store.LoadWeights();
            Check(savedWeights.Count == 2 && !savedWeights.ContainsKey("甲同学") && savedWeights["乙同学"] == 100 && savedWeights["丙同学"] == 0, "removed name is pruned from hidden weights");
            Check(Find<TextBlock>(window, "RosterCountText").Text == "2 人", "roster removal still works with weighted settings");

            // Restore equal odds from the hidden page and persist it.
            ScheduleProbabilityDialog(delegate(ProbabilityDialog dialog)
            {
                Click(Find<Button>(dialog, "RestoreDefaultsButton"));
                Pump(40);
                var rows = ((ItemsControl)Find<ItemsControl>(dialog, "WeightItemsControl")).ItemsSource.Cast<WeightRow>().ToList();
                Check(rows.Count == 2 && rows.All(r => r.WeightText == "100" && r.EffectiveText == "50.0%"), "restore defaults resets all remaining rows equally");
                Save(dialog, "23-probability-restored.png");
                Click(Find<Button>(dialog, "SaveWeightsButton"));
            });
            for (int i = 0; i < 10; i++) Click(title);
            Pump(220);
            if (_deferredError != null) throw new InvalidOperationException("Restore defaults interaction failed", _deferredError);
            savedWeights = store.LoadWeights();
            Check(savedWeights.Count == 2 && savedWeights["乙同学"] == 100 && savedWeights["丙同学"] == 100, "restored equal weights persisted");
            window.Close(); Pump(220);
        }

        private static void ScheduleAboutDialog(Action<AboutDialog> action)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher);
            int attempts = 0;
            timer.Interval = TimeSpan.FromMilliseconds(100);
            timer.Tick += delegate
            {
                var dialog = Application.Current.Windows.OfType<AboutDialog>().FirstOrDefault();
                if (dialog == null)
                {
                    if (++attempts > 40) { timer.Stop(); _deferredError = new InvalidOperationException("About dialog did not open"); }
                    return;
                }
                timer.Stop();
                try { action(dialog); }
                catch (Exception ex)
                {
                    _deferredError = ex;
                    try { dialog.Close(); } catch (InvalidOperationException) { }
                }
            };
            timer.Start();
        }

        private static void ScheduleProbabilityDialog(Action<ProbabilityDialog> action)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher);
            int attempts = 0;
            timer.Interval = TimeSpan.FromMilliseconds(100);
            timer.Tick += delegate
            {
                var dialog = Application.Current.Windows.OfType<ProbabilityDialog>().FirstOrDefault();
                if (dialog == null)
                {
                    if (++attempts > 40) { timer.Stop(); _deferredError = new InvalidOperationException("Probability dialog did not open after ten taps"); }
                    return;
                }
                timer.Stop();
                try { action(dialog); }
                catch (Exception ex)
                {
                    _deferredError = ex;
                    try { dialog.DialogResult = false; } catch (InvalidOperationException) { }
                }
            };
            timer.Start();
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                if (child is T) yield return (T)child;
                foreach (T nested in FindVisualChildren<T>(child)) yield return nested;
            }
        }

        private static void RunStorageFailureChecks()
        {
            // A real directory at the roster path makes the real store fail, without changing ACLs.
            string profile = Path.Combine(_outDir, "fault-profile");
            Directory.CreateDirectory(profile);
            string blockedRoster = Path.Combine(profile, "roster.txt");
            Directory.CreateDirectory(blockedRoster);
            var store = new AppStore(profile);
            ThemeManager.Apply(false);
            var window = new MainWindow(store);
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000; window.Top = -20000; window.ShowInTaskbar = false;
            window.Show(); Pump(400);
            var input = Find<TextBox>(window, "NamesInputBox");
            var add = Find<Button>(window, "AddNamesButton");
            var count = Find<TextBlock>(window, "RosterCountText");
            var feedback = Find<TextBlock>(window, "RosterFeedbackText");
            var primary = Find<Button>(window, "PrimaryActionButton");
            var label = Find<TextBlock>(window, "PrimaryActionLabel");
            var status = Find<TextBlock>(window, "PhaseStatusText");
            var drawCount = Find<TextBlock>(window, "DrawCountText");
            var winner = Find<TextBlock>(window, "WinnerNameText");
            var meta = Find<Border>(window, "WinnerMetaPanel");
            var ready = Find<StackPanel>(window, "ReadyPanel");
            var result = Find<StackPanel>(window, "ResultPanel");
            var reset = Find<Button>(window, "ResetButton");
            var items = Find<ItemsControl>(window, "RosterItemsControl");
            var inputPanel = Find<StackPanel>(window, "RosterInputPanel");
            Check(count.Text == "0 人", "fault window starts cleanly");
            input.Text = "测试甲\n测试乙";
            ScheduleDialogResponse(true, "11-save-failure.png");
            Click(add); Pump(250);
            Check(count.Text == "2 人" && feedback.Text == "已加入 2 位。目前只暂存在窗口中。", "failed save keeps edited names only in window: " + feedback.Text);
            Check(Directory.Exists(blockedRoster), "blocked destination remains intact");
            Check(!Directory.EnumerateFileSystemEntries(profile).Any(entry => Path.GetFileName(entry).StartsWith(".tmp-", StringComparison.Ordinal)), "failed save cleans its temporary file");

            // Remove the obstacle and perform an ordinary edit: the complete current roster is retried and persisted.
            Directory.Delete(blockedRoster);
            input.Text = "测试丙"; Click(add); Pump(250);
            Check(File.Exists(store.RosterPath), "retry saves the whole roster");
            Check(File.ReadAllLines(store.RosterPath).SequenceEqual(new[] { "测试甲", "测试乙", "测试丙" }), "retry includes earlier unsaved names");
            Check(count.Text == "3 人" && feedback.Text == "已加入 1 位。", "repaired save feedback: " + feedback.Text);

            // Freeze one result, then create another unsaved edit and interrupt the next spin by asking to close.
            Click(primary);
            Check(WaitUntil(delegate { return status.Text == "已定格"; }, 3200), "fault window baseline draw froze");
            Pump(380);
            string recorded = winner.Text;
            Check(drawCount.Text == "1" && recorded.Length > 0, "baseline recorded draw exists");
            // Another program holds the existing file open for reading: the last good file stays intact while replacement fails.
            using (var occupied = new FileStream(store.RosterPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                input.Text = "测试丁";
                ScheduleDialogResponse(true, null);
                Click(add); Pump(250);
                Check(count.Text == "4 人" && feedback.Text == "已加入 1 位。目前只暂存在窗口中。", "second edit is dirty after save failure");
                Check(File.ReadAllLines(store.RosterPath).SequenceEqual(new[] { "测试甲", "测试乙", "测试丙" }), "persisted roster remains the last good version");
                Check(!Directory.EnumerateFileSystemEntries(profile).Any(entry => Path.GetFileName(entry).StartsWith(".tmp-", StringComparison.Ordinal)), "occupied-file failure cleans its temporary file");

                Click(primary); Pump(130);
                Check(status.Text == "正在点名" && drawCount.Text == "1", "uncommitted preview has not changed recorded count");
                ScheduleDialogResponse(false, "12-unsaved-close-stay.png");
                window.Close(); Pump(260);
                Check(window.IsVisible, "choosing to stay keeps the window open");
                Check(status.Text == "已定格" && drawCount.Text == "1" && label.Text == "继续点名", "staying after a blocked exit restores the recorded stage");
                Check(winner.Text == recorded && meta.Visibility == Visibility.Visible && reset.IsEnabled, "previous recorded winner, metadata and reset return together");
            Check(ready.Visibility == Visibility.Collapsed && result.Visibility == Visibility.Visible, "restored winner replaces the ready panel on the visible stage");
                Check(items.IsEnabled && inputPanel.IsEnabled, "editing unlocks after abandoned preview");
                Check(count.Text == "4 人", "unsaved edits survive when user stays");
                Save(window, "13-restored-after-stay.png");

                // Explicitly accept losing the unsaved edit while the file is still occupied.
                ScheduleDialogResponse(true, "14-unsaved-close-exit.png");
                window.Close(); Pump(280);
                Check(!window.IsVisible, "explicit confirmation allows closing despite failed persistence");
                Check(File.ReadAllLines(store.RosterPath).SequenceEqual(new[] { "测试甲", "测试乙", "测试丙" }), "forced exit does not corrupt last good roster");
                Check(!Directory.EnumerateFileSystemEntries(profile).Any(entry => Path.GetFileName(entry).StartsWith(".tmp-", StringComparison.Ordinal)), "closing after failed saves leaves no temporary files");
            }
        }

        private static void ScheduleDialogResponse(bool confirm, string screenshotName)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher);
            int attempts = 0;
            timer.Interval = TimeSpan.FromMilliseconds(100);
            timer.Tick += delegate
            {
                var dialog = Application.Current.Windows.OfType<AppDialog>().FirstOrDefault();
                if (dialog == null)
                {
                    if (++attempts > 30) timer.Stop();
                    return;
                }
                timer.Stop();
                Check(!dialog.AllowsTransparency, "dialog uses an opaque native frame");
                if (screenshotName != null) Save(dialog, screenshotName);
                var cancel = Find<Button>(dialog, "CancelButton");
                var confirmButton = Find<Button>(dialog, "ConfirmButton");
                Console.WriteLine("dialog title=" + Find<TextBlock>(dialog, "DialogTitle").Text + " safeDefault=" + cancel.IsDefault + " cancelVisible=" + cancel.Visibility);
                var target = confirm ? confirmButton : cancel;
                target.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            };
            timer.Start();
        }

        private static T Find<T>(FrameworkElement root, string name) where T : class
        {
            var value = root.FindName(name) as T;
            if (value == null) throw new InvalidOperationException("Missing control " + name);
            return value;
        }

        private static void Click(ButtonBase button)
        {
            if (!button.IsEnabled) throw new InvalidOperationException("Button disabled: " + button.Name);
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        private static void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Check failed: " + name);
            _checks++;
        }

        private static bool WaitUntil(Func<bool> predicate, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (!predicate())
            {
                if (sw.ElapsedMilliseconds > timeoutMs) return false;
                Pump(16);
            }
            return true;
        }

        private static void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher);
            timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static void Save(Window window, string fileName)
        {
            window.UpdateLayout();
            int width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
            int height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(Path.Combine(_outDir, fileName))) encoder.Save(stream);
            Console.WriteLine("saved " + fileName + " " + width + "x" + height);
        }
    }
}