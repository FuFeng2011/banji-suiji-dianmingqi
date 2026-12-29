using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ClassRollCall.Core;
using ClassRollCall.Dialogs;
using ClassRollCall.Services;
using ClassRollCall.Themes;
using Microsoft.Win32;

namespace ClassRollCall
{
    public partial class MainWindow : Window
    {
        private enum RollPhase { Idle, Rolling, Revealed }
        private enum FeedbackTone { Success, Info, Error }

        private const double SidebarExpandedWidth = 332;
        private const double AutoRollMilliseconds = 1800;
        private const double ManualSlowdownMilliseconds = 220;
        private const int MaxImportBytes = 2 * 1024 * 1024;
        private const int HiddenProbabilityTapCount = 10;
        private static readonly TimeSpan RevealDuration = TimeSpan.FromMilliseconds(280);
        private static readonly Geometry PlayIcon = Geometry.Parse("M 2,0 L 17,9.5 L 2,19 Z");
        private static readonly Geometry StopIcon = Geometry.Parse("M 1,1 H 17 V 17 H 1 Z");
        private static readonly Geometry MaximizeIcon = Geometry.Parse("M 0.75,0.75 H 11.25 V 11.25 H 0.75 Z");
        private static readonly Geometry RestoreIcon = Geometry.Parse("M 2.5,2.5 H 11.25 V 11.25 H 2.5 Z M 0.75,8.25 V 0.75 H 8.25");

        private readonly AppStore _store;
        private readonly ObservableCollection<string> _names = new ObservableCollection<string>();
        private readonly RoundState _round = new RoundState();
        private readonly Dictionary<string, int> _weights = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly RandomNumberGenerator _random = RandomNumberGenerator.Create();
        private readonly Random _displayRandom = new Random();
        private readonly DispatcherTimer _rollTimer = new DispatcherTimer(DispatcherPriority.Render);
        private readonly Stopwatch _rollClock = new Stopwatch();

        private RollPhase _phase = RollPhase.Idle;
        private List<DrawnCandidate> _rollingCandidates;
        private DrawnCandidate _pendingResult;
        private double _autoFinishAt;
        private double _finishAt;
        private double _nextChangeAt;
        private bool _manualStop;
        private int _lastDisplayedIndex = -1;
        private bool _isSidebarOpen = true;
        private bool _rosterDirty;
        private Exception _lastSaveError;
        private int _rosterTitleTapCount;
        private Rect _normalDragBounds;
        private bool _hasNormalDragBounds;
        private bool _restoringForDrag;

        public MainWindow(AppStore store)
        {
            if (store == null) throw new ArgumentNullException("store");
            _store = store;
            InitializeComponent();
            VersionText.Text = AppInfo.Version;
            RosterItemsControl.ItemsSource = _names;
            _rollTimer.Tick += RollTimer_Tick;

            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;

            RefreshRosterUi();
            RefreshPhaseUi();
        }

