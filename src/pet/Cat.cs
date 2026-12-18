using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DayDayCat
{
    public partial class Widget
    {
        Window cat;
        CatSprite kitten;
        Button bowl;
        readonly DispatcherTimer idleTimer = new DispatcherTimer();
        readonly DispatcherTimer taskbarTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        readonly Random motion = new Random();
        readonly Stopwatch elapsed = new Stopwatch();
        readonly HashSet<string> reminded = new HashSet<string>();
        const string CatHint = "单击开关日程 · 拖动移动 · 右键摸摸 · 中键玩逗猫棒";
        Appointment deadline;
        bool urgentTodo;
        bool eating { get { return activity == Activity.Eat || queued == Activity.Eat; } }
        double CatInsetX { get { return (cat.Width-142)/2; } }
        double CatInsetY { get { return cat.Height-152; } }

        TimeSpan NextIdleInterval()
        {
            return TimeSpan.FromMinutes(motion.Next(30, 61));
        }

        void StartCat()
        {
            var desktop = SystemParameters.WorkArea;
            var container = new Grid();
            cat = new Window {
                Width = 142, Height = 152,
                Left = data.CatLeft ?? desktop.Right - 151, Top = data.CatTop ?? desktop.Bottom - 164,
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ShowInTaskbar = false, ShowActivated = false, Topmost = true, ResizeMode = ResizeMode.NoResize,
                Resources = Resources, Content = container
            };
            if (cat.Left < SystemParameters.VirtualScreenLeft - 60 || cat.Top < SystemParameters.VirtualScreenTop - 36 ||
                cat.Left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60 ||
                cat.Top >= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            {
                cat.Left = desktop.Right - 151;
                cat.Top = desktop.Bottom - 164;
            }
            // Stored positions refer to the idle footprint, including when a
            // larger full-body clip is playing. Reserve headroom only once.
            cat.Width = 432;
            cat.Height = 330;
            cat.Left -= CatInsetX;
            cat.Top -= CatInsetY;
            if (!data.CatLeft.HasValue) cat.Left = desktop.Right - cat.Width - 10;
            cat.Loaded += delegate { KeepCatVisible(); };
            taskbarTimer.Tick += CheckTaskbar;
            SystemParameters.StaticPropertyChanged += WorkAreaChanged;
            kitten = new CatSprite {
                Width = cat.Width, Height = 304, Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                SnapsToDevicePixels = true, UseLayoutRounding = true,
                ToolTip = CatHint
            };
            RenderOptions.SetBitmapScalingMode(kitten, BitmapScalingMode.HighQuality);
            container.Children.Add(kitten);
            var controls = Horizontal();
            controls.HorizontalAlignment = HorizontalAlignment.Center;
            controls.VerticalAlignment = VerticalAlignment.Bottom;
            var wand = Clickable(Symbol("M3 16 L12 4 Q15 1 16 4 Q17 8 12 10 L8 10 M6 13 L10 13", 16, "#138F92"), PlayWand, "玩逗猫棒");
            var ball = Clickable(Symbol("M9 2 A7 7 0 1 0 9.1 2 M3 7 Q10 6 12 15 M5 3 Q12 5 15 12 M4 13 L10 7", 16, "#D75731"), PlayBall, "扑球");
            wand.Width = ball.Width = 27;
            controls.Children.Add(wand);
            bowl = Clickable(null, Feed);
            bowl.Height = wand.Height = ball.Height = 25;
            bowl.Margin = new Thickness(3, 0, 3, 0);
            bowl.Padding = new Thickness(7, 2, 7, 2);
            bowl.Background = wand.Background = ball.Background = Paint("#FAFFFFFF");
            controls.Children.Add(bowl);
            controls.Children.Add(ball);
            container.Children.Add(controls);
            ShowBreed(data.CatBreed);
            UpdateBowl();
            bool moved = false;
            Point start = new Point();
            cat.PreviewMouseDown += (sender, e) => {
                // A left click on the kitten already toggles the agenda on release.
                if (e.ChangedButton == MouseButton.Left && e.OriginalSource == kitten) return;
                if (IsVisible) Hide();
            };
            kitten.MouseLeftButtonDown += (sender, e) => {
                moved = false;
                start = e.GetPosition(cat);
                kitten.CaptureMouse();
            };
            kitten.MouseMove += (sender, e) => {
                if (!kitten.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var delta = e.GetPosition(cat) - start;
                if (!moved && delta.Length < 4) return;
                if (!moved && IsVisible) Hide();
                moved = true;
                cat.Left += delta.X;
                cat.Top += delta.Y;
            };
            kitten.MouseLeftButtonUp += delegate {
                if (!kitten.IsMouseCaptured) return;
                kitten.ReleaseMouseCapture();
                if (moved)
                {
                    KeepCatVisible();
                    data.CatLeft = cat.Left + CatInsetX;
                    data.CatTop = cat.Top + CatInsetY;
                    Save();
                    return;
                }
                ToggleAgenda();
            };
            kitten.MouseRightButtonUp += delegate { Perform(Activity.Pet); };
            kitten.MouseDown += (sender, e) => {
                if (e.ChangedButton == MouseButton.Middle) { PlayWand(); e.Handled = true; }
            };
            int idle = 0;
            var pastimes = new[] { Activity.Wand, Activity.Wash, Activity.Ball, Activity.Stretch, Activity.Nap };
            idleTimer.Interval = NextIdleInterval();
            idleTimer.Tick += delegate {
                idleTimer.Interval = NextIdleInterval();
                if (activity != Activity.Rest || kitten.IsMouseCaptured) return;
                Perform(idle % 2 == 0 ? pastimes[idle / 2] : Activity.Blink);
                idle = (idle + 1) % (2 * pastimes.Length);
            };
            idleTimer.Start();
            cat.Closed += delegate {
                taskbarTimer.Stop();
                taskbarTimer.Tick -= CheckTaskbar;
                SystemParameters.StaticPropertyChanged -= WorkAreaChanged;
                idleTimer.Stop();
                StopMotion();
                cat = null;
                if (!lifetime.IsCancellationRequested) Close();
            };
            if (!data.Left.HasValue) PositionAgenda();
        }

        void ToggleAgenda()
        {
            if (IsVisible) Hide();
            else
            {
                PositionAgenda();
                Restore();
                if (urgentTodo && panel == null) TodoList(false);
                else if (deadline != null && panel == null)
                {
                    selected = today;
                    view = 0;
                    DrawCalendar(deadline.Start);
                }
            }
        }

        void WorkAreaChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "WorkArea" || e.PropertyName == "VirtualScreenWidth" ||
                e.PropertyName == "VirtualScreenHeight")
                Dispatcher.BeginInvoke(new Action(KeepCatVisible));
        }

        Rect CatMonitor(bool includeTaskbar)
        {
            var source = PresentationSource.FromVisual(cat);
            if (source == null || source.CompositionTarget == null)
                return includeTaskbar ? new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight)
                    : SystemParameters.WorkArea;
            // Choose the monitor under the visible cat, not its transparent animation margins.
            var center = cat.PointToScreen(new Point(cat.Width / 2, CatInsetY + 1));
            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)center.X, (int)center.Y));
            var pixels = includeTaskbar ? screen.Bounds : screen.WorkingArea;
            var scale = source.CompositionTarget.TransformFromDevice;
            return new Rect(scale.Transform(new Point(pixels.Left, pixels.Top)), scale.Transform(new Point(pixels.Right, pixels.Bottom)));
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        static extern IntPtr GetWindow(IntPtr window, uint command);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr window, StringBuilder name, int length);

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr window, out WindowRect bounds);

        [StructLayout(LayoutKind.Sequential)]
        struct WindowRect { public int Left, Top, Right, Bottom; }

        static void RaiseCat(IntPtr handle)
        {
            const uint noSize = 1, noMove = 2, noActivate = 16;
            SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, noSize | noMove | noActivate);
        }

        // Explorer can raise its own topmost window long after the agenda has closed.
        // Check only while parked across the work area boundary, without taking focus.
        void CheckTaskbar(object sender, EventArgs args)
        {
            if (cat == null || !cat.IsVisible || kitten.IsMouseCaptured) return;
            var handle = new System.Windows.Interop.WindowInteropHelper(cat).Handle;
            var name = new StringBuilder(64);
            const uint previous = 3;
            var window = handle;
            for (int i = 0; i < 128; i++)
            {
                window = GetWindow(window, previous);
                if (window == IntPtr.Zero) break;
                if (GetClassName(window, name, name.Capacity) == 0) continue;
                var kind = name.ToString();
                if (kind != "Shell_TrayWnd" && kind != "Shell_SecondaryTrayWnd") continue;
                WindowRect bar;
                if (!GetWindowRect(window, out bar)) continue;
                var start = cat.PointToScreen(new Point(CatInsetX, CatInsetY));
                var end = cat.PointToScreen(new Point(cat.Width - CatInsetX, cat.Height));
                if (start.X < bar.Right && start.Y < bar.Bottom && end.X > bar.Left && end.Y > bar.Top)
                {
                    RaiseCat(handle);
                    break;
                }
            }
        }

        void ResetCatPosition()
        {
            var area = SystemParameters.WorkArea;
            cat.Left = area.Right - cat.Width - 10;
            cat.Top = area.Bottom - cat.Height - 12;
            data.CatLeft = data.CatTop = null;
            KeepCatVisible();
            Save();
        }

        internal void KeepCatVisible()
        {
            if (cat == null || kitten.IsMouseCaptured) return;
            var screen = CatMonitor(true);
            cat.Left = Math.Max(screen.Left - CatInsetX, Math.Min(cat.Left, screen.Right - cat.Width + CatInsetX));
            cat.Top = Math.Max(screen.Top - CatInsetY, cat.Top);
            if (cat.IsVisible)
            {
                var footprint = new Rect(cat.Left + CatInsetX, cat.Top + CatInsetY, 142, 152);
                taskbarTimer.IsEnabled = !CatMonitor(false).Contains(footprint);
                RaiseCat(new System.Windows.Interop.WindowInteropHelper(cat).Handle);
            }
        }

        void PositionAgenda()
        {
            var area = CatMonitor(false);
            double left = cat.Left + CatInsetX - Width + 8;
            if (left < area.Left) left = cat.Left + cat.Width - CatInsetX - 8;
            Left = Math.Max(area.Left, Math.Min(left, area.Right - Width));
            Top = Math.Max(area.Top, Math.Min(cat.Top + cat.Height - fullHeight, area.Bottom - fullHeight));
        }

        void PlayWand() { Perform(Activity.Wand); }
        void PlayBall() { Perform(Activity.Ball); }
        void PreviewKnock() { Perform(Activity.Knock); }

        void CheckDeadlines()
        {
            if (cat == null) return;
            var now = DateTime.Now;
            var due = data.DueSoon(now);
            var tasks = data.OrderedTodos().ToList();
            deadline = due.FirstOrDefault();
            var hints = due.Select(a => Planner.Time(a.End) + " 截止 · " + a.Title).ToList();
            var upcoming = tasks.Where(t => t.Deadline() > now).Take(3).ToList();
            hints.AddRange(upcoming.Select(t => TodoStamp(t) + " · " + t.Title));
            int overdue = tasks.Count(t => t.Deadline() <= now);
            if (overdue > 0) hints.Add(overdue + " 项待办已逾期");
            hints.Add(CatHint);
            kitten.ToolTip = String.Join("\n", hints);
            urgentTodo = tasks.Any(t => t.Alert(now) != 0 && t.Deadline() <= now.AddMinutes(10));
            bowl.Background = Paint(deadline == null && !urgentTodo ? "#FAFFFFFF" : "#FFFFE4B3");
            if (deadline == null) reminded.Clear();
            if (eating || kitten.IsMouseCaptured) return;
            var alerts = new List<Todo>();
            foreach (var task in tasks)
            {
                int stage = task.Alert(now);
                if (stage == 0 || task.LastReminder == stage) continue;
                task.LastReminder = stage;
                alerts.Add(task);
            }
            bool knock = alerts.Count > 0;
            if (knock)
            {
                var first = alerts[0];
                string message = first.Title + " · " + TodoStamp(first) + " 截止";
                if (alerts.Count > 1) message += "，另有 " + (alerts.Count - 1) + " 项待办即将到期";
                if (IsVisible) Notify(message);
                else if (tray != null && alerts.Any(t => t.LastReminder == 1440))
                    tray.ShowBalloonTip(5000, "待办即将到期", message, System.Windows.Forms.ToolTipIcon.Info);
                Save();
            }
            foreach (var item in due) knock |= reminded.Add(item.Id + "/" + item.Date + "/" + item.End);
            if (knock) Perform(Activity.Knock);
        }

        void UpdateBowl()
        {
            if (bowl == null) return;
            var line = Horizontal();
            line.Children.Add(Symbol("M2 9 H18 L15 16 H5 Z M5 9 Q5 5 8 6 Q10 2 13 6 Q16 5 16 9", 16, Blue));
            line.Children.Add(Label("× " + data.Food, 12, Ink, true, 4));
            bowl.Content = line;
            bowl.ToolTip = data.Food == 0 ? "完成待办或今天的日程，可获得一份猫粮" : "投喂一份猫粮 · 现有 " + data.Food + " 份";
            bowl.IsEnabled = !eating;
        }

        void ToggleDone(Appointment item)
        {
            bool reward = data.Toggle(item, DateTime.Now);
            bool done = data.Completed.Contains(item.Id);
            bool saved = Save();
            DrawCalendar(null, true);
            if (item.TodoId != null) DrawTodos();
            UpdateBowl();
            if (reward && kitten != null) Perform(Activity.Pet);
            CheckDeadlines();
            if (!saved) return;
            var parent = data.LinkedTodo(item);
            if (done && parent != null && !parent.Done && data.Sessions(parent).All(a => data.Completed.Contains(a.Id))
                && MessageBox.Show(this, "所有关联时段均已完成。是否同时完成待办“" + parent.Title + "”？",
                    "DayDayCat", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            {
                CompleteTodo(parent);
                return;
            }
            if (reward) Notify("猫粮 +1  ·  现有 " + data.Food + " 份，点击食碗投喂");
            else if (!done) Notify("已撤销完成");
            else if (data.Rewarded.Contains(item.Id)) Notify("已完成 · 这项日程已领过猫粮");
            else Notify("已完成 · 只有日程当天打勾才会发放猫粮");
        }

        void Feed()
        {
            if (eating) return;
            if (data.Food < 1)
            {
                if (!IsVisible) { PositionAgenda(); Restore(); }
                Notify("完成待办或今天的日程，每项可得一份猫粮。");
                return;
            }
            data.Food--;
            if (!Save()) { data.Food++; return; }
            Perform(Activity.Eat);
            UpdateBowl();
        }
    }
}
