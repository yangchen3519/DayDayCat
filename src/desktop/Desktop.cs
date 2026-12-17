using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Tray = System.Windows.Forms;
using Shape = System.Windows.Shapes;

[assembly: AssemblyTitle("DayDayCat")]
[assembly: AssemblyProduct("DayDayCat")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyInformationalVersion("1.3.0")]

namespace DayDayCat
{
    static class Desktop
    {
        [STAThread]
        public static void Main()
        {
            bool primary;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DayDayCat-Show", out primary))
            {
                if (!primary) { signal.Set(); return; }
                try
                {
                    foreach (string folder in LocalStore.LegacyFolders)
                    {
                        EventWaitHandle previous;
                        if (!EventWaitHandle.TryOpenExisting(@"Local\" + folder + "-Show", out previous)) continue;
                        previous.Dispose();
                        MessageBox.Show("请先保存日程，并从系统托盘退出旧版日历，再打开 DayDayCat。", "DayDayCat");
                        return;
                    }
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    var widget = new Widget(LocalStore.OpenDefault(localAppData));
                    // Keep the agenda unshown until the user opens it from the cat or tray.
                    app.MainWindow = widget;
                    // Switching to the cat or an owned dialog stays inside the application.
                    app.Deactivated += delegate {
                        if (widget.IsVisible) widget.Hide();
                        else widget.Dispatcher.BeginInvoke(new Action(widget.KeepCatVisible));
                    };
                    RegisteredWaitHandle registration = null;
                    app.Startup += delegate {
                        widget.Start();
                        registration = ThreadPool.RegisterWaitForSingleObject(signal,
                            (o, timeout) => widget.Dispatcher.BeginInvoke(new Action(widget.ActivateExisting)), null, -1, false);
                    };
                    app.Run();
                    if (registration != null) registration.Unregister(null);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("启动失败，请检查本机数据目录和运行环境。\n" + ex.GetType().Name, "DayDayCat");
                }
            }
        }
    }

    public partial class Widget : Window
    {
        const string Ink = "#172F48", Muted = "#637991", Blue = "#236FC4", Pale = "#E9F2FF", Rule = "#E6EDF4";
        const string White = "#FFFFFF", Quiet = "#F4F7FB";
        const string Back = "M14 4 L8 10 L14 16", Forward = "M7 4 L13 10 L7 16";
        const string Plus = "M10 4 V16 M4 10 H16";
        const string CloseMark = "M5 5 L15 15 M15 5 L5 15";
        const string Edit = "M3 17 L4 13 L14 3 L17 6 L7 16 Z M12 5 L15 8";
        const string Cap = "M1 7 L10 3 L19 7 L10 11 Z M5 9 V14 Q10 18 15 14 V9 M18 8 V14";
        const string Reload = "M17 4 V9 H12 M17 9 A7 7 0 1 0 16 14";
        const string Pin = "M7 3 H15 M8 3 V8 L5 12 H17 L14 8 V3 M11 12 V18";
        const string Sliders = "M3 6 H6 M10 6 H17 M3 14 H11 M15 14 H17 M6 6 A2 2 0 1 1 10 6 A2 2 0 1 1 6 6 M11 14 A2 2 0 1 1 15 14 A2 2 0 1 1 11 14";
        const string Paper = "M4 3 H15 V16 Q15 18 17 18 H5 Q3 18 3 16 V3 Z M15 7 H18 V16 Q18 18 17 18 M6 7 H12 M6 11 H12 M6 14 H10";
        const string ArrowOut = "M5 15 L15 5 M6 5 H15 V14";
        const string Chip = "M4 4 H16 V16 H4 Z M8 8 H12 V12 H8 Z M7 1 V4 M13 1 V4 M7 16 V19 M13 16 V19 M1 7 H4 M1 13 H4 M16 7 H19 M16 13 H19";
        const string Layers = "M2 6 L10 2 L18 6 L10 10 Z M2 10 L10 14 L18 10 M2 14 L10 18 L18 14";
        const string Graph = "M3 16 V4 M3 16 H18 M6 12 L10 8 L13 10 L18 4";
        readonly LocalStore store;
        readonly Planner data;
        readonly Grid home = new Grid();
        readonly Grid shell = new Grid();
        Grid navigation;
        readonly Grid calendar = new Grid();
        readonly Grid bulletin = new Grid();
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Border toast = new Border();
        readonly DispatcherTimer toastTimer = new DispatcherTimer();
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        Tray.NotifyIcon tray;
        DateTime today = DateTime.Today, selected = DateTime.Today;
        int view;
        bool collapsed;
        double fullHeight;
        string apiKey = "";
        Button pinButton;
        TextBlock number, dateContext, weekday;
        Border panel;
        Action leaving;
        string page;
        bool savePending;
        string pendingNotice;

        public Widget(LocalStore local)
        {
            // Both windows are small and transparent. Avoid keeping the GPU composition
            // resources for a full application alive while only the kitten is shown.
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            store = local;
            data = store.Load();
            try { apiKey = store.ReadKey(data.Endpoint); }
            catch (System.Security.Cryptography.CryptographicException) { keyError = "本机密钥无法解密，请在设置中重新填写。"; }
            var assembly = Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream("Theme.xaml"))
                Resources = (ResourceDictionary)XamlReader.Load(stream);
            Title = "DayDayCat";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent;
            Topmost = data.Pinned;
            ShowInTaskbar = false;
            IsVisibleChanged += delegate {
                if (!IsVisible && cat != null && cat.IsVisible) Dispatcher.BeginInvoke(new Action(KeepCatVisible));
            };
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 13;
            Foreground = Paint(Ink);
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            var area = SystemParameters.WorkArea;
            Width = Math.Min(424, area.Width);
            fullHeight = Math.Min(692, area.Height);
            Height = fullHeight;
            Left = data.Left ?? (area.Right - Width - 12);
            Top = data.Top ?? (area.Top + Math.Min(32, (area.Height - Height) / 2));
            if (Left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 64 ||
                Left + Width < SystemParameters.VirtualScreenLeft + 64 ||
                Top > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 48 ||
                Top < SystemParameters.VirtualScreenTop - 8)
            {
                Left = area.Right - Width;
                Top = area.Top;
            }

            KeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.Key == Key.Escape && panel != null) { ClosePage(); args.Handled = true; }
            };
            Closed += delegate {
                lifetime.Cancel();
                timer.Stop();
                scrollTimer.Stop();
                toastTimer.Stop();
                if (cat != null) cat.Close();
                if (leaving != null) leaving();
                if (savePending) Save();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
            };
        }

