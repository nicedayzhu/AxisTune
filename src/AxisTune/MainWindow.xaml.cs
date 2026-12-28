using AxisTune.Core;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace AxisTune
{
    public partial class MainWindow : Window
    {
        readonly string home;
        readonly bool previewOnly;
        readonly Preferences prefs;
        readonly Journal journal;
        readonly IBackend supplied;
        IBackend backend;
        readonly Calibration session = new Calibration();
        Snapshot state = new Snapshot { State = DriverState.Unavailable };
        Target device;
        Receipt undo;
        MouseInput mouse;
        readonly Stopwatch clock = new Stopwatch();
        // Housekeeping only. Trajectory rendering is driven by CompositionTarget.
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
        readonly CaptureSession capture;
        TimeSpan lastFrame = TimeSpan.MinValue;
        bool resume;
        readonly DispatcherTimer change = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        bool recording, busy, loading = true, changing, staleDevices, closing, writeLock;
        bool inputUnavailable, dirtyChart, invalidDraft;
        double editOrigin;
        string foreign;
        IntPtr measuredHandle;
        double baseline, draft;
        int lastCount, lastReject;
        bool HasPanel => Overlay.Visibility == Visibility.Visible;
        bool HasDevice => device != null && state.Ready && !device.Disabled;
        bool InvalidBase => HasDevice && !Angles.Valid(device.Angle);
        bool AdviceAllowed => (state.Ready && device != null && !device.Disabled && !device.Distorted && !InvalidBase) ||
                              state.OfflineMeasurement;
        double? Advice => AdviceAllowed && session.Result != null && session.Result.Stable &&
            Angles.Valid(session.Result.Correction(baseline)) ? session.Result.Correction(baseline) : (double?)null;

        internal MainWindow(string root, Preferences preferences, Journal history, IBackend testBackend = null, bool preview = false,
            UpdateChecker updateChecker = null)
        {
            home = root;
            prefs = preferences;
            journal = history;
            supplied = testBackend;
            previewOnly = preview;
            updates = previewOnly ? null : updateChecker;
            InitializeComponent();
            InitTuning();
            Title = Program.ProductName + " · 鼠标角度校准";
            if (previewOnly)
            {
                Title = Program.ProductName + " · 只读体验";
                Caption.Text = "角度校准   /   只读体验";
            }
            Chart.Data = session;
            capture = new CaptureSession(Chart);
            session.Continuous = !prefs.QuickMeasure;
            Quick.IsChecked = prefs.QuickMeasure;
            Continuous.IsChecked = !prefs.QuickMeasure;
            PreviewMouseDown += (_, e) =>
            {
                if (recording && (e.ChangedButton == MouseButton.Right || e.ChangedButton == MouseButton.Left))
                {
                    e.Handled = true;
                    Stop(true);
                }
            };
            Chart.LostMouseCapture += (_, __) => { if (recording) Stop(true); };
            ApplyTheme();
            var area = SystemParameters.WorkArea;
            Width = Math.Min(Width, Math.Max(MinWidth, area.Width - 32));
            Height = Math.Min(Height, Math.Max(MinHeight, area.Height - 32));
            tick.Tick += Tick;
            change.Tick += async (_, __) => { change.Stop(); if (!HasPanel && !InTune && !busy && !closing) await RefreshAsync(true); else staleDevices = true; };
            Loaded += Start;
            Closing += ClosingWindow;
            Closed += (_, __) => { closing = true; ReleaseRecording(); DisposeTuning(); change.Stop(); mouse?.Dispose(); };
        }
        void ApplyTheme()
        {
            Theme.Set(this, prefs.Dark);
            ThemeGlyph.Data = Geometry.Parse(prefs.Dark ?
                "M15 10 A5 5 0 1 1 5 10 A5 5 0 1 1 15 10 M10 0 V2 M10 18 V20 M0 10 H2 M18 10 H20 M3 3 L4.5 4.5 M15.5 15.5 L17 17 M17 3 L15.5 4.5 M4.5 15.5 L3 17" :
                "M 18 13 A 8 8 0 1 1 10 2 A 7 7 0 0 0 18 13 Z");
            Chart.InvalidateVisual();
            ResponseChart.InvalidateVisual();
        }
        void ToggleTheme(object sender, RoutedEventArgs e)
        {
            prefs.Dark = !prefs.Dark;
            ApplyTheme();
            SavePreferences();
        }
        void SavePreferences()
        {
            try
            {
                prefs.Save(home);
            }
            catch (Exception e) { Say("无法保存本地偏好。" + e.Message, true); }
        }
        void Minimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
        void Maximize(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized)
                SystemCommands.RestoreWindow(this);
            else
                SystemCommands.MaximizeWindow(this);
        }
        void StateChange(object sender, EventArgs e)
        {
            if (Frame == null)
                return;
            bool big = WindowState == WindowState.Maximized;
            Frame.Margin = big ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 4) : new Thickness(0);
            MaxIcon.Data = Geometry.Parse(big ? "M3 2 V0 H13 V10 H11 M1 3 H10 V12 H1 Z" : "M1 1 H12 V12 H1 Z");
        }
        void ExitApp(object sender, RoutedEventArgs e) => Close();
        void ClosingWindow(object sender, CancelEventArgs e)
        {
            if (writeLock)
            {
                e.Cancel = true;
                Say("正在回读驱动设置，请稍候。");
            }
        }
        void Fit(object sender, SizeChangedEventArgs e)
        {
            if (PageScale == null)
                return;
            double scale = Math.Min(1, Math.Min((ActualWidth - 4) / 968.0, (ActualHeight - 58) / 607.0));
            if (scale > 0)
                PageScale.ScaleX = PageScale.ScaleY = scale;
        }

        async void Start(object sender, RoutedEventArgs e)
        {
            if (supplied == null)
            {
                try
                {
                    mouse = new MouseInput(new WindowInteropHelper(this).Handle);
                    mouse.Delta += Motion;
                    mouse.DevicesChanged += DeviceChanged;
                }
                catch (Exception) { inputUnavailable = true; }
            }
            loading = false;
            await RefreshAsync(false);
            if (updates != null && !closing)
            {
                Closed += (_, __) => updateLifetime.Cancel();
                Activated += (_, __) => CheckForUpdates(false);
                CheckForUpdates(false);
            }
        }
        void DeviceChanged()
        {
            if (recording)
                Stop(false);
            staleDevices = true;
            if (InTune)
                RefreshTuneStatus();
            change.Stop();
            change.Start();
        }
        void Say(string text, bool warning = false)
        {
            Status.Text = text;
            Status.SetResourceReference(ForegroundProperty, warning ? "Danger" : "Subtle");
        }
        void ReadyText()
        {
            if (inputUnavailable)
            {
                Say("无法注册相对鼠标输入。请重新打开程序。", true);
                return;
            }
            if (state.State == DriverState.Removing)
            {
                Say("驱动将在重启后移除。");
                return;
            }
            if (device?.Disabled == true)
            {
                Say("已暂停这只鼠标的处理。可在「高级调校」的「设备」中启用。", true);
                return;
            }
            if (InvalidBase)
            {
                Say("当前角度超出 ±45°，请先在原工具中恢复。", true);
                return;
            }
            if (device?.Distorted == true)
            {
                Say("此配置有角度吸附或方向倍率。请先关闭这些设置，再使用测量建议。", true);
                return;
            }
            if (!state.Ready && state.State != DriverState.Missing)
            {
                Say(state.Advice, true);
                return;
            }
            if (device == null)
            {
                Say("开始测量后将识别第一只移动的鼠标，也可在上方手动选择。");
                return;
            }
            Say(!state.Ready ? "预览模式。可离线测量，暂未改变系统输入。" :
                "已读取当前角度。拖动滑块只会预览，确认应用后才会更改鼠标输入。");
        }
        void SetBusy(bool value)
        {
            busy = value;
            Refresh.IsEnabled = PickDevice.IsEnabled = DriverButton.IsEnabled = SettingsButton.IsEnabled = Presets.IsEnabled = Help.IsEnabled = !value;
            if (!loading)
                UpdateView();
        }
        Snapshot Inspect()
        {
            try
            {
                if (supplied == null)
                    Assets.Libraries(Components.LibraryRoot);
                backend = supplied ?? Assets.Open(journal);
                if (previewOnly)
                    backend = new PreviewBackend(backend);
                var snapshot = backend.Inspect();
                if (snapshot.State == DriverState.MissingRuntime && supplied == null)
                    snapshot.VerifiedNoDriver = !Assets.DriverPresent;
                return snapshot;
            }
            catch (Exception e)
            {
                backend = null;
                var failure = new Snapshot { State = Assets.LoadProblem(e) ? DriverState.MissingRuntime : DriverState.BrokenFiles, Error = e.GetBaseException().Message };
                if (failure.State == DriverState.MissingRuntime && supplied == null)
                {
                    try
                    {
                        failure.VerifiedNoDriver = !Assets.DriverPresent;
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (System.Security.SecurityException) { }
                }
                return failure;
            }
        }
        async Task RefreshAsync(bool keep)
        {
            if (InTune || recording || busy || closing)
                return;
            SetBusy(true);
            Say("正在读取鼠标和驱动状态…");
            string id = keep ? device?.Id : prefs.LastDevice;
            var previous = state;
            var result = await Task.Run(Inspect);
            if (closing)
                return;
            state = result;
            staleDevices = false;
            var selected = state.Find(id);
            if (selected == null && !keep && state.Targets.Count == 1)
                selected = state.Targets[0];
            bool handleGone = resume && measuredHandle != IntPtr.Zero && selected != null && Array.IndexOf(selected.Handles, measuredHandle) < 0;
            bool reset = handleGone || !keep || previous.Fingerprint != state.Fingerprint || previous.State != state.State || device?.Id != selected?.Id;
            device = selected;
            undo = state.Ready ? journal.Recover(state.Fingerprint) : null;
            DriverStatus.Text = state.Status;
            DriverButton.ToolTip = previewOnly ? "查看只读体验说明" : state.Advice;
            DriverDot.SetResourceReference(ShapeFill, state.Ready ? "Ok" : "Dot");
            if (reset)
                ResetForTarget();
            SetBusy(false);
            ReadyText();
        }
        static readonly DependencyProperty ShapeFill = System.Windows.Shapes.Shape.FillProperty;
        async void Reload(object sender, RoutedEventArgs e) => await RefreshAsync(true);
        void ResetForTarget()
        {
            resume = false;
            session.Clear();
            baseline = HasDevice ? device.Angle : 0;
            SetDraft(Angles.Valid(baseline) ? baseline : 0);
        }
        void WindowKey(object sender, KeyEventArgs e)
        {
            if (InTune && !HasPanel && GuideKeyDown(e))
                return;
            if (e.Key == Key.Escape)
            {
                if (HasPanel)
                    HideDialog(null, null);
                else if (InTune)
                    CloseTuning(null, null);
                else if (recording)
                    Stop(session.Continuous);
                else if (ValueBox.IsKeyboardFocusWithin)
                {
                    SetDraft(editOrigin);
                    Range.Focus();
                }
                e.Handled = true;
                return;
            }
            if (InTune || HasPanel || busy || Keyboard.FocusedElement is TextBox)
                return;
            if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None && !e.IsRepeat)
            {
                if (recording || !(Keyboard.FocusedElement is Button btn) || btn == MeasureButton)
                {
                    ToggleMeasure(null, null);
                    e.Handled = true;
                }
            }
        }
        void LoseFocus(object sender, EventArgs e)
        {
            DismissGuide();
            if (recording)
                Stop(session.Continuous);
        }

        void UpdateView()
        {
            if (loading)
                return;
            DisplayUpdateNotice();
            bool free = !busy && !recording;
            MouseName.Text = device?.Label ?? "自动识别鼠标";
            PickDevice.ToolTip = device?.Id ?? "测量时按第一只移动的鼠标识别";
            AdvancedButton.IsEnabled = PickDevice.IsEnabled = Refresh.IsEnabled = Presets.IsEnabled = SettingsButton.IsEnabled = Help.IsEnabled = DriverButton.IsEnabled = free;
            AngleBox.IsEnabled = Range.IsEnabled = free;
            Zero.IsEnabled = free && Math.Abs(draft) > .001;
            Minus.IsEnabled = draft > -Angles.Limit;
            Plus.IsEnabled = draft < Angles.Limit;
            UndoButton.IsEnabled = free && !previewOnly && state.Ready && undo != null && undo.After == state.Fingerprint && state.Find(undo.DeviceId) != null;
            Clear.IsEnabled = free && (session.Packets > 0 || session.Rejected > 0);
            MeasureModes.IsEnabled = free;
            CopyResult.IsEnabled = free && session.Result != null;
            CopyResult.Visibility = recording ? Visibility.Collapsed : Visibility.Visible;
            SampleCount.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
            PlotTitle.Text = recording ? "实时轨迹" : "横移轨迹";
            Chart.ToolTip = recording ? null : "点击开始或继续测量。测量时暂时锁定指针，右键或空格可释放。";
            MeasureButton.IsEnabled = !busy && !inputUnavailable;
            MeasureLabel.Text = recording ? (session.Continuous ? "暂停测量" : "结束测量")
                : resume ? "继续测量" : session.Strokes.Count > 0 ? "重新测量" : "开始测量";
            PlayGlyph.Data = Geometry.Parse(recording ? "M1 1 H14 V14 H1 Z" : "M1 1 L12 8 L1 15 Z");
            Apply.Style = (Style)FindResource(state.Ready ? "Primary" : "Btn");
            Apply.Content = busy ? (writeLock ? "写入并核对中…" : "正在读取…") : !state.Ready ? "驱动管理" : device == null ? "选择鼠标" : "应用到鼠标";
            Apply.IsEnabled = free && !invalidDraft && (!state.Ready || device == null || (HasDevice && !InvalidBase && Math.Abs(device.Angle - draft) > .00001));
            if (previewOnly)
            {
                Apply.Content = "复制预览角度";
                Apply.IsEnabled = free && !invalidDraft && Angles.Valid(draft);
            }
            Current.Text = !state.Ready ? "未连接" : device == null ? "未选择" : device.Disabled ? "已禁用" : Angles.CurrentLabel(device.Angle);
            var rec = Advice;
            Recommended.Text = rec.HasValue ? Angles.Label(rec.Value) : "—";
            Recommended.SetResourceReference(ForegroundProperty, rec.HasValue ? "Blue" : "Muted");
            Adopt.IsEnabled = free && rec.HasValue && Math.Abs(draft - rec.Value) > .001;
            var result = session.Result;
            if (invalidDraft)
                Detail.Text = "请输入 −45 到 +45 之间的角度，可精确到 0.1°。";
            else if (recording)
                Detail.Text = session.Continuous ? "左右往返，稳定后可随时右键暂停。再点轨迹区继续，清空可重新开始。" :
                    "自然地左右横移。稳定完成 6 次单程后会自动结束。";
            else if (InvalidBase || device?.Disabled == true)
                Detail.Text = "请先检查当前鼠标的驱动设置。";
            else if (device?.Distorted == true)
                Detail.Text = "检测到角度吸附或非等比设置，已暂停角度建议。";
            else if (previewOnly)
                Detail.Text = rec.HasValue ? "点击「采用」查看校准前后的轨迹。可以复制角度或保存为本地方案。" : "只读体验可自由测量、预览和保存。所有操作都不会写入鼠标驱动。";
            else if (state.State == DriverState.Removing)
                Detail.Text = "请保存工作，重新启动 Windows 完成卸载。";
            else if (!state.Ready)
                Detail.Text = state.State == DriverState.Missing ? "无需驱动即可测量和保存方案。应用到鼠标需先安装 Raw Accel。" : state.Advice;
            else if (device == null)
                Detail.Text = "选定鼠标后可单独修改它的角度。同一硬件 ID 的设备将共用设置。";
            else if (result != null && !result.Stable)
                Detail.Text = "两边的横移结果还不够一致。请放松握姿，往返 3 次后再试。";
            else if (result != null && !rec.HasValue)
                Detail.Text = "建议值超出 ±45°。请检查当前设置并重新测量。";
            else
                Detail.Text = rec.HasValue ? "建议角度已计入当前设置。应用后请再测一次，观察剩余偏移。" :
                "正值顺时针旋转，负值逆时针旋转。只改当前鼠标的角度，保留其他参数。";
            UpdatePlot();
        }
        void UpdatePlot()
        {
            var result = session.Result;
            int count = session.Strokes.Count;
            Passes.Text = session.Total.ToString();
            GoalText.Text = session.Continuous || count > Calibration.Goal ? " 次" : " / 6";
            Residual.Text = result != null ? Angles.Label(result.Residual) : "—";
            Stability.Text = result == null ? "—" : result.Stable ? "稳定" : !result.Bidirectional ? "需往返" :
                count < Calibration.Goal ? "采集中" : "需复测";
            if (!recording && result != null && !result.Stable && result.Bidirectional)
                Stability.Text = "需复测";
            Stability.ToolTip = result == null ? null :
                "已采用 " + result.Accepted + " / " + count + " 条轨迹，角度离散程度 " + Angles.Label(result.Spread) + "。";
            Stability.SetResourceReference(ForegroundProperty, result?.Stable == true ? "Ok" : "Text");
            Chart.Running = recording;
            Chart.Delta = draft - baseline;
            Legend.Visibility = count > 0 && !recording ? Visibility.Visible : Visibility.Collapsed;
            PreviewLine.Visibility = PreviewText.Visibility = Math.Abs(Chart.Delta) >= .05 ? Visibility.Visible : Visibility.Collapsed;
            Chart.InvalidateVisual();
        }

        void SetDraft(double value, bool preserveText = false)
        {
            changing = true;
            invalidDraft = false;
            ValueBox.SetResourceReference(ForegroundProperty, "Text");
            draft = Angles.Round(Math.Min(Angles.Limit, Math.Max(-Angles.Limit, value)));
            if (!preserveText)
                ValueBox.Text = Angles.Number(draft);
            Range.Value = draft;
            changing = false;
            if (!loading)
                UpdateView();
        }
        void Adjust(object sender, RoutedEventArgs e) => SetDraft(draft + (sender == Plus ? 1 : -1) * ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 1 : .1));
        void ZeroAngle(object sender, RoutedEventArgs e) => SetDraft(0);
        void UseAdvice(object sender, RoutedEventArgs e)
        {
            if (Advice is double a)
            {
                SetDraft(a);
                Say("已将建议值放入预览。" + (state.Ready ? "请确认角度后再应用。" : "可在「我的方案」中保存。"));
            }
        }
        void RangeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!changing && !loading)
                SetDraft(e.NewValue);
        }
        void ValueFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            editOrigin = draft;
            Dispatcher.BeginInvoke(new Action(() => { if (ValueBox.IsKeyboardFocused) ValueBox.SelectAll(); }));
        }
        void ValueEdited(object sender, TextChangedEventArgs e)
        {
            if (changing || loading)
                return;
            if (Angles.TryParse(ValueBox.Text, out var v))
                SetDraft(v, true);
            else
            {
                invalidDraft = true;
                ValueBox.SetResourceReference(ForegroundProperty, "Danger");
                UpdateView();
            }
        }
        void ValueKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                Range.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Up || e.Key == Key.Down)
            {
                double a = Angles.TryParse(ValueBox.Text, out var b) ? b : draft;
                SetDraft(a + (e.Key == Key.Up ? 0.1 : -0.1));
                ValueBox.SelectAll();
                e.Handled = true;
            }
        }
        void ValueLeave(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (Angles.TryParse(ValueBox.Text, out var v))
                SetDraft(v);
            else
            {
                SetDraft(editOrigin);
                Say("已恢复原预览。请输入 −45 到 +45 之间的角度，支持一位小数。", true);
            }
        }
        void ModeChanged(object sender, RoutedEventArgs e)
        {
            if (loading || recording)
                return;
            bool next = Continuous.IsChecked == true;
            if (next == session.Continuous)
                return;
            prefs.QuickMeasure = !next;
            session.Continuous = next;
            resume = false;
            SavePreferences();
            UpdateView();
            Say(next ? "连续测量可随时暂停和继续，下一次开始时重新计数。" : "快速测量在取得稳定结果后自动结束。");
        }
        void CopyMeasurement(object sender, RoutedEventArgs e)
        {
            var r = session.Result;
            if (r == null || recording)
                return;
            var text = "AxisTune  ·  横移 " + session.Total + " 次，样本 " + session.Packets + " 个" +
                       Environment.NewLine + "实测偏移 " + Angles.Label(r.Residual) + "，" +
                       (r.Stable ? "稳定" : "需复测") + "，离散程度 " + Angles.Label(r.Spread) +
                       (Advice.HasValue ? Environment.NewLine + "建议角度 " + Angles.Label(Advice.Value) +
                       "（当前基准 " + Angles.CurrentLabel(baseline) + "）" : "");
            try
            {
                if (supplied == null)
                    Clipboard.SetText(text);
                Say("已复制本次结果。");
            }
            catch (System.Runtime.InteropServices.ExternalException) { Say("剪贴板正被使用，请稍后再试。", true); }
        }
        void ChartPressed(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            ToggleMeasure(null, null);
        }
        void ClearData(object sender, RoutedEventArgs e)
        {
            resume = false;
            session.Clear();
            UpdateView();
            ReadyText();
        }
        void ToggleMeasure(object sender, RoutedEventArgs e)
        {
            if (recording)
            {
                Stop(true);
                return;
            }
            if (InTune || busy || HasPanel || inputUnavailable || staleDevices)
                return;
            if (supplied == null)
            {
                Chart.Focus();
                if (!capture.Begin())
                {
                    Say("无法锁定测量区，请先点击当前窗口后再试。", true);
                    return;
                }
            }
            if (!resume || !session.Continuous)
            {
                session.Clear();
                measuredHandle = IntPtr.Zero;
            }
            resume = false;
            Chart.Trail.Reset();
            lastFrame = TimeSpan.MinValue;
            lastCount = session.Total;
            lastReject = session.Rejected;
            foreign = null;
            baseline = HasDevice ? device.Angle : 0;
            recording = true;
            if (mouse != null)
                mouse.Recording = true;
            clock.Restart();
            CompositionTarget.Rendering += RenderFrame;
            SampleCount.Text = "样本  " + session.Packets;
            tick.Start();
            UpdateView();
            Say("测量中，右键或空格暂停。自然地左右横移，无需追着屏幕上的线移动。");
        }
        internal void Motion(IntPtr handle, int dx, int dy)
        {
            if (!recording || clock.ElapsedMilliseconds < 55 || session.Done)
                return;
            if (measuredHandle == IntPtr.Zero)
            {
                var found = state.Match(handle);
                if (device != null && (found == null || found.Id != device.Id))
                {
                    foreign = "当前移动的鼠标与所选设备不同。请使用所选鼠标，或切换到自动识别。";
                    return;
                }
                if (state.Ready && found == null)
                {
                    foreign = "暂时无法识别这只鼠标。请结束测量并刷新设备。";
                    return;
                }
                if (found != null && device == null)
                {
                    device = found;
                    baseline = HasDevice ? device.Angle : 0;
                    if (Math.Abs(draft) < .001 && Angles.Valid(baseline))
                        SetDraft(baseline);
                    UpdateView();
                }
                measuredHandle = handle;
                foreign = null;
            }
            if (measuredHandle != handle)
            {
                foreign = "为避免混合数据，只记录本轮开始时移动的鼠标。请先清空测量再换鼠标。";
                return;
            }
            foreign = null;
            long ms = clock.ElapsedMilliseconds;
            session.Move(dx, dy, ms);
            Chart.Trail.Receive(dx, dy, ms);
            dirtyChart = true;
        }
        void RenderFrame(object sender, EventArgs args)
        {
            if (!recording || !(args is RenderingEventArgs frame) || frame.RenderingTime == lastFrame)
                return;
            lastFrame = frame.RenderingTime;
            if (Chart.Trail.Frame(clock.ElapsedMilliseconds, session) || dirtyChart)
            {
                dirtyChart = false;
                Chart.InvalidateVisual();
            }
        }
        void Tick(object sender, EventArgs e)
        {
            if (!recording)
                return;
            if (foreign != null)
            {
                Say(foreign, true);
                foreign = null;
            }
            session.Idle(clock.ElapsedMilliseconds);
            SampleCount.Text = "样本  " + session.Packets.ToString("N0");
            if (session.Done || clock.ElapsedMilliseconds >= (session.Continuous ? 180000 : 45000))
            {
                Stop(true);
                return;
            }
            if (lastCount != session.Total || lastReject != session.Rejected)
            {
                lastCount = session.Total;
                lastReject = session.Rejected;
                UpdateView();
                dirtyChart = false;
                string tip = session.LastIssue switch
                {
                    Issue.TooShort => "这一次太短，请加大横移幅度。",
                    Issue.TooSteep => "请沿桌面左右移动，尽量避免纵向移动。",
                    Issue.Uneven => "这一次轨迹弯曲较大，请放松手腕后继续。",
                    Issue.Noise => "已忽略一次异常跳动。",
                    _ when session.Continuous && session.Result?.Stable == true => "结果已稳定。右键或空格暂停后可预览，继续移动可增加样本。",
                    _ => lastCount >= 6 ? "两边有些差异，再往返几次。" : "已记录 " + lastCount + " 次横移，请继续往返。"
                };
                Say(tip);
            }
            if (clock.ElapsedMilliseconds >= 4500 && measuredHandle == IntPtr.Zero)
                Say("没收到相对位移。请检查鼠标选择，触控屏或虚拟机的绝对定位无法测量。", true);
        }
        void ReleaseRecording()
        {
            recording = false;
            CompositionTarget.Rendering -= RenderFrame;
            tick.Stop();
            clock.Stop();
            if (mouse != null)
                mouse.Recording = false;
            if (supplied == null)
                capture.Dispose();
        }
        internal void Stop(bool finish)
        {
            if (!recording)
                return;
            ReleaseRecording();
            resume = finish && session.Continuous && session.Packets > 0;
            if (finish)
                session.Finish();
            else
                session.Clear();
            UpdateView();
            if (!finish)
                Say("已取消测量。没有更改鼠标设置。");
            else if (session.Strokes.Count == 0)
                Say("未记录到有效横移。请检查设备，使用实体鼠标更长距离地左右移动。", true);
            else if (!AdviceAllowed)
                ReadyText();
            else if (session.Result?.Stable != true)
                Say("有效往返不足或方向差异较大，请按平时的握姿再测一次。");
            else if (Advice.HasValue)
                Say("本次偏移 " + Angles.Label(session.Result.Residual) + "，建议设置为 " + Angles.Label(Advice.Value) + "。尚未写入驱动。");
            else
                Say("建议超出了 ±45°，请检查是否已有其他校准并重新测量。", true);
        }
    }
}
