using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
        Image kitten;
        Button bowl;
        readonly DispatcherTimer idleTimer = new DispatcherTimer();
        readonly Random motion = new Random();
        readonly Stopwatch elapsed = new Stopwatch();
        readonly HashSet<string> reminded = new HashSet<string>();
        const string CatHint = "单击开关日程 · 拖动移动 · 右键摸摸 · 中键玩逗猫棒";
        Appointment deadline;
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
                ShowInTaskbar = false, ShowActivated = false, Topmost = data.Pinned, ResizeMode = ResizeMode.NoResize,
                Resources = Resources, Content = container
            };
            if (cat.Left < SystemParameters.VirtualScreenLeft - 60 || cat.Top < SystemParameters.VirtualScreenTop - 36 ||
                cat.Left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60 ||
                cat.Top > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60)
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
            kitten = new Image {
                Width = 142, Height = 126, Cursor = Cursors.Hand,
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
                if (deadline != null && panel == null)
                {
                    selected = today;
                    view = 0;
                    DrawCalendar(deadline.Start);
                }
            }
        }

        void PositionAgenda()
        {
            // Convert the work area of the cat's monitor from device pixels to WPF units.
            var area = SystemParameters.WorkArea;
            var source = PresentationSource.FromVisual(cat);
            if (source != null)
            {
                var pixels = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(cat).Handle).WorkingArea;
                var scale = source.CompositionTarget.TransformFromDevice;
                area = new Rect(scale.Transform(new Point(pixels.Left, pixels.Top)), scale.Transform(new Point(pixels.Right, pixels.Bottom)));
            }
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
            var due = data.DueSoon(DateTime.Now);
            if (due.Count == 0 && deadline == null) return;
            deadline = due.FirstOrDefault();
            string hint = String.Join("\n", due.Select(a => Planner.Time(a.End) + " 截止 · " + a.Title));
            kitten.ToolTip = deadline == null ? CatHint : hint + "\n" + CatHint;
            bowl.Background = Paint(deadline == null ? "#FAFFFFFF" : "#FFFFE4B3");
            if (deadline == null)
            {
                reminded.Clear();
                return;
            }
            if (eating || kitten.IsMouseCaptured) return;
            bool knock = false;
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
            bowl.ToolTip = data.Food == 0 ? "勾选今天完成的日程，可获得一份猫粮" : "投喂一份猫粮 · 现有 " + data.Food + " 份";
            bowl.IsEnabled = !eating;
        }

        void ToggleDone(Appointment item)
        {
            bool reward = data.Toggle(item, DateTime.Now);
            bool done = data.Completed.Contains(item.Id);
            bool saved = Save();
            DrawCalendar(null, true);
            UpdateBowl();
            if (reward && kitten != null) Perform(Activity.Pet);
            CheckDeadlines();
            if (!saved) return;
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
                Notify("勾选今天完成的日程，每项可得一份猫粮。");
                return;
            }
            data.Food--;
            if (!Save()) { data.Food++; return; }
            Perform(Activity.Eat);
            UpdateBowl();
        }
    }
}