        // ------------------------------------------------------------------
        // Window lifecycle and chrome
        // ------------------------------------------------------------------

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            RememberNormalBounds();
            try
            {
                List<string> saved = _store.LoadRoster();
                foreach (string name in saved) _names.Add(name);
                RefreshRosterUi();
                try
                {
                    Dictionary<string, int> savedWeights = _store.LoadWeights();
                    foreach (string name in _names)
                    {
                        int weight;
                        if (savedWeights.TryGetValue(name, out weight)) _weights[name] = WeightRules.Clamp(weight);
                    }
                }
                catch (Exception ex) when (AppStore.IsStorageException(ex))
                {
                    AppDialog.Notify(this, "概率设置未能读取",
                        "本机保存的点名概率这次没有读入，点名会先按名单内所有人机会相等处理。\n\n" + DescribeReadFailure(ex), true);
                }
            }
            catch (Exception ex) when (AppStore.IsStorageException(ex))
            {
                RefreshRosterUi();
                AppDialog.Notify(this, "名单未能读取",
                    "已保存的名单这次没有读入，程序先从空名单开始。\n\n" + DescribeReadFailure(ex) + "\n\n原来的名单文件仍保留在这台电脑上。", true);
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            WindowFrame.ApplyRoundedCorners(this, false);
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInteractiveSource(e.OriginalSource as DependencyObject)) return;
            if (e.ClickCount == 2)
            {
                ToggleMaximized();
                return;
            }
            try
            {
                Point pointer = e.GetPosition(this);
                if (WindowState == WindowState.Maximized || WindowFrame.IsArranged(this))
                {
                    PresentationSource source = PresentationSource.FromVisual(this);
                    Point screenPixels = PointToScreen(pointer);
                    Point screen = source != null && source.CompositionTarget != null
                        ? source.CompositionTarget.TransformFromDevice.Transform(screenPixels)
                        : screenPixels;
                    RestoreForDragAt(pointer, screen);
                }
                DragMove();
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        private void RestoreForDragAt(Point pointer, Point screenPoint)
        {
            double width = ActualWidth, height = ActualHeight;
            if (width <= 0 || height <= 0) return;
            Rect restore = _hasNormalDragBounds ? _normalDragBounds : RestoreBounds;
            if (restore.Width < MinWidth || restore.Height < MinHeight)
            {
                restore = RestoreBounds;
                if (restore.Width < MinWidth || restore.Height < MinHeight) return;
            }
            double horizontalRatio = Math.Max(0, Math.Min(1, pointer.X / width));
            double titleHeight = TitleBar.ActualHeight > 0 ? TitleBar.ActualHeight : 58;
            double titleOffset = Math.Max(0, Math.Min(pointer.Y, titleHeight));
            _restoringForDrag = true;
            try
            {
                WindowState = WindowState.Normal;
                Left = screenPoint.X - restore.Width * horizontalRatio;
                Top = screenPoint.Y - titleOffset;
                Width = restore.Width;
                Height = restore.Height;
                UpdateLayout();
                _normalDragBounds = new Rect(Left, Top, restore.Width, restore.Height);
                _hasNormalDragBounds = true;
            }
            finally { _restoringForDrag = false; }
        }

        private void RememberNormalBounds()
        {
            if (!IsLoaded || WindowState != WindowState.Normal || _restoringForDrag) return;
            if (double.IsNaN(Left) || double.IsNaN(Top) || ActualWidth <= 0 || ActualHeight <= 0) return;
            if (WindowFrame.IsArranged(this)) return;
            _normalDragBounds = new Rect(Left, Top, ActualWidth, ActualHeight);
            _hasNormalDragBounds = true;
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            RememberNormalBounds();
        }

        private bool IsInteractiveSource(DependencyObject source)
        {
            while (source != null && !ReferenceEquals(source, TitleBar))
            {
                if (source is ButtonBase) return true;
                source = source is Visual || source is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            return false;
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e) { WindowState = WindowState.Minimized; }

        private void MaximizeButton_Click(object sender, RoutedEventArgs e) { ToggleMaximized(); }

        private void ToggleMaximized()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) { Close(); }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            if (WindowShell == null) return;
            bool maximized = WindowState == WindowState.Maximized;
            WindowShell.CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(8);
            WindowShell.BorderThickness = maximized ? new Thickness(0) : new Thickness(1);
            SidebarSurface.CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(0, 0, 0, 8);
            if (maximized)
            {
                MaximizeButton.ToolTip = "还原";
            }
            else
            {
                MaximizeButton.ToolTip = "最大化";
            }
            WindowStateGlyph.Data = maximized ? RestoreIcon : MaximizeIcon;
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            RememberNormalBounds();
            if (WinnerNameText == null || _phase != RollPhase.Revealed) return;
            ApplyWinnerTypography();
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (_phase == RollPhase.Rolling)
            {
                // An unfinished spin is only a preview. It never becomes a recorded draw.
                // Leave a clean ready stage if the unsaved-roster prompt is cancelled below.
                AbandonRoll();
            }
            if (!_rosterDirty) return;
            if (TrySaveRoster()) return;
            bool exitAnyway = AppDialog.Confirm(this, "名单还没有保存",
                DescribeSaveFailure(_lastSaveError, "名单") + "\n\n现在退出，这次对名单的更改会丢失。", "仍要退出", "留在这里", true);
            if (!exitAnyway) e.Cancel = true;
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
            _rollTimer.Stop();
            _rollClock.Stop();
            _random.Dispose();
        }

        // ------------------------------------------------------------------
        // Appearance
        // ------------------------------------------------------------------

