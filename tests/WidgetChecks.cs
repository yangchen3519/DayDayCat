using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DayDayUP
{
    public partial class Widget
    {
        // Exercise the real WPF layout and embedded frames without showing a window,
        // registering a tray icon, opening the user's planner or making API calls.
        [STAThread]
        public static int Main(string[] args)
        {
            string temp = Path.Combine(Path.GetTempPath(), "DayDayUP-" + Guid.NewGuid().ToString("N"));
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
                var bounds = new Rect(x, y, size.Width, size.Height);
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
                for (int frame = 0; frame < 104; frame++)
                {
                    var image = new RenderTargetBitmap(639, 228, 144, 144, PixelFormats.Pbgra32);
                    for (int i = 0; i < cats.Length; i++)
                    {
                        cats[i].Animate(frame * .05);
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
                bytes[17] = 5;
                output.Write(bytes, 13, bytes.Length - 14);
            }
        }

        void CheckMotion()
        {
            PlayWand();
            Animate(.25);
            double raisedFrom = current.Arm;
            Animate(CatScene.WandHit);
            Require(current.To == Pose.Swat && current.Arm > raisedFrom + 30, "paw swings through the feathers");
            Animate(CatScene.WandHit + CatScene.Swing);
            Require(current.To == Pose.Reach && current.Blend == 1, "high reach");
            PlayBall();
            Require(interrupted.Action == Activity.Wand && current.Action == Activity.Ball, "handoff to ball");

            foreach (var hit in new[] { CatScene.FirstHit, CatScene.SecondHit })
            {
                Animate(hit - .14);
                Require(current.Lift > 9, "pounce is airborne");
                Animate(hit);
                var caught = CatScene.YarnAt(hit);
                var held = CatScene.YarnAt(hit + .08);
                Require(current.To == (hit == CatScene.FirstHit ? Pose.Leap : Pose.LeapRight) &&
                    current.Blend == 1 && current.Lift == 0, "paws on floor at contact");
                Require(caught.Grip == 1 && caught.Height == 0 && held.X == caught.X &&
                    held.Height == 0 && held.Grip == 1, "pin the ball before releasing it");
                Require(CatScene.YarnAt(hit + .3).Height > 0, "rebound");
            }
            var last = CatScene.YarnAt(0);
            for (int i = 1; i <= 235; i++)
            {
                var next = CatScene.YarnAt(i / 60.0);
                Require(Math.Abs(next.X - last.X) < 3 && Math.Abs(next.Height - last.Height) < 3 &&
                    next.Height >= 0 && next.Grip >= 0 && next.Grip <= 1, "continuous yarn trajectory");
                last = next;
            }
            Animate(CatScene.BallEnd);
            Require(activity == Activity.Rest && !elapsed.IsRunning, "release render subscription");
            PreviewKnock();
            Animate(.42);
            Require(bowl.RenderTransform.Value.OffsetX != 0, "tap moves bowl");
            PlayWand();
            Require(bowl.RenderTransform.Value.IsIdentity, "interrupted tap resets bowl");
            Animate(10);
        }

        void CheckWidget(string folder)
        {
            StartCat();
            CheckMotion();
            BuildAgenda();
            Settings();
            var settings = new RenderTargetBitmap(424, 692, 96, 96, PixelFormats.Pbgra32);
            Capture(this, settings);
            Preview(folder, "Settings", settings);
            var choices = Controls<Button>(panel).Where(b => b.Tag is string).ToList();
            Require(choices.Count == Breeds.Length, "cat selector");
            Press(choices.Last());
            Require(activeBreed == "Bangs", "live preview");
            ClosePage();
            Require(activeBreed == "Calico", "cancel preview");
            Settings();
            Capture(this, settings);
            Press(Controls<Button>(panel).Single(b => (string)b.Tag == "Siamese"));
            Press(Controls<Button>(panel).Single(b => b.Content is TextBlock && ((TextBlock)b.Content).Text == "保存设置"));
            var saved = store.Load();
            Require(saved.CatBreed == "Siamese", "save preferences");
            var agenda = new RenderTargetBitmap(424, 692, 96, 96, PixelFormats.Pbgra32);
            Capture(this, agenda);
            Preview(folder, "Agenda", agenda);
            var samples = new[] { Activity.Rest, Activity.Blink, Activity.Pet, Activity.Wand, Activity.Wand,
                Activity.Ball, Activity.Ball, Activity.Ball, Activity.Ball, Activity.Wash, Activity.Nap, Activity.Stretch,
                Activity.Knock, Activity.Knock, Activity.Eat };
            var times = new[] { 0, .1, .5, CatScene.WandHit, CatScene.WandHit + CatScene.Swing, .75,
                CatScene.FirstHit, (CatScene.FirstHit + CatScene.SecondHit) / 2, CatScene.SecondHit, .5, 1.6, 1.2, .2, .46, .5 };
            var montage = new RenderTargetBitmap(142 * samples.Length, 152 * Breeds.Length, 96, 96, PixelFormats.Pbgra32);
            for (int i = 0; i < Breeds.Length; i++)
            {
                ShowBreed(Breeds[i]);
                for (int j = 0; j < samples.Length; j++)
                {
                    Perform(samples[j]);
                    Animate(times[j]);
                    Require(current.Action == samples[j] && (samples[j] == Activity.Rest || current.Blend == 1),
                        "frame " + samples[j]);
                    Capture(cat, montage, j * 142, i * 152);
                    Animate(10);
                    Require(!elapsed.IsRunning && activity == Activity.Rest, "return to rest");
                }
            }
            Preview(folder, "Cats", montage);
            if (folder != null) PreviewActions(folder);
            data.Anchor = Planner.Key(DateTime.Today.AddDays(1));
            var now = DateTime.Now;
            var task = new Appointment { Id = "reminder", Title = "meeting", Date = Planner.Key(now),
                End = Math.Min(1440, (int)now.TimeOfDay.TotalMinutes + 5) };
            data.Edits.Add(task.Id, task);
            CheckDeadlines();
            Require(activity == Activity.Knock && data.Food == 0, "knock without feeding");
            Animate(5);
            CheckDeadlines();
            Require(activity == Activity.Rest, "no repeated knock");
            ToggleDone(task);
            Require(deadline == null && data.Food == 1, "complete and reward");
            Feed();
            PlayBall();
            PlayWand();
            PreviewKnock();
            Require(eating && !bowl.IsEnabled && data.Food == 0, "protect feeding");
            Animate(4);
            Require(bowl.IsEnabled && !eating, "enable bowl");
        }
    }
}
