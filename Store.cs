using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace DayDayUP
{
    public class Appointment
    {
        public string Id, Date, Title, Tag, Notes;
        public int Start, End;
        [ScriptIgnore]
        public bool IsTraining { get { return Id.StartsWith("training-", StringComparison.Ordinal); } }
    }

    public class Article
    {
        public string Title, Summary, Date, Detail, Impact, Url;
    }

    public class Review
    {
        public string Answer, Feedback, FollowUp, Focus;
    }

    public class Exercise
    {
        public string Topic, Conditions, Question, Plan;
        public List<Review> Reviews = new List<Review>();
        public string Draft = "";
    }

    public class Planner
    {
        public string CatBreed = "Calico";
        public string Anchor = Key(DateTime.Today);
        public bool Pinned;
        public double? Left, Top;
        public double? CatLeft, CatTop;
        public int Food;
        public bool DailyRewardsMigrated;
        public List<string> Completed = new List<string>();
        public List<string> Rewarded = new List<string>();
        public string Model = "gpt-5.4-mini";
        public bool Auto = true;
        public Dictionary<string, Appointment> Edits = new Dictionary<string, Appointment>();
        public Dictionary<string, Exercise> Exercises = new Dictionary<string, Exercise>();
        public List<Article> News = new List<Article>();
        public string Edition = "";

        public static string Key(DateTime day) { return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        public static DateTime Day(string date)
        {
            return DateTime.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static string Time(int minute)
        {
            return String.Format("{0:00}:{1:00}", minute / 60, minute % 60);
        }

        public static string SessionId(DateTime day) { return "training-" + Key(day); }

        public List<Appointment> On(DateTime day) { return ForDays(day, 1)[0]; }

        // Scan saved edits once per visible range, including sessions moved into it.
        public List<Appointment>[] ForDays(DateTime first, int count)
        {
            var days = new List<Appointment>[count];
            var byDate = new Dictionary<string, List<Appointment>>(count);
            for (int i = 0; i < count; i++)
            {
                string date = Key(first.AddDays(i));
                var events = days[i] = new List<Appointment>();
                byDate.Add(date, events);
                string id = "training-" + date;
                if (String.CompareOrdinal(date, Anchor) < 0 || Edits.ContainsKey(id)) continue;
                Exercise task;
                string title = Exercises.TryGetValue(id, out task) ? task.Topic :
                    date == Anchor ? "Occupancy 与 Warp 调度" : "GPU 架构面试训练";
                const int start = 7 * 60 + 30;
                events.Add(new Appointment {
                    Id = id, Date = date, Start = start, End = start + 60, Title = title, Tag = "面试", Notes = ""
                });
            }
            foreach (var edit in Edits.Values)
            {
                List<Appointment> events;
                if (edit != null && byDate.TryGetValue(edit.Date, out events)) events.Add(edit);
            }
            foreach (var events in days)
                if (events.Count > 1)
                    events.Sort((a, b) => a.Start == b.Start ? b.End.CompareTo(a.End) : a.Start.CompareTo(b.Start));
            return days;
        }

        public int[] MonthCounts(int year)
        {
            var counts = new int[12];
            DateTime anchor = Day(Anchor);
            for (int month = 1; month <= 12; month++)
            {
                var last = new DateTime(year, month, DateTime.DaysInMonth(year, month));
                if (last >= anchor) counts[month - 1] = Math.Min(last.Day, (last - anchor).Days + 1);
            }
            // An edited training replaces its original day, even when deleted or moved across years.
            string prefix = year.ToString("0000", CultureInfo.InvariantCulture) + "-";
            string training = "training-" + prefix;
            foreach (var edit in Edits)
            {
                if (edit.Key.StartsWith(training, StringComparison.Ordinal))
                {
                    var original = Day(edit.Key.Substring("training-".Length));
                    if (original >= anchor) counts[original.Month - 1]--;
                }
                if (edit.Value != null && edit.Value.Date.StartsWith(prefix, StringComparison.Ordinal))
                    counts[Day(edit.Value.Date).Month - 1]++;
            }
            return counts;
        }

        public const int ReminderMinutes = 10;

        public List<Appointment> DueSoon(DateTime now)
        {
            double minute = now.TimeOfDay.TotalMinutes;
            return On(now).Where(item => item.End > minute && item.End <= minute + ReminderMinutes &&
                !Completed.Contains(item.Id)).OrderBy(item => item.End).ToList();
        }

        public void Delete(Appointment item)
        {
            if (item.IsTraining) Edits[item.Id] = null;
            else Edits.Remove(item.Id);
        }

        public bool Toggle(Appointment item, DateTime now)
        {
            if (Completed.Remove(item.Id)) return false;
            Completed.Add(item.Id);
            return item.Date == Key(now) && GrantFood(item.Id);
        }

        bool GrantFood(string id)
        {
            if (Rewarded.Contains(id)) return false;
            Rewarded.Add(id);
            Food++;
            return true;
        }

        // Old versions only rewarded on-time check-offs. Reconcile today's existing
        // checkmarks once, so checking off a future date never pays on a later launch.
        public int MigrateDailyRewards(DateTime today)
        {
            if (DailyRewardsMigrated) return 0;
            int before = Food;
            if (Completed.Count > 0)
                foreach (var item in On(today))
                    if (Completed.Contains(item.Id)) GrantFood(item.Id);
            DailyRewardsMigrated = true;
            return Food - before;
        }

        public static List<Article> ReadingList()
        {
            return new List<Article> {
                new Article {
                    Title = "CXL 让多台主机共享 KV 缓存", Date = "2026-12-08",
                    Summary = "TraCT 将首轮计算和解码之间的交接移到共享内存。",
                    Detail = "TraCT 在 vLLM 中接入 CXL 共享内存，把 KV 交接和跨请求的前缀复用合并。作者在 1 个 Prefill、1 个 Decode 实例和 100 个并发会话下，测得平均首字延迟约为 LMCache 的 1/2.6。",
                    Impact = "共享内存省去了部分网络搬运，也引入了跨主机同步。阅读时可以把锁等待、数据可见性和实际数据传输拆开计时。",
                    Url = "https://arxiv.org/abs/2612.13607"
                },
                new Article {
                    Title = "AMD 拆解 MoE 推理的跨卡开销", Date = "2026-12-07",
                    Summary = "Petit MegaMoE 用 xGMI 直传，缩短专家等待时间。",
                    Detail = "小批量解码时，每个专家拿到的 Token 少，通信和同步更难被计算覆盖。Petit MegaMoE 结合线性对端内存布局、直接传输、细粒度同步和常驻 GPU 工作线程。",
                    Impact = "看单次传输带宽之外，还可以测量从路由决定到专家真正开算之间的等待。对比均匀路由和专家热点能检验这一优化的边界。",
                    Url = "https://rocm.blogs.amd.com/ecosystems-and-partners/petit-megamoe/README.html"
                },
                new Article {
                    Title = "异步注意力把 KV 读取移出关键路径", Date = "2026-12-03",
                    Summary = "延后使用注意力结果，让读取和后续层计算并行。",
                    Detail = "Async Attention 在解码时延后消费注意力结果，让相邻 Token 有机会共享 KV 读取，或将部分检索移至 CPU。论文报告受控实验中的平均准确率下降了 0.3 个百分点。",
                    Impact = "这种重叠依赖模型结构。建模时应分别量化可覆盖的延迟、额外状态和精度变化，单独评估 Prefill 和 Decode。",
                    Url = "https://arxiv.org/abs/2612.13771"
                }
            };
        }
    }

    public class LocalStore
    {
        readonly string directory;
        string FileName { get { return Path.Combine(directory, "planner.json"); } }
        string KeyPath { get { return Path.Combine(directory, "openai.bin"); } }
        public bool HasSavedKey { get { return File.Exists(KeyPath); } }
        public bool HasPlanner { get { return File.Exists(FileName); } }

        public LocalStore(string path)
        {
            directory = path;
            Directory.CreateDirectory(directory);
        }

        public static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = 16000000 };
        }

        public Planner Load()
        {
            if (!HasPlanner) return new Planner();
            var data = Json().Deserialize<Planner>(File.ReadAllText(FileName));
            if (data == null || data.Edits == null || data.Exercises == null || data.News == null)
                throw new InvalidDataException("日程文件不完整，请检查 planner.json。");
            return data;
        }

        static void Write(string path, byte[] content)
        {
            string temporary = path + ".tmp";
            File.WriteAllBytes(temporary, content);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }

        public void Save(Planner data)
        {
            Write(FileName, Encoding.UTF8.GetBytes(Json().Serialize(data)));
        }

        public string ReadKey()
        {
            if (!HasSavedKey) return (Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? "").Trim();
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(KeyPath), null, DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(plain); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        public void SetKey(string value)
        {
            if (String.IsNullOrEmpty(value)) { File.Delete(KeyPath); return; }
            byte[] plain = Encoding.UTF8.GetBytes(value);
            try { Write(KeyPath, ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser)); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }
    }
}