        private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate { ThemeManager.ApplySystemTheme(); }));
        }

        // ------------------------------------------------------------------
        // Roster drawer and editing
        // ------------------------------------------------------------------

        private void CollapseRosterButton_Click(object sender, RoutedEventArgs e) { SetSidebarOpen(false); }

        private void OpenRosterButton_Click(object sender, RoutedEventArgs e)
        {
            TapRosterTitle();
            SetSidebarOpen(true);
        }

        private void AboutButton_Click(object sender, RoutedEventArgs e)
        {
            if (_phase == RollPhase.Rolling) return;
            AboutDialog.ShowAbout(this);
        }

        private void RosterTitle_Click(object sender, RoutedEventArgs e)
        {
            TapRosterTitle();
        }

        private void TapRosterTitle()
        {
            if (_phase == RollPhase.Rolling) return;
            _rosterTitleTapCount++;
            if (_rosterTitleTapCount < HiddenProbabilityTapCount) return;
            _rosterTitleTapCount = 0;
            ProbabilityDialog.Edit(this, _names, _weights, SaveWeightsFromEditor);
        }

        private string SaveWeightsFromEditor(Dictionary<string, int> edited)
        {
            var next = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in _names)
            {
                int weight;
                if (edited.TryGetValue(name, out weight)) next[name] = WeightRules.Clamp(weight);
            }
            try
            {
                _store.SaveWeights(next);
            }
            catch (Exception ex) when (AppStore.IsStorageException(ex))
            {
                return DescribeSaveFailure(ex, "点名概率");
            }
            _weights.Clear();
            foreach (KeyValuePair<string, int> pair in next) _weights[pair.Key] = pair.Value;
            return null;
        }

        private void ForgetWeightsOutsideRoster()
        {
            if (_weights.Count == 0) return;
            var current = new HashSet<string>(_names, StringComparer.OrdinalIgnoreCase);
            var stale = new List<string>();
            foreach (string name in _weights.Keys) if (!current.Contains(name)) stale.Add(name);
            if (stale.Count == 0) return;
            foreach (string name in stale) _weights.Remove(name);
            try
            {
                _store.SaveWeights(_weights);
            }
            catch (Exception ex) when (AppStore.IsStorageException(ex))
            {
                AppDialog.Notify(this, "概率记录未能清理", "已移除的姓名，其概率记录暂时没能从本机清除。\n\n" + DescribeSaveFailure(ex, "点名概率"), true);
            }
        }

        private void SetSidebarOpen(bool open)
        {
            if (_isSidebarOpen == open) return;
            _isSidebarOpen = open;
            double from = SidebarSurface.ActualWidth;
            double to = open ? SidebarExpandedWidth : 0;
            if (from <= 0 && open) from = 0;
            SidebarSurface.BeginAnimation(WidthProperty, null);
            SidebarSurface.Width = from;
            if (open) SidebarSurface.Visibility = Visibility.Visible;
            OpenRosterButton.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            var motion = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(220));
            motion.EasingFunction = new CubicEase { EasingMode = open ? EasingMode.EaseOut : EasingMode.EaseIn };
            motion.Completed += delegate
            {
                if (_isSidebarOpen != open) return;
                SidebarSurface.BeginAnimation(WidthProperty, null);
                SidebarSurface.Width = to;
                SidebarSurface.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                if (_phase == RollPhase.Revealed) ApplyWinnerTypography();
            };
            SidebarSurface.BeginAnimation(WidthProperty, motion);
        }

        private void RefreshRosterUi()
        {
            RosterCountText.Text = _names.Count + " 人";
            EmptyRosterPanel.Visibility = _names.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ClearRosterButton.IsEnabled = _names.Count > 0;
        }

        private void ShowRosterFeedback(string message, FeedbackTone tone)
        {
            string key = tone == FeedbackTone.Error ? "DangerBrush" : tone == FeedbackTone.Success ? "SuccessBrush" : "AccentTextBrush";
            RosterFeedbackText.Foreground = (Brush)FindResource(key);
            RosterFeedbackText.Text = message;
            RosterFeedbackText.Visibility = Visibility.Visible;
        }

        private bool TrySaveRoster()
        {
            try
            {
                _store.SaveRoster(_names);
                _rosterDirty = false;
                _lastSaveError = null;
                return true;
            }
            catch (Exception ex) when (AppStore.IsStorageException(ex))
            {
                _rosterDirty = true;
                _lastSaveError = ex;
                return false;
            }
        }

        private bool SaveRosterWithNotice()
        {
            if (TrySaveRoster()) return true;
            AppDialog.Notify(this, "名单还没有保存", DescribeSaveFailure(_lastSaveError, "名单"), true);
            return false;
        }

        private void AddNamesButton_Click(object sender, RoutedEventArgs e)
        {
            if (_phase == RollPhase.Rolling) return;
            string text = NamesInputBox.Text;
            if (RosterRules.ParseNames(text).Count == 0)
            {
                ShowRosterFeedback("还没有可添加的姓名。请每行输入一个姓名。", FeedbackTone.Error);
                NamesInputBox.Focus();
                return;
            }
            AddResult result = RosterRules.Merge(_names, text);
            if (result.AddedCount == 0)
            {
                string unchanged = string.Format("这 {0} 位都已在名单中，没有新增。", result.DuplicateCount);
                ShowRosterFeedback(unchanged, FeedbackTone.Info);
                return;
            }
            NamesInputBox.Clear();
            RefreshRosterUi();
            bool saved = SaveRosterWithNotice();
            string message = string.Format("已加入 {0} 位", result.AddedCount);
            if (result.DuplicateCount > 0) message += string.Format("，跳过 {0} 位重复姓名", result.DuplicateCount);
            message += saved ? "。" : "。目前只暂存在窗口中。";
            ShowRosterFeedback(message, saved ? FeedbackTone.Success : FeedbackTone.Error);
        }

        private void RemoveNameButton_Click(object sender, RoutedEventArgs e)
        {
            if (_phase == RollPhase.Rolling) return;
            var button = sender as Button;
            string name = button == null ? null : button.CommandParameter as string;
            if (string.IsNullOrEmpty(name) || !_names.Remove(name)) return;
            ForgetWeightsOutsideRoster();
            RefreshRosterUi();
            bool saved = SaveRosterWithNotice();
            if (saved) ShowRosterFeedback("已从名单中删除「" + name + "」。", FeedbackTone.Info);
            else ShowRosterFeedback("已从窗口中删除，但还没有保存到本机。", FeedbackTone.Error);
        }

        private void ClearRosterButton_Click(object sender, RoutedEventArgs e)
        {
            if (_phase == RollPhase.Rolling || _names.Count == 0) return;
            bool confirmed = AppDialog.Confirm(this, "清空名单",
                "确定要清空名单里的全部姓名吗？\n\n名单会从这台电脑上移除。已点名的次数和本轮记录不会因此重置。", "清空名单", "取消", true);
            if (!confirmed) return;
            _names.Clear();
            ForgetWeightsOutsideRoster();
            RefreshRosterUi();
            bool saved = SaveRosterWithNotice();
            ShowRosterFeedback(saved ? "名单已清空。" : "窗口中的名单已清空，但本机保存的文件没有改动。", saved ? FeedbackTone.Info : FeedbackTone.Error);
        }

        private void ImportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_phase == RollPhase.Rolling) return;
            var picker = new OpenFileDialog();
            picker.Title = "选择名单文件";
            picker.Filter = "名单文件 (*.txt;*.csv;*.tsv;*.xlsx)|*.txt;*.csv;*.tsv;*.xlsx|文本文件 (*.txt)|*.txt|CSV 表格 (*.csv)|*.csv|制表符表格 (*.tsv)|*.tsv|Excel 工作簿 (*.xlsx)|*.xlsx";
            picker.CheckFileExists = true;
            picker.Multiselect = false;
            if (picker.ShowDialog(this) != true) return;
            try
            {
                long length = new FileInfo(picker.FileName).Length;
                if (length > MaxImportBytes)
                {
                    AppDialog.Notify(this, "这个文件太大了", "为了保持界面流畅，一次只能读取 2 MB 以内的名单文件。\n\n如果名单很多，可以先把它分成几个较小的文件，再分别导入。", true);
                    return;
                }
                IList<string> imported = RosterImport.ReadNames(picker.FileName);
                AddResult result = RosterRules.MergeNames(_names, imported);
                if (result.AddedCount == 0 && result.DuplicateCount == 0)
                {
                    ShowRosterFeedback("这个文件里没有识别到姓名。请确认姓名所在列有表头，或每行写一个姓名。", FeedbackTone.Error);
                    return;
                }
                if (result.AddedCount == 0)
                {
                    ShowRosterFeedback(string.Format("文件中的 {0} 位姓名都已在名单中，没有新增。", result.DuplicateCount), FeedbackTone.Info);
                    return;
                }
                RefreshRosterUi();
                bool saved = SaveRosterWithNotice();
                string message = string.Format("已从文件中加入 {0} 位", result.AddedCount);
                if (result.DuplicateCount > 0) message += string.Format("，跳过 {0} 位重复姓名", result.DuplicateCount);
                message += saved ? "。" : "。目前只暂存在窗口中。";
                ShowRosterFeedback(message, saved ? FeedbackTone.Success : FeedbackTone.Error);
            }
            catch (RosterImportException ex)
            {
                ShowRosterFeedback("导入没有完成。", FeedbackTone.Error);
                AppDialog.Notify(this, "没能识别这个文件", ex.Message, true);
            }
            catch (Exception ex) when (AppStore.IsStorageException(ex))
            {
                ShowRosterFeedback("导入没有完成。", FeedbackTone.Error);
                AppDialog.Notify(this, "没能读取文件", DescribeReadFailure(ex), true);
            }
        }

        // ------------------------------------------------------------------
        // Roll call
        // ------------------------------------------------------------------

        private void ExcludeDrawn_Changed(object sender, RoutedEventArgs e)
        {
            // The switch only affects the next draw. It never edits this round's record.
        }

        private void PrimaryActionButton_Click(object sender, RoutedEventArgs e)
        {
            if (_phase == RollPhase.Rolling)
            {
                BeginManualStop();
                return;
            }
            StartRoll();
        }

        private void StartRoll()
        {
            if (_phase == RollPhase.Rolling) return;
            if (_names.Count == 0)
            {
                AppDialog.Notify(this, "名单还是空的", "先在左侧添加姓名，或导入一个名单文件，然后再开始点名。", false);
                return;
            }
            bool excludeDrawn = ExcludeDrawnCheckBox.IsChecked == true;
            List<DrawnCandidate> candidates = _round.GetCandidates(_names, excludeDrawn);
            if (candidates.Count == 0)
            {
                AppDialog.Notify(this, "这一轮已经全部点过了", "本轮每位同学都已经点过一次。可以重置本轮，或者关闭「排除已抽中」，让所有人重新参与。", false);
                return;
            }
            var eligible = new List<DrawnCandidate>();
            foreach (DrawnCandidate candidate in candidates)
            {
                if (WeightRules.ForName(_weights, candidate.Name) > 0) eligible.Add(candidate);
            }
            if (eligible.Count == 0)
            {
                AppDialog.Notify(this, "暂时没有可抽取的姓名", "当前剩余候选中没有被点到的机会。可以重置本轮、关闭「排除已抽中」，或检查概率设置后再试。", false);
                return;
            }
            DrawnCandidate chosen = null;
            try
            {
                chosen = WeightedPicker.Pick(eligible, _weights, _random);
            }
            catch (CryptographicException)
            {
                AppDialog.Notify(this, "没能开始点名", "系统这次没有成功生成随机结果，点名还没有开始，次数也没有变化。请稍后再试一次。", true);
                return;
            }
            if (chosen == null) return;

            _pendingResult = chosen;
            _rollingCandidates = eligible;
            _phase = RollPhase.Rolling;
            _manualStop = false;
            _lastDisplayedIndex = -1;
            _autoFinishAt = AutoRollMilliseconds;
            _finishAt = AutoRollMilliseconds;
            _nextChangeAt = 0;

            WinnerHalo.BeginAnimation(OpacityProperty, null);
            WinnerHalo.Opacity = 0;
            WinnerScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            WinnerScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            WinnerScale.ScaleX = 1;
            WinnerScale.ScaleY = 1;
            ReadyPanel.Visibility = Visibility.Collapsed;
            ResultPanel.Visibility = Visibility.Visible;
            WinnerMetaPanel.Visibility = Visibility.Collapsed;
            WinnerNameText.FontSize = 32;
            WinnerNameText.MaxWidth = double.PositiveInfinity;
            WinnerNameText.TextWrapping = TextWrapping.Wrap;
            WinnerNameText.Text = chosen.Name;
            RefreshPhaseUi();

            _rollClock.Restart();
            _rollTimer.Interval = TimeSpan.FromMilliseconds(16);
            _rollTimer.Start();
        }

        private void BeginManualStop()
        {
            if (_phase != RollPhase.Rolling || _manualStop) return;
            _manualStop = true;
            double elapsed = _rollClock.Elapsed.TotalMilliseconds;
            _finishAt = Math.Min(_finishAt, Math.Min(_autoFinishAt, elapsed + ManualSlowdownMilliseconds));
            double due = Math.Min(_finishAt, _nextChangeAt);
            double wait = Math.Max(1, due - elapsed);
            _rollTimer.Stop();
            _rollTimer.Interval = TimeSpan.FromMilliseconds(wait);
            _rollTimer.Start();
        }

        private void RollTimer_Tick(object sender, EventArgs e)
        {
            if (_phase != RollPhase.Rolling) return;
            double elapsed = _rollClock.Elapsed.TotalMilliseconds;
            if (elapsed >= _finishAt)
            {
                FinishRoll();
                return;
            }
            if (elapsed >= _nextChangeAt)
            {
                ShowRollingCandidate();
                double progress = Math.Max(0, Math.Min(1, elapsed / _finishAt));
                // The preview slows from roughly 26 names a second to about 3, then settles on the winner.
                double interval = 38 + 230 * Math.Pow(progress, 2.2);
                _nextChangeAt = elapsed + interval;
            }
            double remaining = Math.Max(1, _finishAt - elapsed);
            double untilNext = Math.Max(1, _nextChangeAt - elapsed);
            _rollTimer.Interval = TimeSpan.FromMilliseconds(Math.Min(remaining, untilNext));
        }

        private void ShowRollingCandidate()
        {
            if (_rollingCandidates == null || _rollingCandidates.Count == 0) return;
            int count = _rollingCandidates.Count;
            int index = _displayRandom.Next(count);
            if (count > 1 && index == _lastDisplayedIndex) index = (index + 1 + _displayRandom.Next(count - 1)) % count;
            _lastDisplayedIndex = index;
            WinnerNameText.Text = _rollingCandidates[index].Name;
        }

        private void FinishRoll()
        {
            _rollTimer.Stop();
            _rollClock.Stop();
            DrawnCandidate winner = _pendingResult;
            _pendingResult = null;
            _rollingCandidates = null;
            _manualStop = false;
            if (winner == null)
            {
                _phase = RollPhase.Idle;
                RefreshPhaseUi();
                return;
            }
            _round.Record(winner);
            DisplayRecordedResult();
            PlayRevealMotion();
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            if (_phase == RollPhase.Rolling) return;
            _round.Reset();
            _pendingResult = null;
            _rollingCandidates = null;
            _phase = RollPhase.Idle;
            DrawCountText.Text = "0";
            ShowReadyStage();
        }

        private void AbandonRoll()
        {
            _rollTimer.Stop();
            _rollClock.Stop();
            _pendingResult = null;
            _rollingCandidates = null;
            _manualStop = false;
            _phase = RollPhase.Idle;
            ShowReadyStage();
            // Cancelling exit must not erase a result that was already frozen before this preview.
            if (_round.DrawCount > 0) DisplayRecordedResult();
        }

        private void DisplayRecordedResult()
        {
            _phase = RollPhase.Revealed;
            ReadyPanel.Visibility = Visibility.Collapsed;
            ResultPanel.Visibility = Visibility.Visible;
            DrawCountText.Text = _round.DrawCount.ToString();
            WinnerNameText.Text = _round.LastName;
            DrawOrdinalText.Text = string.Format("第 {0} 次点名", _round.DrawCount);
            RosterOrdinalText.Text = string.Format("名单序号 {0}", _round.LastOrdinal);
            WinnerMetaPanel.Visibility = Visibility.Visible;
            ApplyWinnerTypography();
            RefreshPhaseUi();
        }

        private void ShowReadyStage()
        {
            WinnerScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            WinnerScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            WinnerScale.ScaleX = 1;
            WinnerScale.ScaleY = 1;
            WinnerHalo.BeginAnimation(OpacityProperty, null);
            WinnerHalo.Opacity = 0;
            WinnerNameText.Text = string.Empty;
            WinnerNameText.MaxWidth = double.PositiveInfinity;
            WinnerMetaPanel.Visibility = Visibility.Collapsed;
            ResultPanel.Visibility = Visibility.Collapsed;
            ReadyPanel.Visibility = Visibility.Visible;
            RefreshPhaseUi();
        }

        private void RefreshPhaseUi()
        {
            bool rolling = _phase == RollPhase.Rolling;
            RosterItemsControl.IsEnabled = !rolling;
            RosterInputPanel.IsEnabled = !rolling;
            ExcludeDrawnCheckBox.IsEnabled = !rolling;
            ResetButton.IsEnabled = !rolling && _phase == RollPhase.Revealed;
            AboutButton.IsEnabled = !rolling;
            PrimaryActionButton.Style = (Style)FindResource(rolling ? "RollCallStopButtonStyle" : "RollCallPrimaryButtonStyle");
            if (rolling)
            {
                PrimaryActionLabel.Text = "停止";
                PrimaryActionIcon.Data = StopIcon;
                PrimaryActionButton.ToolTip = "定格在这一位";
                PhaseStatusText.Text = "正在点名";
            }
            else
            {
                bool hasResult = _phase == RollPhase.Revealed;
                PrimaryActionLabel.Text = hasResult ? "继续点名" : "开始点名";
                PrimaryActionIcon.Data = PlayIcon;
                PrimaryActionButton.ToolTip = hasResult ? "继续下一位" : "开始随机点名";
                PhaseStatusText.Text = hasResult ? "已定格" : "准备就绪";
            }
        }

        private void ApplyWinnerTypography()
        {
            double availableWidth = Math.Max(120, StageArea.ActualWidth);
            double nameHeight = Math.Max(84, StageArea.ActualHeight - 64);
            // Measure the natural glyph run. A MaxWidth on the element clamps DesiredSize without making the text fit.
            WinnerNameText.MaxWidth = double.PositiveInfinity;
            WinnerNameText.TextWrapping = TextWrapping.Wrap;

            double chosen = 48;
            bool found = false;
            // Prefer one generous line. Keep the name as large as the stage allows.
            WinnerNameText.TextWrapping = TextWrapping.NoWrap;
            for (double size = 96; size >= 60; size -= 2)
            {
                WinnerNameText.FontSize = size;
                WinnerNameText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (WinnerNameText.DesiredSize.Width <= availableWidth && WinnerNameText.DesiredSize.Height <= nameHeight)
                {
                    chosen = size;
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                // A longer name may use two lines. Never go below 48 px.
                WinnerNameText.TextWrapping = TextWrapping.Wrap;
                for (double size = 96; size >= 48; size -= 2)
                {
                    WinnerNameText.FontSize = size;
                    WinnerNameText.Measure(new Size(availableWidth, double.PositiveInfinity));
                    if (WinnerNameText.DesiredSize.Width <= availableWidth + 0.5 && WinnerNameText.DesiredSize.Height <= nameHeight)
                    {
                        chosen = size;
                        found = true;
                        break;
                    }
                }
            }
            WinnerNameText.FontSize = chosen;
            WinnerNameText.MaxWidth = availableWidth;
            WinnerNameText.InvalidateMeasure();
        }

        private void PlayRevealMotion()
        {
            var grow = new DoubleAnimation(0.82, 1, RevealDuration);
            grow.EasingFunction = new BackEase { Amplitude = 0.28, EasingMode = EasingMode.EaseOut };
            WinnerScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            var growY = grow.Clone();
            WinnerScale.BeginAnimation(ScaleTransform.ScaleYProperty, growY);
            var halo = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260));
            halo.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            WinnerHalo.BeginAnimation(OpacityProperty, halo);
        }

        // ------------------------------------------------------------------
        // Plain-language explanations for local storage failures
        // ------------------------------------------------------------------

        private static string DescribeReadFailure(Exception ex)
        {
            if (ex is UnauthorizedAccessException || ex is SecurityException)
                return "系统拒绝了对这个文件的访问。请确认当前账户有权读取它，或请电脑管理员检查权限。";
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                return "没有找到这个文件，它可能已被移动、改名或删除。";
            if (ex is IOException)
                return "这个文件可能正被其他程序占用，或它所在的磁盘暂时不可用。请关闭占用它的程序后再试。";
            return "这个文件的位置或名称无法使用，请换一个文件再试。";
        }

        private static string DescribeSaveFailure(Exception ex, string subject)
        {
            if (ex is UnauthorizedAccessException || ex is SecurityException)
                return subject + "没能保存到这台电脑：系统拒绝了写入权限。请检查当前账户的权限，或请电脑管理员允许写入本机的应用数据文件夹。";
            if (ex is IOException)
                return subject + "没能保存到这台电脑：文件可能正被其他程序占用，或磁盘空间不足。请关闭占用它的程序后重试。";
            return subject + "没能保存到这台电脑：本机的保存位置暂时不可用。请稍后重试。";
        }
    }
}