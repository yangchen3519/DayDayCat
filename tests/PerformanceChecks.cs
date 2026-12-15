using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DayDayCat
{
    // Opt-in measurements, not time limits for CI. No user data, tray, model
    // traffic, or visible windows. All measurements use the production code.
    public partial class Widget
    {
        [STAThread]
        public static int Main()
        {
            var dir = Path.Combine(Path.GetTempPath(), "DayDayCat-perf-" + Guid.NewGuid().ToString("N"));
            try
            {
                Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
                AppDomain.MonitoringIsEnabled = true;
                var watch = Stopwatch.StartNew();
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var widget = new Widget(new LocalStore(dir));
                widget.StartCat();
                Console.WriteLine("WPF + empty planner + cat setup: {0:F1} ms", watch.Elapsed.TotalMilliseconds);
                widget.Benchmark();
                widget.Close();
                app.Shutdown();
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally
            {
                if (Directory.Exists(dir))
                {
                    File.Delete(Path.Combine(dir, "planner.json"));
                    File.Delete(Path.Combine(dir, "planner.json.tmp"));
                    Directory.Delete(dir);
                }
            }
        }

        static void Measure(string name, int repetitions, Action action)
        {
            action();
            var times = new double[5];
            var watch = new Stopwatch();
            long start = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            for (int run = 0; run < times.Length; run++)
            {
                watch.Restart();
                for (int i = 0; i < repetitions; i++) action();
                times[run] = watch.Elapsed.TotalMilliseconds / repetitions;
            }
            long allocated = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - start;
            Array.Sort(times);
            Console.WriteLine("{0,-27} {1,9:F3} ms  {2,10:F1} KiB/op", name, times[2],
                allocated / 1024.0 / (repetitions * times.Length));
        }

        void Benchmark()
        {
            var date = new DateTime(2028, 2, 29, 12, 0, 0);
            var first = new DateTime(2028, 1, 1);
            for (int i = 0; i < 5000; i++)
            {
                string id = "entry-" + i;
                int start = 360 + i % 20 * 30;
                data.Edits.Add(id, new Appointment { Id = id, Date = Planner.Key(first.AddDays(i % 366)),
                    Title = "Test " + i, Tag = "公司", Notes = "", Start = start, End = start + 35 });
                if (i % 5 == 0) continue;
                data.Completed.Add(id);
                data.Rewarded.Add(id);
            }
            Console.WriteLine("Median of 5 batches. Managed allocation estimate. 5000 events, 4000 completed.");
            Measure("Annual counts", 4, () => data.MonthCounts(2028));
            Measure("Week lookup", 10, () => data.ForDays(date, 7));
            Measure("Reminder lookup", 30, () => data.DueSoon(date));
            Measure("Save planner", 1, () => store.Save(data));
            Measure("Load planner", 1, () => store.Load());
            var clock = Stopwatch.StartNew();
            BuildAgenda();
            Console.WriteLine("First agenda construction: {0:F1} ms", clock.Elapsed.TotalMilliseconds);
            Measure("Week view construction", 2, () => Pick(date, 1));
            Measure("Month view construction", 2, () => Pick(date, 2));
            Measure("Year view construction", 2, () => Pick(date, 3));
            var overlaps = data.Edits.Values.Take(1500).Select(e => new Appointment {
                Title = e.Title, Tag = e.Tag, Start = 540, End = 600
            }).ToList();
            Measure("1500 overlapping events", 3, () => PlaceGroup(new Canvas { Height = 1800 }, overlaps, 320));

            var rest = Seated("Calico");
            Measure("Ball clip index", 4, () => GC.KeepAlive(new CatFilm("Calico.Ball", rest)));
            Measure("Ball first batch", 1, () => GC.KeepAlive(new CatFilm("Calico.Ball", rest, true)));
            Measure("Ball full decode", 1, () => {
                var clip = new CatFilm("Calico.Ball", rest);
                for (int i = 0; i < clip.Count; i++) clip.At(i * 1000.0 / 60);
            });
        }
    }
}
