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
            var fromWorker = System.Threading.Tasks.Task.Run(() => new CatFilm("Calico.Ball")).GetAwaiter().GetResult();
            Require(fromWorker.At(0).IsFrozen, "decoded frames cross threads");
            CheckLoop(fromWorker);
            PlayWand();
            var first = kitten.Source;
            Animate(.48);
            Require(activity == Activity.Wand && kitten.Source != first, "animated GIF advances");
            PlayBall();
            Require(activity == Activity.Wand && queued == Activity.Ball, "queue until seated");
            Animate(10);
            Require(activity == Activity.Ball && queued == Activity.Rest, "next clip plays");
            Animate(10);
            Require(activity == Activity.Rest && !elapsed.IsRunning && film == null, "release rendering at rest");
        }

        static void CheckLoop(CatFilm clip)
        {
            var start = clip.At(0);
            var previousFrame = start;
            for (int i = 1; i < clip.Count; i++)
            {
                var scheduled = clip.At(i * 1000.0 / 60);
                Require(!Object.ReferenceEquals(scheduled, previousFrame), "advance at every 60Hz boundary");
                previousFrame = scheduled;
            }
            int stride = (start.PixelWidth * start.Format.BitsPerPixel + 7) / 8;
            byte[] a = new byte[stride * start.PixelHeight], b = new byte[a.Length];
            start.CopyPixels(a, stride, 0);
            clip.At(clip.Duration - 1).CopyPixels(b, stride, 0);
            if (start.PixelWidth == 213)
                Require(a.SequenceEqual(b), "seated first and last GIF frames match");
            clip.At(clip.Duration * .42).CopyPixels(b, stride, 0);
            Require(!a.SequenceEqual(b), "action differs from rest");
        }

        void CheckWidget(string folder)
        {
            bool launch = false;
            startsAtLogin = () => launch;
            setStartup = enabled => { launch = enabled; };
            StartCat();
            Require(cat.Width == 432 && cat.Height == 330, "default build includes jump headroom");
            CheckMotion();
            BuildAgenda();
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
                ShowBreed(Breeds[i]);
                for (int j = 0; j < samples.Length; j++)
                {
                    Perform(samples[j]);
                    if (film != null)
                    {
                        Require(film.Count >= 24 && Math.Abs(film.Duration - film.Count*1000.0/60) < 1, "60 Hz GIF timeline " + samples[j]);
                        CheckLoop(film);
                        var start = film.At(0);
                        int width = samples[j] == Activity.Ball ? 432 : samples[j] == Activity.Wand ? 352 : 280;
                        int height = samples[j] == Activity.Ball ? 304 : samples[j] == Activity.Wand ? 212 : 172;
                        Require(start.PixelWidth == width && start.PixelHeight == height,
                            "video canvas " + Breeds[i] + " " + samples[j]);
                        if (samples[j] == Activity.Ball || samples[j] == Activity.Knock || samples[j] == Activity.Wand)
                            Require(film.Count >= 180 && Math.Abs(film.Duration-film.Count*1000.0/60)<1, "60 Hz interactive timeline");
                        Animate(film.Duration * .0005);
                        Require(kitten.Source != start && activity == samples[j], "frame " + samples[j]);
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
        }
    }
}
