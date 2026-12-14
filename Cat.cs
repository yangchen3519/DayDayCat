using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DayDayUP
{
    public partial class Widget
    {
        Window cat;
        Image kitten;
        Button bowl;
        readonly BitmapSource[] poses = new BitmapSource[4];
        readonly DispatcherTimer poseTimer = new DispatcherTimer();
        readonly DispatcherTimer blinkTimer = new DispatcherTimer();
        readonly Random motion = new Random();
        bool eating;

        void StartCat()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Kitten.png"))
            {
                var sheet = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                // Align the eyes in the two seated photos for a steady slow blink.
                var cells = new[] { new Int32Rect(32, 0, 610, 614), new Int32Rect(632, 0, 610, 614),
                    new Int32Rect(41, 617, 618, 637), new Int32Rect(654, 644, 600, 610) };
                for (int i = 0; i < cells.Length; i++)
                {
                    poses[i] = new CroppedBitmap(sheet, cells[i]);
                    poses[i].Freeze();
                }
            }
            var desktop = SystemParameters.WorkArea;
            var container = new Grid();
            cat = new Window {
                Width = 142, Height = 152, Title = "DayDayUP · 小三花",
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
            kitten = new Image {
                Source = poses[0], Width = 126, Height = 127, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Top,
                ToolTip = "单击开关日程 · 拖动移动 · 右键摸摸", RenderTransformOrigin = new Point(.5, .96),
                RenderTransform = new ScaleTransform(1, 1)
            };
            RenderOptions.SetBitmapScalingMode(kitten, BitmapScalingMode.HighQuality);
            container.Children.Add(kitten);
            bowl = Clickable(null, Feed);
            bowl.HorizontalAlignment = HorizontalAlignment.Center;
            bowl.VerticalAlignment = VerticalAlignment.Bottom;
            bowl.Padding = new Thickness(9, 3, 9, 3);
            bowl.Background = Paint("#FAFFFFFF");
            container.Children.Add(bowl);
            UpdateBowl();
            bool moved = false;
            Point start = new Point();
            kitten.MouseLeftButtonDown += (sender, e) => {
                moved = false;
                start = e.GetPosition(cat);
                kitten.CaptureMouse();
            };
            kitten.MouseMove += (sender, e) => {
                if (!kitten.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var delta = e.GetPosition(cat) - start;
                if (!moved && delta.Length < 4) return;
                moved = true;
                cat.Left += delta.X;
                cat.Top += delta.Y;
            };
            kitten.MouseLeftButtonUp += delegate {
                if (!kitten.IsMouseCaptured) return;
                kitten.ReleaseMouseCapture();
                if (moved)
                {
                    data.CatLeft = cat.Left;
                    data.CatTop = cat.Top;
                    Save();
                    return;
                }
                ToggleAgenda();
            };
            kitten.MouseRightButtonUp += delegate { if (!eating) Pose(2, 1500); };
            poseTimer.Tick += delegate {
                poseTimer.Stop();
                eating = false;
                kitten.Source = poses[0];
                UpdateBowl();
            };
            blinkTimer.Tick += delegate {
                blinkTimer.Interval = TimeSpan.FromSeconds(motion.Next(6, 14));
                if (!poseTimer.IsEnabled) Pose(1, 230);
            };
            blinkTimer.Interval = TimeSpan.FromSeconds(7);
            blinkTimer.Start();
            cat.Closed += delegate {
                blinkTimer.Stop();
                poseTimer.Stop();
                cat = null;
                if (!lifetime.IsCancellationRequested) Close();
            };
            if (!data.Left.HasValue) PositionAgenda();
        }

        public void ShowCat()
        {
            if (cat == null || lifetime.IsCancellationRequested) return;
            if (IsVisible) Hide();
            if (!cat.IsVisible) cat.Show();
            cat.WindowState = WindowState.Normal;
            // A shortcut launch should also surface an unpinned cat behind other windows.
            cat.Topmost = true;
            cat.Activate();
            cat.Topmost = data.Pinned;
        }

        void ToggleAgenda()
        {
            if (IsVisible) Hide();
            else
            {
                PositionAgenda();
                Restore();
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
            double left = cat.Left - Width + 8;
            if (left < area.Left) left = cat.Left + cat.Width - 8;
            Left = Math.Max(area.Left, Math.Min(left, area.Right - Width));
            Top = Math.Max(area.Top, Math.Min(cat.Top + cat.Height - fullHeight, area.Bottom - fullHeight));
        }

        void Pose(int index, int milliseconds)
        {
            poseTimer.Stop();
            kitten.Source = poses[index];
            if (index == 3)
            {
                var chew = new DoubleAnimation(1, .965, TimeSpan.FromMilliseconds(225))
                    { AutoReverse = true, RepeatBehavior = new RepeatBehavior(6) };
                kitten.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, chew);
            }
            poseTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
            poseTimer.Start();
        }

        void UpdateBowl()
        {
            if (bowl == null) return;
            var line = Horizontal();
            line.Children.Add(Symbol("M2 9 H18 L15 16 H5 Z M5 9 Q5 5 8 6 Q10 2 13 6 Q16 5 16 9", 16, Blue));
            line.Children.Add(Label("× " + data.Food, 12, Ink, true, 4));
            bowl.Content = line;
            bowl.ToolTip = data.Food == 0 ? "按时完成一项日程，可获得一份猫粮" : "投喂一份猫粮";
            bowl.IsEnabled = !eating;
        }

        void ToggleDone(Appointment item)
        {
            bool reward = data.Toggle(item, DateTime.Now);
            bool done = data.Completed.Contains(item.Id);
            bool saved = Save();
            DrawCalendar(null, true);
            UpdateBowl();
            if (reward && !eating && kitten != null) Pose(2, 1300);
            if (saved) Notify(reward ? "按时完成，猫粮 +1  ·  点食碗投喂" : done ? "已标记完成" : "已撤销完成");
        }

        void Feed()
        {
            if (eating) return;
            if (data.Food < 1)
            {
                if (!IsVisible) { PositionAgenda(); Restore(); }
                Notify("当天在日程结束前打勾，就能获得一份猫粮。");
                return;
            }
            data.Food--;
            if (!Save()) { data.Food++; return; }
            eating = true;
            UpdateBowl();
            Pose(3, 2700);
        }
    }
}
