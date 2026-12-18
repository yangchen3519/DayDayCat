using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DayDayCat
{
    public partial class Widget
    {
        // Exercise the real WPF layout and embedded frames without showing a window,
        // registering a tray icon, opening the user's planner or making API calls.
        [STAThread]
        public static int Main(string[] args)
        {
            string temp = Path.Combine(Path.GetTempPath(), "DayDayCat-" + Guid.NewGuid().ToString("N"));
            try
            {
                Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var widget = new Widget(new LocalStore(temp));
                widget.CheckWidget(args.Length > 0 ? args[0] : null);
                widget.Close();
                app.Shutdown();
                Console.WriteLine("PASS. Settings, all cat frames, toys, reminders and feeding.");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally
            {
                if (Directory.Exists(temp))
                {
                    File.Delete(Path.Combine(temp, "planner.json"));
                    Directory.Delete(temp);
                }
            }
        }

        static void Require(bool pass, string name)
        {
            if (!pass) throw new Exception("Failed: " + name);
        }

        static IEnumerable<T> Controls<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T) yield return (T)root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Controls<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
        }

        static void Press(Button button) { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }

        static void Capture(Window window, RenderTargetBitmap output, int x = 0, int y = 0)
        {
            var root = (FrameworkElement)window.Content;
            var size = new Size(window.Width, window.Height);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            double scale = output.DpiX / 96;
            var frame = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale),
                output.DpiX, output.DpiY, PixelFormats.Pbgra32);
            frame.Render(root);
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
            {
                double h = size.Height * 142 / size.Width;
                var bounds = window.Width == 432 ? new Rect(x, y+152-h, 142, h) : new Rect(x, y, size.Width, size.Height);
                drawing.DrawRectangle(Brushes.AliceBlue, null, bounds);
                drawing.DrawImage(frame, bounds);
            }
            output.Render(visual);
        }

        static void Preview(string folder, string file, BitmapSource image)
        {
            if (folder == null) return;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = File.Create(Path.Combine(folder, file + ".png"))) encoder.Save(stream);
        }

        void PreviewActions(string folder)
        {
            var cats = new[] { this, new Widget(store), new Widget(store) };
            var actions = new[] { Activity.Wand, Activity.Ball, Activity.Knock };
            var breeds = new[] { "Ragdoll", "Bangs", "Tabby" };
            for (int i = 0; i < cats.Length; i++)
            {
                if (i != 0) cats[i].StartCat();
                cats[i].ShowBreed(breeds[i]);
                cats[i].Perform(actions[i]);
            }
            using (var output = File.Create(Path.Combine(folder, "Actions.gif")))
            {
                for (int frame = 0; frame < 175; frame++)
                {
                    var image = new RenderTargetBitmap(639, 228, 144, 144, PixelFormats.Pbgra32);
                    for (int i = 0; i < cats.Length; i++)
                    {
                        cats[i].Animate(frame * .03);
                        Capture(cats[i].cat, image, i * 142);
                    }
                    WriteFrame(output, image);
                }
                output.WriteByte(0x3b);
            }
            cats[1].Close();
            cats[2].Close();
        }

        // Framework WPF discards the GIF delay and loop metadata. Reuse its
        // per-frame palettes and image blocks with explicit playback timing.
        static void WriteFrame(Stream output, BitmapSource image)
        {
            using (var buffer = new MemoryStream())
            {
                var encoder = new GifBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(buffer);
                byte[] bytes = buffer.ToArray();
                Require((bytes[10] & 128) == 0 && bytes[13] == 0x21 && bytes[14] == 0xf9 && bytes[21] == 0x2c, "GIF layout");
                if (output.Position == 0)
                {
                    output.Write(bytes, 0, 13);
                    byte[] loop = System.Text.Encoding.ASCII.GetBytes("!\u0000\u000bNETSCAPE2.0\u0003\u0001\0\0\0");
                    loop[1] = 0xff;
                    output.Write(loop, 0, loop.Length);
                }
                bytes[17] = 3;
                output.Write(bytes, 13, bytes.Length - 14);
            }
        }

        void CheckMotion()
        {
            // Exercise the same MTA -> WPF dispatcher transfer as visible
            // playback and check that the frozen bitmap is safe to display.
            var fromWorker = System.Threading.Tasks.Task.Run(() => new CatFilm("Calico.Ball", null, true)).GetAwaiter().GetResult();
            Require(fromWorker.At(0).Image.IsFrozen && fromWorker.At(40).Image.IsFrozen, "decoded frames cross threads");
            CheckLoop(fromWorker, null, true);
            var early = fromWorker.At(83*1000.0/60);
            var later = fromWorker.At(119*1000.0/60);
            var replay = fromWorker.At(83*1000.0/60);
            Require(early.Id != later.Id && replay.Id == early.Id, "seek across a reused cache slot");
            int stride = early.Image.PixelWidth*4;
            var expected = new byte[stride*early.Image.PixelHeight];
            var actual = new byte[expected.Length];
            early.Image.CopyPixels(expected, stride, 0);
            replay.Image.CopyPixels(actual, stride, 0);
            Require(expected.SequenceEqual(actual) && early.X == replay.X && early.Y == replay.Y,
                "re-decoded frame matches the first visit");
            var conflicts = Enumerable.Range(0, 1500).Select(i => new Appointment {
                Id = "overlap-" + i, Start = 600, End = i == 1499 ? 720 : 630,
                Title = "Overlap", Tag = "公司"
            }).ToList();
            var column = new Canvas { Height = 1800 };
            PlaceGroup(column, conflicts, 320);
            var summary = column.Children.OfType<Button>().Single();
            Require(summary.Tag == conflicts && summary.Height == 2*Hour-3, "summary includes late-ending events");
            PlayWand();
            var first = kitten.Frame;
            Require(AdvanceClock(TimeSpan.FromSeconds(5)) == 0, "no decode time in first frame");
            Require(Math.Abs(AdvanceClock(TimeSpan.FromMilliseconds(5017))-.017) < .0001, "normal render cadence");
            Require(AdvanceClock(TimeSpan.FromMilliseconds(5167)) <= .051, "bound frame loss on a render stall");
            Animate(.48);
            Require(activity == Activity.Wand && kitten.Frame != first, "animation advances");
            PlayBall();
            Require(activity == Activity.Wand && queued == Activity.Ball, "queue until seated");
            Animate(10);
            Require(activity == Activity.Ball && queued == Activity.Rest, "next clip plays");
            CheckPounce();
            Animate(10);
            Require(activity == Activity.Rest && !elapsed.IsRunning && film == null, "release rendering at rest");
        }

        void CheckPounce()
        {
            var root = (FrameworkElement)cat.Content;
            var size = new Size(cat.Width, cat.Height);
            root.Measure(size);
            root.Arrange(new Rect(size));
            Require(VisualTreeHelper.HitTest(kitten,new Point(216,245)) != null, "idle cat hit area");
            Require(VisualTreeHelper.HitTest(kitten,new Point(10,10)) == null, "stage margins stay click-through");

            // Calico takeoff crosses several crop boundaries. Measure luma
            // over mid-grey and ignore edges that move in one direction.
            var target = new RenderTargetBitmap(648,456,144,144,PixelFormats.Pbgra32);
            var pixels = new byte[648*456*4];
            var before = new byte[648*456];
            var current = new byte[before.Length];
            int spikes = 0, firstHeight = 0, lastHeight = 0;
            for (int i = 70; i <= 85; i++)
            {
                Animate(i/60.0);
                Require(root.IsMeasureValid && kitten.IsMeasureValid, "no remeasure on crop changes");
                root.UpdateLayout();
                target.Clear();
                target.Render(kitten);
                target.CopyPixels(pixels,648*4,0);
                int visible = 0, sumY = 0;
                for (int j = 0; j < current.Length; j++)
                {
                    int p = j*4, alpha = pixels[p+3];
                    if (alpha >= 128) { visible++; sumY += j/648; }
                    int next = (54*pixels[p+2]+183*pixels[p+1]+19*pixels[p]+128*(255-alpha)+128)>>8;
                    if (i >= 72 && (current[j] > Math.Max(before[j],next)+24 ||
                        current[j] < Math.Min(before[j],next)-24)) spikes++;
                    before[j] = current[j];
                    current[j] = (byte)next;
                }
                Require(visible > 14000, "takeoff frame " + i + " visible pixels: " + visible);
                lastHeight = sumY/visible;
                if (i == 70) firstHeight = lastHeight;
            }
            // A locked camera should show upward travel, not require that
            // the regenerated kitten grow as it reaches for the ball.
            Require(firstHeight-lastHeight > 20, "cat rises during takeoff");
            // The original Calico take has about 3600 reversals here.
            Require(spikes < 200, "stable takeoff, single-frame spikes: " + spikes);
        }

        // Follow visible pixels from the handle to the blue plume. Limit
        // the search to the left of the stage so a paw cannot bridge a gap.
        static bool CordConnected(CatFrame frame, int scale)
        {
            BitmapSource image = frame.Image;
            if (scale != 150)
                image = new TransformedBitmap(image, new ScaleTransform(scale/150.0, scale/150.0));
            int left = frame.X*scale/100, top = frame.Y*scale/100;
            int w = Math.Min(image.PixelWidth, 250*scale/150-left);
            int h = Math.Min(image.PixelHeight, 415*scale/150-top);
            if (w <= 0 || h <= 0) return false;
            byte[] data = new byte[w*h*4];
            image.CopyPixels(new Int32Rect(0,0,w,h), data, 4*w, 0);
            var queue = new Queue<int>();
            for (int y = Math.Max(0,145*scale/150-top); y < Math.Min(h,213*scale/150-top); y++)
                for (int x = 0; x < Math.Min(w,132*scale/150-left); x++)
                {
                    int p = y*w+x;
                    if (data[4*p+3] < 90) continue;
                    data[4*p+3] = 0;
                    queue.Enqueue(p);
                }
            int blue = 0;
            while (queue.Count > 0)
            {
                int p = queue.Dequeue(), x = p%w, y = p/w;
                if (y+top >= 196*scale/150 && data[4*p]-data[4*p+2] > 19 &&
                    data[4*p]-data[4*p+1] > 6 && ++blue >= 8) return true;
                for (int row = Math.Max(0,y-1); row <= Math.Min(h-1,y+1); row++)
                    for (int col = Math.Max(0,x-1); col <= Math.Min(w-1,x+1); col++)
                    {
                        int i = row*w+col;
                        if (data[4*i+3] < 90) continue;
                        data[4*i+3] = 0;
                        queue.Enqueue(i);
                    }
            }
            return false;
        }

        // A five-frame pulse can persist even if no individual pixel flashes.
        // Compare spatial contrast on a grey desktop and on the alpha matte
        // across all five positions of the 48 -> 60 Hz sampling cycle.
        static void MeasureContrast(BitmapSource image, byte[] pixels, double[] detail, double[] edge, int phase)
        {
            int w = image.PixelWidth, h = image.PixelHeight;
            image.CopyPixels(pixels,w*4,0);
            long area = 0, contrast = 0, contour = 0;
            for (int i = 0; i < w*h*4; i += 4)
            {
                int alpha = pixels[i+3];
                area += alpha;
                int grey = (54*pixels[i+2]+183*pixels[i+1]+19*pixels[i]+128*(255-alpha)+128)>>8;
                pixels[i] = (byte)grey;
                if (i < w*4 || i%(w*4) == 0) continue;
                int dx = grey-pixels[i-4], dy = grey-pixels[i-w*4];
                int ax = alpha-pixels[i-1], ay = alpha-pixels[i-w*4+3];
                contrast += dx*dx + dy*dy;
                contour += ax*ax + ay*ay;
            }
            Require(area > 0, "pounce has visible pixels");
            detail[phase] += Math.Sqrt(255.0*contrast/area);
            edge[phase] += Math.Sqrt(255.0*contour/area);
        }

        // Compare fur at the same display scale. The pouncing cat moves
        // across the entire stage, so mask the yarn by colour instead.
        static double CoatDetail(CatFrame frame, byte[] pixels, bool pounce, bool relative = false)
        {
            BitmapSource image = frame.Image;
            if (frame.Id == 0) image = new TransformedBitmap(image, new ScaleTransform(.75,.75));
            int w = image.PixelWidth, h = image.PixelHeight;
            image.CopyPixels(pixels,4*w,0);
            long sum = 0, count = 0, broad = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y*w+x)*4;
                    bool yarn = pounce && pixels[i+2]-pixels[i+1] > 60 && pixels[i+2]-pixels[i] > 60;
                    int luma = (54*pixels[i+2]+183*pixels[i+1]+19*pixels[i]+128)>>8;
                    pixels[i] = (byte)luma;
                    if (x < 3 || y < 3 || yarn) continue;
                    if (!pounce && (x+frame.X*3/2 < 235 || y+frame.Y*3/2 < 185)) continue;
                    if (pixels[i+3] < 245 || pixels[i-1] < 245 || pixels[i-4*w+3] < 245 ||
                        pixels[i-9] < 245 || pixels[i-12*w+3] < 245) continue;
                    int dx = luma-pixels[i-4], dy = luma-pixels[i-4*w];
                    sum += dx*dx+dy*dy;
                    int u = luma-pixels[i-12], v = luma-pixels[i-12*w];
                    broad += u*u+v*v;
                    count++;
                }
            Require(count > 500, "visible coat");
            return Math.Sqrt(sum/(double)(relative ? Math.Max(1,broad) : count));
        }

        static void CheckLoop(CatFilm clip, string wandBreed = null, bool pounce = false)
        {
            var start = clip.At(0);
            var previousFrame = start;
            var pixels = new byte[648*456*4];
            var coat = new List<double>();
            double restDetail = CoatDetail(start,pixels,pounce);
            double restScale = pounce ? CoatDetail(start,pixels,true,true) : restDetail;
            var detail = new double[5];
            var edge = new double[5];
            for (int i = 1; i < clip.Count; i++)
            {
                var scheduled = clip.At(i * 1000.0 / 60);
                Require(!Object.ReferenceEquals(scheduled, previousFrame), "advance at every 60Hz boundary");
                Require(scheduled.X >= 0 && scheduled.Y >= 0 && scheduled.X+scheduled.Width <= 432 &&
                    scheduled.Y+scheduled.Height <= 304 && scheduled.Image.IsFrozen, "valid frozen exposure");
                Require(scheduled.X%4 == 0 && scheduled.Y%4 == 0 && scheduled.Width%4 == 0 && scheduled.Height%4 == 0,
                    "integer device-pixel origin and extent at 100, 125, 150 and 200 percent");
                if (i < clip.Count-1)
                    Require(scheduled.Image.PixelWidth*2 == scheduled.Width*3 &&
                        scheduled.Image.PixelHeight*2 == scheduled.Height*3 &&
                        scheduled.Image.Format == PixelFormats.Pbgra32,"144 dpi true-colour animation");
                // Skip only the intentional fades to/from the seated portrait.
                if (wandBreed != null && i >= 14 && i < clip.Count-17)
                    foreach (int scale in new[] {100,125,150,200})
                        Require(CordConnected(scheduled, scale),
                            "wand cord " + wandBreed + " frame " + i + " scale " + scale);
                if (pounce && i >= 20 && i < 320)
                    MeasureContrast(scheduled.Image, pixels, detail, edge, i%5);
                if (i > 12 && i < clip.Count-13 && i%3 == 0)
                    coat.Add(CoatDetail(scheduled,pixels,pounce,pounce)/restScale);
                previousFrame = scheduled;
            }
            if (pounce)
            {
                Require(detail.Max()-detail.Min() < .03*detail.Average(), "steady pounce detail");
                Require(edge.Max()-edge.Min() < .03*edge.Average(), "steady pounce outline");
                // Check the near-stationary poses separately from the jump.
                // A fixed sharpness limit would treat tabby stripes like
                // black fur, despite the different idle contrast.
                foreach (int tick in new[] { 15, 18, 315, 318 })
                {
                    var pose = clip.At(tick*1000.0/60);
                    double seated = CoatDetail(pose,pixels,true)/restDetail;
                    Require(seated > .90 && seated < 1.10, "pounce seated detail " + tick + " " + seated);
                }
            }
            // The jump exposes different parts of the coat, often a smooth
            // belly. Compare fine to broad contrast there. The seated poses
            // above still use the absolute portrait contrast.
            coat.Sort();
            double ratio = coat[coat.Count/2];
            if (pounce) Require(ratio > .70 && ratio < 1.05, "pounce texture scale " + ratio);
            else Require(ratio > .75 && ratio < 1.20, "motion to portrait detail ratio " + ratio);
            Require(start.Image.PixelWidth == 288 && start.Image.PixelHeight == 256, "2x portrait");
            Require(start == clip.At(clip.Duration - 1), "begin and end on the same seated frame");
            Require(start != clip.At(clip.Duration * .42), "action differs from rest");
        }

        void CheckScheduleWheel()
        {
            var picker = TimePicker(0, false);
            var viewer = (ScrollViewer)picker.Template.FindName("OptionsScroll", picker);
            Require(!viewer.CanContentScroll, "time list uses pixel scrolling");
            viewer = CalendarScroller(new Border { Height = 24 * Hour });
            var size = new Size(300, 400);
            viewer.Measure(size);
            viewer.Arrange(new Rect(size));
            viewer.UpdateLayout();
            Action<int> wheel = delta => viewer.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice, 0, delta) { RoutedEvent = PreviewMouseWheelEvent });
            for (int i = 0; i < 12; i++) wheel(-10);
            viewer.UpdateLayout();
            Require(Math.Abs(viewer.VerticalOffset - Hour / 2) < 0.01, "small deltas add up to half an hour");
            wheel(120);
            viewer.UpdateLayout();
            Require(viewer.VerticalOffset == 0, "one wheel notch returns to start");
        }

        void CheckTodos(string folder)
        {
            toast.Visibility = Visibility.Collapsed;
            Action<string> click = text => Press(Controls<Button>(panel).Single(b =>
                b.Content is TextBlock && ((TextBlock)b.Content).Text == text));
            Action<string> preview = name => {
                var image = new RenderTargetBitmap(424, 692, 96, 96, PixelFormats.Pbgra32);
                Capture(this, image);
                Preview(folder, name, image);
            };
            NewTodo(today.AddDays(3));
            preview("TodoEditor");
            var fields = Controls<TextBox>(panel).ToList();
            var title = fields.Single(t => t.MaxLength == 120);
            title.Text = "完成架构设计文档";
            click("日程");
            click("待办");
            var clock = fields.Single(t => t.MaxLength == 5);
            clock.Text = "27:00";
            click("保存待办");
            Require(data.Todos.Count == 0 && panel != null, "reject invalid deadline");
            clock.Text = "18:45";
            click("保存待办");
            toast.Visibility = Visibility.Collapsed;
            var todo = data.Todos.Single();
            Require(store.Load().Todos.Single().Minute == 1125 && todo.Title == title.Text, "save precise deadline");
            EditTodo(todo, null);
            preview("TodoEdit");
            Controls<TextBox>(panel).Single(t => t.MaxLength == 5).Clear();
            click("保存待办");
            Require(todo.Minute == null, "date only");
            string[] titles = { "提交综合报告", "整理组会 PPT", "确认设计方案", "阅读论文" };
            for (int i = 0; i < titles.Length; i++)
                SaveTodo(null, today.AddDays(i == 3 ? 10 : i - 1), titles[i], Tags[i], "", "", 0);
            preview("Todos");
            Require(todoStrip.Children.Count == 6 && timeline.ViewportHeight > 100, "four tasks and visible timeline");
            Press(Controls<Button>(todoStrip).Single(b => (string)b.ToolTip == "收起待办"));
            Require(todoStrip.Children.Count == 2, "collapse tasks");
            TodoList(false);
            preview("TodoList");
            Press(Controls<Button>(panel).First(b => b.ToolTip as string == "完成待办"));
            Require(data.Food == 1 && data.OrderedTodos(true).Count() == 1, "reward task from list");
            preview("TodoPending");
            click("已完成 1");
            preview("TodoDone");
            Press(Controls<Button>(panel).Single(b => b.ToolTip as string == "撤销完成"));
            Require(!data.OrderedTodos(true).Any(), "undo from history");
            ClosePage();
            var soon = DateTime.Now.AddMinutes(5);
            SaveTodo(null, soon.Date, "检查提醒", Tags[0], "", soon.ToString("HH:mm"), -1);
            Require(urgentTodo && store.Load().Todos.Last().LastReminder == 10 &&
                kitten.ToolTip.ToString().Contains("检查提醒"), "urgent task and persisted reminder");
            CompleteTodo(data.Todos.Last());
            Require(!urgentTodo, "clear urgent task");
            toast.Visibility = Visibility.Collapsed;
            todosCollapsed = false;
            DrawTodos();
            Pick(today);
            preview("ScheduleStart");
            var grid = (Canvas)timeline.Content;
            Require(DropTarget(grid, new Point(1, 200), todo, null) == null, "ignore ruler");
            var ghost = DropPreview(grid);
            var block = DropTarget(grid, new Point(Gutter + 5, 9 * Hour + 12), todo, null, ghost);
            preview("SchedulePreview");
            Require(ghost.Height == Hour && Canvas.GetTop(ghost) == 9 * Hour + 8 &&
                data.Sessions(todo).Count == 0, "preview before commit");
            grid.Children.Remove(ghost);
            Require(block.Start == 540 && block.End == 600 && block.TodoId == todo.Id, "snap day and link");
            SaveDrop(block);
            preview("ScheduleDay");
            grid = (Canvas)timeline.Content;
            var resized = DropTarget(grid, new Point(Gutter + 5, 10.5 * Hour + 8), null, block);
            Require(resized.End == 630 && resized.Id == block.Id && resized.TodoId == todo.Id, "resize session");
            SaveDrop(resized);
            Pick(today, 1);
            preview("ScheduleWeek");
            grid = (Canvas)timeline.Content;
            var last = grid.Children.OfType<Canvas>().Last();
            ghost = DropPreview(grid);
            DropTarget(grid, new Point(Canvas.GetLeft(last) + 2, 9.5 * Hour + 8), todo, null, ghost);
            preview("ScheduleWeekPreview");
            Require(ghost.Width == last.Width && Canvas.GetLeft(ghost) == Canvas.GetLeft(last), "week preview");
            grid.Children.Remove(ghost);
            var sunday = DropTarget(grid, new Point(Canvas.GetLeft(last) + 2, 24 * Hour), todo, null);
            Require(sunday.Start == 1410 && sunday.End == 1440 &&
                Planner.Day(sunday.Date).DayOfWeek == DayOfWeek.Sunday, "week column and midnight limit");
            SaveDrop(sunday);
            Require(store.Load().Sessions(todo).Count == 2, "persist multiple sessions");
            ToggleDone(resized);
            Require(!todo.Done && Totals(data.Sessions(todo)).Contains("1 小时 30 分钟"), "independent totals");
            toast.Visibility = Visibility.Collapsed;
            TodoDetails(todo);
            preview("ScheduleDetails");
            Press(Controls<Button>(panel).First(b => b.ToolTip as string == "定位到日程"));
            preview("ScheduleJump");
            Require(view == 0 && selected == today && panel == null, "jump to linked day");
            Press(Controls<Button>(calendar).First(b => (b.ToolTip as string ?? "").StartsWith("查看关联待办")));
            preview("ScheduleParent");
            Require(page == "details", "jump to parent");
            Func<ComboBox> links = () => Controls<ComboBox>(panel).Single(b =>
                b.Items.OfType<ComboBoxItem>().Any(i => i.Tag as string == todo.Id));
            Editor(resized);
            preview("ScheduleEdit");
            links().SelectedIndex = 0;
            click("保存日程");
            Require(data.Sessions(todo).Count == 1, "unlink without deleting");
            Editor(data.Edits[resized.Id]);
            preview("ScheduleRelink");
            links().SelectedValue = todo.Id;
            click("保存日程");
            Require(store.Load().Sessions(todo).Count == 2, "manually relink");
        }

        void CheckWidget(string folder)
        {
            bool launch = false;
            startsAtLogin = () => launch;
            setStartup = enabled => { launch = enabled; };
            StartCat();
            Require(cat.Width == 432 && cat.Height == 330, "default build includes jump headroom");
            Require(idleTimer.IsEnabled && idleTimer.Interval.TotalMinutes >= 30 &&
                idleTimer.Interval.TotalMinutes <= 60, "first idle action waits 30 to 60 minutes");
            for (int i = 0; i < 128; i++)
            {
                var interval = NextIdleInterval();
                Require(interval.TotalMinutes >= 30 && interval.TotalMinutes <= 60,
                    "subsequent idle actions wait 30 to 60 minutes");
            }
            CheckMotion();
            BuildAgenda();
            Require(cat.Topmost && !Topmost, "cat floats independently of the agenda");
            Press(pinButton);
            Press(pinButton);
            Require(cat.Topmost && !Topmost && !data.Pinned, "unpinning the agenda leaves the cat on top");
            var area = CatMonitor(true);
            double parked = area.Bottom - CatInsetY - 24;
            cat.Top = parked;
            KeepCatVisible();
            Require(cat.Top == parked, "preserve placement over the taskbar with controls below the edge");
            cat.Top = area.Bottom - 25;
            cat.Left = area.Right - 25;
            KeepCatVisible();
            Require(cat.Top == area.Bottom - 25, "no bottom clamp");
            ResetCatPosition();
            Require(cat.Top + cat.Height <= SystemParameters.WorkArea.Bottom && !data.CatTop.HasValue,
                "tray restores a cat dragged out of reach");
            CheckScheduleWheel();
            Settings();
            var settings = new RenderTargetBitmap(424, 692, 96, 96, PixelFormats.Pbgra32);
            Capture(this, settings);
            Preview(folder, "Settings", settings);
            Func<CheckBox> startup = () => Controls<CheckBox>(panel).Single(c => c.Content.ToString().StartsWith("登录 Windows"));
            Require(startup().IsChecked == false && StartupCommand.StartsWith("\"") && StartupCommand.EndsWith(".exe\""), "startup opt-in");
            startup().IsChecked = true;
            var choices = Controls<Button>(panel).Where(b => b.Tag is string).ToList();
            Require(choices.Count == Breeds.Length, "cat selector");
            Press(choices.Last());
            Require(activeBreed == "Bangs", "live preview");
            ClosePage();
            Require(activeBreed == "Calico" && !launch, "cancel preview and startup");
            Settings();
            Capture(this, settings);
            startup().IsChecked = true;
            Press(Controls<Button>(panel).Single(b => (string)b.Tag == "Siamese"));
            var industry = Controls<ComboBox>(panel).Single(c => c.Items.Contains(Planner.General));
            industry.SelectedIndex = industry.Items.Count - 1;
            Controls<TextBox>(panel).Single(b => b.MaxLength == 40).Text = "建筑设计";
            Controls<TextBox>(panel).Single(b => b.MaxLength == 1200).Text = "关注无障碍改造，写两条";
            Controls<TextBox>(panel).Single(b => b.MaxLength == 600).Text = "结构力学";
            Controls<ComboBox>(panel).Single(c => c.Items.Contains("资深")).SelectedItem = "资深";
            Controls<CheckBox>(panel).Single(c => c.Content.ToString().StartsWith("每天安排")).IsChecked = true;
            foreach (var label in new[] {"日报", "面试", "模型"})
            {
                Press(Controls<Button>(panel).Single(b => b.Content is TextBlock && ((TextBlock)b.Content).Text == label));
                Capture(this, settings);
                Preview(folder, label, settings);
            }
            var provider = Controls<ComboBox>(panel).Single(c => c.Items.Contains(ModelHost.Choices[0]));
            var password = Controls<PasswordBox>(panel).Single();
            password.Password = "never-copy-between-providers";
            provider.SelectedIndex = 1;
            Require(password.Password == "", "key cleared on endpoint switch");
            Controls<CheckBox>(panel).Single(c => c.Content.ToString().StartsWith("自动生成")).IsChecked = false;
            password.Password = "mock.client+key_1234567";
            Press(Controls<Button>(panel).Single(b => b.Content is TextBlock && ((TextBlock)b.Content).Text == "保存设置"));
            var saved = store.Load();
            Require(launch, "enable startup on save");
            Require(saved.CatBreed == "Siamese" && saved.Industry == "建筑设计" && saved.DailyTraining, "save preferences");
            Require(saved.BriefRequest == "关注无障碍改造，写两条" && saved.InterviewScope == "结构力学" &&
                saved.Difficulty == "资深", "independent natural language preferences");
            Require(saved.Endpoint == "https://api.deepseek.com/chat/completions" &&
                store.ReadKey(saved.Endpoint) == "mock.client+key_1234567" && !store.HasSavedKey(ModelHost.Default),
                "provider-specific encrypted key");
            store.SetKey(saved.Endpoint,"");
            Settings();
            Capture(this, settings);
            Require(startup().IsChecked == true, "load startup state");
            startup().IsChecked = false;
            Press(Controls<Button>(panel).Single(b => b.Content is TextBlock && ((TextBlock)b.Content).Text == "保存设置"));
            Require(!launch, "disable startup");
            var agenda = new RenderTargetBitmap(424, 692, 96, 96, PixelFormats.Pbgra32);
            Capture(this, agenda);
            Preview(folder, "Agenda", agenda);
            var samples = (Activity[])Enum.GetValues(typeof(Activity));
            var montage = new RenderTargetBitmap(142 * samples.Length, 152 * Breeds.Length, 96, 96, PixelFormats.Pbgra32);
            for (int i = 0; i < Breeds.Length; i++)
            {
                Console.WriteLine("Checking motion for " + Breeds[i]);
                ShowBreed(Breeds[i]);
                for (int j = 0; j < samples.Length; j++)
                {
                    Perform(samples[j]);
                    if (film != null)
                    {
                        Require(film.Count >= 24 && Math.Abs(film.Duration - film.Count*1000.0/60) < 1, "60 Hz timeline " + samples[j]);
                        CheckLoop(film, samples[j] == Activity.Wand ? Breeds[i] : null, samples[j] == Activity.Ball);
                        var start = film.At(0);
                        Require(start == Seated(Breeds[i]) && start == kitten.Frame,
                            "shared idle pose " + Breeds[i] + " " + samples[j]);
                        if (samples[j] == Activity.Ball || samples[j] == Activity.Knock || samples[j] == Activity.Wand)
                            Require(film.Count >= 180 && Math.Abs(film.Duration-film.Count*1000.0/60)<1, "60 Hz interactive timeline");
                        Animate(film.Duration * .0005);
                        Require(kitten.Frame != start && activity == samples[j], "frame " + samples[j]);
                    }
                    Capture(cat, montage, j * 142, i * 152);
                    Animate(15);
                    Require(!elapsed.IsRunning && activity == Activity.Rest, "return to rest");
                }
            }
            Preview(folder, "Cats", montage);
            if (folder != null) PreviewActions(folder);
            data.DailyTraining = false;
            var now = DateTime.Now;
            var task = new Appointment { Id = "reminder", Title = "meeting", Date = Planner.Key(now),
                End = Math.Min(1440, (int)now.TimeOfDay.TotalMinutes + 5) };
            data.Edits.Add(task.Id, task);
            CheckDeadlines();
            Require(activity == Activity.Knock && data.Food == 0, "knock without feeding");
            Animate(10);
            CheckDeadlines();
            Require(activity == Activity.Rest, "no repeated knock");
            ToggleDone(task);
            Require(deadline == null && data.Food == 1, "complete and reward");
            Feed();
            PlayBall();
            PlayWand();
            PreviewKnock();
            Require(eating && !bowl.IsEnabled && data.Food == 0, "protect feeding");
            if (queued == Activity.Eat) Animate(10);
            Animate(10);
            Require(bowl.IsEnabled && !eating, "enable bowl");
            data.Edits.Remove(task.Id);
            DrawCalendar();
            CheckTodos(folder);
        }
    }
}