        static BitmapImage LoadBitmap(string resource, int pixelWidth)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.DecodePixelWidth = pixelWidth;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        }

        // The blurred frame is static during scrolling. Rasterize only on resize
        // (fold/unfold), not on every repaint of the calendar above it.
        static ImageBrush FrameBackground(Size size)
        {
            var visual = new DrawingVisual {
                Effect = new DropShadowEffect { BlurRadius = 19, ShadowDepth = 3, Opacity = .22, Color = Color.FromRgb(19, 48, 77) }
            };
            using (var context = visual.RenderOpen())
                context.DrawRoundedRectangle(Brushes.White, null, new Rect(12, 12, size.Width - 24, size.Height - 24), 20, 20);
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height),
                96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            var brush = new ImageBrush(bitmap) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        void BuildAgenda()
        {
            var frame = new Grid();
            frame.SizeChanged += (sender, args) => {
                if (args.NewSize.Width > 24 && args.NewSize.Height > 24)
                    frame.Background = FrameBackground(args.NewSize);
            };
            shell.Margin = new Thickness(12);
            frame.Children.Add(shell);
            Content = frame;
            shell.Children.Add(home);
            Rows(home, 110, 45, 0, -1, 0);
            Rows(calendar, 0, -1);
            Add(home, Header(), 0, 0);
            navigation = BuildNavigation();
            Add(home, navigation, 0, 1);
            Add(home, todoStrip, 0, 2);
            Add(home, calendar, 0, 3);
            Add(home, bulletin, 0, 4);
            DrawTodos();
            toast.Background = Paint("#F21A3855");
            toast.Margin = new Thickness(14, 0, 14, 14);
            toast.VerticalAlignment = VerticalAlignment.Bottom;
            toast.CornerRadius = new CornerRadius(10);
            toast.Padding = new Thickness(13, 10, 13, 10);
            toast.Visibility = Visibility.Collapsed;
            toast.IsHitTestVisible = false;
            Panel.SetZIndex(toast, 10);
            shell.Children.Add(toast);
            toastTimer.Interval = TimeSpan.FromSeconds(5);
            toastTimer.Tick += delegate { toast.Visibility = Visibility.Collapsed; toastTimer.Stop(); };
            DrawCalendar();
            DrawNews();
        }

        public void Start()
        {
            if (!data.DailyRewardsMigrated)
            {
                int granted = data.MigrateDailyRewards(today);
                if (Save() && granted > 0) Notify("已为今天完成的日程补发 " + granted + " 份猫粮，现有 " + data.Food + " 份");
            }
            StartTray();
            StartCat();
            ActivateExisting();
            CheckDeadlines();
            timer.Interval = TimeSpan.FromSeconds(30);
            timer.Tick += delegate { Tick(); };
            timer.Start();
            Daily();
            if (keyError != null) Notify(keyError);
        }

        public void ActivateExisting()
        {
            if (cat == null || lifetime.IsCancellationRequested) return;
            RaiseWindow(cat);
            // A hidden agenda was deliberately put away. A visible one may have an unfinished edit.
            if (IsVisible) RaiseWindow(this);
        }

        static void RaiseWindow(Window window)
        {
            if (!window.IsVisible) window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            bool pinned = window.Topmost;
            window.Topmost = true;
            window.Activate();
            window.Topmost = pinned;
        }

        void StartTray()
        {
            tray = new Tray.NotifyIcon {
                Text = "DayDayCat", Visible = true,
                Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location)
            };
            tray.MouseClick += (o, e) => { if (e.Button == Tray.MouseButtons.Left) Restore(); };
            tray.ContextMenu = new Tray.ContextMenu(new[] {
                new Tray.MenuItem("显示日程", (o, e) => Restore()),
                new Tray.MenuItem("找回小猫", (o, e) => ResetCatPosition()),
                new Tray.MenuItem("玩逗猫棒", (o, e) => PlayWand()),
                new Tray.MenuItem("设置", (o, e) => { Restore(); Settings(); }),
                new Tray.MenuItem("退出", (o, e) => Close())
            });
        }

        public void Restore()
        {
            if (Content == null) BuildAgenda();
            if (nowMark != null) UpdateLine();
            Show();
            Activate();
            if (collapsed) Fold();
            if (pendingNotice != null)
            {
                Notify(pendingNotice);
                pendingNotice = null;
            }
        }

        void Fold()
        {
            collapsed = !collapsed;
            Height = collapsed ? 160 : fullHeight;
            navigation.Visibility = todoStrip.Visibility = calendar.Visibility = bulletin.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            if (!collapsed && nowMark != null) UpdateLine();
        }

        void Tick()
        {
            if (today != DateTime.Today)
            {
                if (selected == today) selected = DateTime.Today;
                today = DateTime.Today;
                DrawCalendar();
                DrawNews();
                Daily();
            }
            else if (nowMark != null && IsVisible && !collapsed && panel == null) UpdateLine();
            UpdateTodoTimes();
            CheckDeadlines();
        }

        void Daily()
        {
            if (!data.Auto || String.IsNullOrEmpty(apiKey)) return;
            if (data.CurrentDigest.Date != Planner.Key(today) || !data.DigestMatches) RefreshNews();
            foreach (var entry in data.On(today).Where(e => e.IsTraining && !data.Completed.Contains(e.Id) && data.ExerciseFor(e.Id) == null))
                Generate(entry);
        }

        bool Save()
        {
            data.Left = Left;
            data.Top = Top;
            try { store.Save(data); savePending = false; return true; }
            catch (Exception) { savePending = true; Notify("无法写入本机日程，当前改动暂存在内存中。"); return false; }
        }

        void Notify(string message)
        {
            if (Content == null) { pendingNotice = message; return; }
            toast.Child = Paragraph(message, 12.5, White);
            toast.Visibility = Visibility.Visible;
            toastTimer.Stop();
            toastTimer.Start();
        }

        void Drag(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed) return;
            if (e.ClickCount == 2 && panel == null) { Fold(); return; }
            DragMove();
            Save();
        }

        Border Header()
        {
            var content = new Grid { Background = Brushes.Transparent };
            var fade = new LinearGradientBrush();
            fade.StartPoint = new Point(0, 0); fade.EndPoint = new Point(0, 1);
            fade.GradientStops.Add(new GradientStop(Color.FromRgb(195, 233, 255), 0));
            fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 225, 243, 255), .38));
            content.Background = fade;
            content.MouseLeftButtonDown += Drag;
            var heading = Row(0, -1, 27, 27, 27, 27);
            heading.Margin = new Thickness(17, 5, 9, 0);
            heading.VerticalAlignment = VerticalAlignment.Top;
            heading.Height = 27;
            var brand = Horizontal();
            brand.Children.Add(Symbol("M2 15 L8 5 L14 15 M12.3 11.6 L15 8 L19 15", 18, "#205989", 2.1));
            brand.Children.Add(Label("DayDayCat", 12.5, "#22537B", true, 5));
            Add(heading, brand);
            pinButton = Tool(Pin, "切换日程置顶", () => {
                Topmost = data.Pinned = !Topmost;
                PinStyle();
                Save();
            });
            PinStyle();
            Add(heading, pinButton, 2);
            Add(heading, Tool(Sliders, "设置与模型", () => { if (collapsed) Fold(); Settings(); }), 3);
            Add(heading, Tool("M4 11 H16", "收起日程，保留桌面小猫", Hide), 4);
            Add(heading, Tool(CloseMark, "退出 DayDayCat", Close), 5);
            content.Children.Add(heading);

            var date = Horizontal();
            date.Margin = new Thickness(18, 24, 0, 0);
            date.VerticalAlignment = VerticalAlignment.Center;
            number = Label("", 54, "#143B5E", true);
            date.Children.Add(number);
            var details = new StackPanel { Margin = new Thickness(12, 6, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            weekday = Label("", 17, "#153F62", true);
            dateContext = Label("", 12.5, "#335A77");
            dateContext.Margin = new Thickness(0, 3, 0, 0);
            details.Children.Add(weekday);
            details.Children.Add(dateContext);
            date.Children.Add(details);
            content.Children.Add(date);
            var scenery = new ImageBrush(LoadBitmap("Alpine.png", 800)) { Stretch = Stretch.Fill };
            scenery.Freeze();
            var header = new Border { Background = scenery, Child = content, ToolTip = "拖动山景移动窗口，双击收起或展开" };
            // Only the image reaches the rounded top corners. Keep the timeline outside this clip.
            header.SizeChanged += (sender, args) =>
                header.Clip = new RectangleGeometry(new Rect(0, 0, args.NewSize.Width, args.NewSize.Height + 20), 20, 20);
            return header;
        }

        void PinStyle()
        {
            pinButton.Background = data.Pinned ? Paint("#B3FFFFFF") : Brushes.Transparent;
            pinButton.ToolTip = data.Pinned ? "取消日程置顶（小猫始终置顶）" : "日程置顶（小猫始终置顶）";
        }

        static readonly Dictionary<string, Brush> colors = new Dictionary<string, Brush>();
        static Brush Paint(string hex)
        {
            Brush value;
            if (!colors.TryGetValue(hex, out value))
            {
                value = (Brush)new BrushConverter().ConvertFromString(hex);
                value.Freeze();
                colors[hex] = value;
            }
            return value;
        }

        static Grid Row(params double[] sizes)
        {
            var grid = new Grid();
            foreach (var size in sizes) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Length(size) });
            return grid;
        }
        static GridLength Length(double size)
        {
            if (size == 0) return GridLength.Auto;
            if (size < 0) return new GridLength(-size, GridUnitType.Star);
            return new GridLength(size);
        }
        static void Rows(Grid grid, params double[] sizes)
        {
            foreach (var size in sizes) grid.RowDefinitions.Add(new RowDefinition { Height = Length(size) });
        }
        static void Add(Grid grid, UIElement child, int column = 0, int row = 0)
        {
            Grid.SetColumn(child, column);
            Grid.SetRow(child, row);
            grid.Children.Add(child);
        }
        static StackPanel Horizontal()
        {
            return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        }

        static TextBlock Label(string text, double size = 13, string color = Ink, bool bold = false, double gap = 0)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = Paint(color),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(gap, 0, 0, 0) };
        }

        static TextBlock Paragraph(string text, double size = 13, string color = Ink)
        {
            var label = Label(text, size, color);
            label.TextWrapping = TextWrapping.Wrap;
            label.TextTrimming = TextTrimming.None;
            label.LineHeight = size * 1.62;
            return label;
        }

        static readonly Dictionary<string, Geometry> symbols = new Dictionary<string, Geometry>();
        static FrameworkElement Symbol(string path, double size, string color = Ink, double weight = 1.65)
        {
            Geometry geometry;
            if (!symbols.TryGetValue(path, out geometry))
            {
                geometry = Geometry.Parse(path);
                geometry.Freeze();
                symbols.Add(path, geometry);
            }
            var canvas = new Canvas { Width = 20, Height = 20 };
            canvas.Children.Add(new Shape.Path { Data = geometry, Stroke = Paint(color), StrokeThickness = weight,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        static Button Clickable(object content, Action action, string hint = null)
        {
            var button = new Button { Content = content, ToolTip = hint };
            button.Click += delegate { action(); };
            return button;
        }

        static Button Tool(string symbol, string hint, Action action, string color = "#294F6F", double size = 17)
        {
            var button = Clickable(Symbol(symbol, size, color), action, hint);
            button.Width = button.Height = 27;
            return button;
        }

        static Button TextButton(string text, Action action, string color = Blue, string bg = Quiet)
        {
            var button = Clickable(Label(text, 13, color, true), action);
            button.Background = Paint(bg);
            button.Padding = new Thickness(12, 0, 12, 0);
            button.Height = 34;
            return button;
        }
    }
}
