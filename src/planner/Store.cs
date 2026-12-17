using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace DayDayCat
{
    public class Appointment
    {
        public string Id, Date, Title, Tag, Notes, TodoId;
        public int Start, End;
        [ScriptIgnore]
        public bool IsTraining { get { return Id.StartsWith("training-", StringComparison.Ordinal); } }
    }

    public class Todo
    {
        public string Id, Date, Title, Tag, Notes;
        public int? Minute;
        public bool Done;
        // -1 uses all three stages, 0 is silent, positive values select one lead time.
        public int Reminder = -1;
        public int LastReminder;

        public DateTime Deadline()
        {
            var day = Planner.Day(Date);
            return Minute.HasValue ? day.AddMinutes(Minute.Value) : day.AddDays(1);
        }

        public int Alert(DateTime now)
        {
            if (Done || Reminder == 0) return 0;
            double left = (Deadline() - now).TotalMinutes;
            if (left <= 0) return 0;
            if (Reminder > 0) return left <= Reminder ? Reminder : 0;
            return left <= 10 ? 10 : left <= 60 ? 60 : left <= 1440 ? 1440 : 0;
        }
    }

    public class Article
    {
        public string Title, Summary, Date, Detail, Impact, Url;
    }

    public class Digest
    {
        public string Date = "";
        public string Request = "", Generator = "";
        public List<Article> Stories = new List<Article>();
    }

    public class Review
    {
        public string Answer, Feedback, FollowUp, Focus;
    }

    public class Exercise
    {
        // Previously saved exercises all belonged to the chip track.
        public string Industry = Planner.Chips;
        public string Scope = "", Difficulty = "自适应";
        public string Topic, Conditions, Question, Plan;
        public List<Review> Reviews = new List<Review>();
        public string Draft = "";
    }

    public class Planner
    {
        public const string Chips = "AI 芯片", General = "综合";
        public static readonly string[] Industries = {
            General, Chips, "人工智能", "软件开发", "金融", "智能制造", "新能源", "消费零售", "教育", "文化传媒"
        };
        // Old chip-only files have no Industry member. A new planner still
        // starts with General and persists it on the first save.
        string industry;
        public string Industry { get { return industry ?? General; } set { industry = value; } }
        internal bool HasIndustry { get { return industry != null; } }
        public string BriefRequest = "";
        public string InterviewScope = "", Difficulty = "自适应";
        public static readonly string[] Levels = { "自适应", "入门", "进阶", "资深" };
        public string Endpoint = ModelHost.Default;
        public string CatBreed = "Calico";
        public bool DailyTraining;
        public string Anchor = Key(DateTime.Today);
        public bool Pinned;
        public double? Left, Top;
        public double? CatLeft, CatTop;
        public int Food;
        public bool DailyRewardsMigrated;
        public List<string> Completed = new List<string>();
        public List<string> Rewarded = new List<string>();
        public string Model = "gpt-5.4-mini";
        [ScriptIgnore]
        public string Generator { get { return Endpoint + " " + Model; } }
        [ScriptIgnore]
        public bool DigestMatches { get { return CurrentDigest.Request == BriefRequest && CurrentDigest.Generator == Generator; } }
        public bool Auto = true;
        public Dictionary<string, Appointment> Edits = new Dictionary<string, Appointment>();
        public List<Todo> Todos = new List<Todo>();

        public IEnumerable<Todo> OrderedTodos(bool done = false)
        {
            return Todos.Where(t => t.Done == done).OrderBy(t => t.Deadline());
        }

        public bool ToggleTodo(Todo task)
        {
            task.Done = !task.Done;
            return task.Done && GrantFood(task.Id);
        }

        public Todo LinkedTodo(Appointment item)
        {
            return item.TodoId == null ? null : Todos.FirstOrDefault(t => t.Id == item.TodoId);
        }

        public List<Appointment> Sessions(Todo task)
        {
            return Edits.Values.Where(a => a != null && a.TodoId != null && a.TodoId == task.Id)
                .OrderBy(a => a.Date, StringComparer.Ordinal).ThenBy(a => a.Start).ToList();
        }

        public List<Appointment> FutureSessions(Todo task, DateTime now)
        {
            return Sessions(task).Where(a => !Completed.Contains(a.Id) && Day(a.Date).AddMinutes(a.Start) > now).ToList();
        }

        public void DeleteTodo(Todo task, bool removeSessions)
        {
            foreach (var item in Sessions(task))
                if (removeSessions) Delete(item);
                else item.TodoId = null;
            Todos.Remove(task);
        }

        public static bool PastDeadline(Appointment item, Todo task)
        {
            return task != null && Day(item.Date).AddMinutes(item.End) > task.Deadline();
        }
        public Dictionary<string, Exercise> Exercises = new Dictionary<string, Exercise>();
        public Dictionary<string, Digest> Digests = new Dictionary<string, Digest>();

        [ScriptIgnore]
        public Digest CurrentDigest
        {
            get
            {
                Digest digest;
                return Digests.TryGetValue(Industry, out digest) ? digest : new Digest();
            }
        }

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

        public void SetDailyTraining(bool enabled, DateTime today)
        {
            if (enabled && !DailyTraining) Anchor = Key(today);
            DailyTraining = enabled;
        }

        // Keep started or checked-off sessions accessible even after opting out
        // or switching fields. An untouched question can follow the new field.
        bool Started(string id, HashSet<string> marked)
        {
            Exercise task;
            return (marked == null ? Completed.Contains(id) || Rewarded.Contains(id) : marked.Contains(id)) ||
                (Exercises.TryGetValue(id, out task) && (task.Reviews.Count > 0 || !String.IsNullOrWhiteSpace(task.Draft)));
        }

        public Exercise ExerciseFor(string id)
        {
            return ExerciseFor(id, null);
        }

        Exercise ExerciseFor(string id, HashSet<string> marked)
        {
            Exercise task;
            return Exercises.TryGetValue(id, out task) &&
                ((task.Industry == Industry && task.Scope == InterviewScope && task.Difficulty == Difficulty)
                || Started(id, marked)) ? task : null;
        }

        // One lookup per range, never retained across changes to checkmarks,
        // rewards or the training schedule.
        HashSet<string> MarkedSessions(int days)
        {
            if (days <= 1 || (Completed.Count == 0 && Rewarded.Count == 0)) return null;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in Completed)
                if (id != null && id.StartsWith("training-", StringComparison.Ordinal)) ids.Add(id);
            foreach (var id in Rewarded)
                if (id != null && id.StartsWith("training-", StringComparison.Ordinal)) ids.Add(id);
            return ids;
        }

        bool IncludeSession(string id, string date, HashSet<string> marked)
        {
            return !Edits.ContainsKey(id) && ((DailyTraining && String.CompareOrdinal(date, Anchor) >= 0)
                || Started(id, marked));
        }

        public List<Appointment> On(DateTime day) { return ForDays(day, 1)[0]; }

        // Scan saved edits once per visible range, including sessions moved into it.
        public List<Appointment>[] ForDays(DateTime first, int count)
        {
            var days = new List<Appointment>[count];
            var byDate = new Dictionary<string, List<Appointment>>(count);
            var marked = MarkedSessions(count);
            for (int i = 0; i < count; i++)
            {
                string date = Key(first.AddDays(i));
                var events = days[i] = new List<Appointment>();
                byDate.Add(date, events);
                string id = "training-" + date;
                if (!IncludeSession(id, date, marked)) continue;
                Exercise task = ExerciseFor(id, marked);
                string title = task != null ? task.Topic : Industry + "面试训练";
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
            var first = new DateTime(year, 1, 1);
            int length = DateTime.IsLeapYear(year) ? 366 : 365;
            var months = new Dictionary<string, int>(length);
            var marked = MarkedSessions(length);
            // Count actual dates directly without allocating or sorting day lists.
            for (int i = 0; i < length; i++)
            {
                var day = first.AddDays(i);
                string date = Key(day);
                int month = day.Month-1;
                months.Add(date, month);
                if (IncludeSession("training-" + date, date, marked)) counts[month]++;
            }
            foreach (var edit in Edits.Values)
            {
                int month;
                if (edit != null && months.TryGetValue(edit.Date, out month)) counts[month]++;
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
            return (item.Date == Key(now) || LinkedTodo(item) != null) && GrantFood(item.Id);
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

        public List<Article> ReadingList()
        {
            if (Industry != Chips) return new List<Article>();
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
        internal static readonly string[] LegacyFolders = { "DailyCATch", "DayDayUP" };
        readonly string directory;
        string FileName { get { return Path.Combine(directory, "planner.json"); } }
        string KeyPath(string endpoint) { return Path.Combine(directory, ModelHost.KeyFile(endpoint)); }
        public bool HasSavedKey(string endpoint) { return File.Exists(KeyPath(endpoint)); }
        public bool HasPlanner { get { return File.Exists(FileName); } }

        internal static LocalStore OpenDefault(string localAppData)
        {
            var current = Path.Combine(localAppData, "DayDayCat");
            if (!Directory.Exists(current))
            {
                // Keep the planner and its encrypted key together. If both older
                // apps ran on this machine, preserve the other profile untouched.
                var previous = LegacyFolders.Select(name => Path.Combine(localAppData, name))
                    .Where(Directory.Exists)
                    .OrderByDescending(path => File.GetLastWriteTimeUtc(Path.Combine(path, "planner.json")))
                    .FirstOrDefault();
                if (previous != null) Directory.Move(previous, current);
            }
            return new LocalStore(current);
        }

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
            Planner data;
            try
            {
                using (var file = File.OpenRead(FileName))
                    data = (Planner)PlannerJson().ReadObject(file);
            }
            catch (SerializationException)
            {
                // Compatibility with inputs accepted by the previous reader.
                var text = File.ReadAllText(FileName);
                if (text.Contains("\"__type\""))
                {
                    // A user-defined industry can be a literal "__type" key.
                    // Escape its first character so it isn't taken as type metadata.
                    text = text.Replace("\"__type\"", "\"\\u005f_type\"");
                    using (var input = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                        data = (Planner)PlannerJson().ReadObject(input);
                }
                else data = Json().Deserialize<Planner>(text);
            }
            if (data == null) throw new InvalidDataException("日程文件为空。");
            if (data.Todos == null) data.Todos = new List<Todo>();
            if (data.Edits == null || data.Exercises == null || data.Digests == null)
                throw new InvalidDataException("日程文件不完整，请检查 planner.json。");
            if (!Planner.Levels.Contains(data.Difficulty)) data.Difficulty = Planner.Levels[0];
            if (ModelHost.Endpoint(data.Endpoint) != data.Endpoint || data.Endpoint == null)
                throw new InvalidDataException("模型接口地址无效。");
            if (!data.HasIndustry)
            {
                var json = Json();
                var fields = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(FileName));
                data.Industry = Planner.Chips;
                object news, edition;
                if (fields.TryGetValue("News", out news) && news != null)
                    data.Digests[Planner.Chips] = new Digest {
                        Date = fields.TryGetValue("Edition", out edition) ? edition as string : "",
                        Stories = json.ConvertToType<List<Article>>(news)
                    };
            }
            return data;
        }

        static DataContractJsonSerializer PlannerJson()
        {
            // Preserve the JSON object representation used by older builds.
            return new DataContractJsonSerializer(typeof(Planner),
                new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
        }

        static void Write(string path, Action<Stream> write)
        {
            string temporary = path + ".tmp";
            using (var file = File.Create(temporary)) write(file);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }

        public void Save(Planner data)
        {
            Write(FileName, file => PlannerJson().WriteObject(file, data));
        }

        public string ReadKey(string endpoint)
        {
            if (!HasSavedKey(endpoint))
            {
                string variable = ModelHost.For(endpoint).Variable;
                return variable == null ? "" : (Environment.GetEnvironmentVariable(variable) ?? "").Trim();
            }
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(KeyPath(endpoint)), null, DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(plain); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        public void SetKey(string endpoint, string value)
        {
            if (String.IsNullOrEmpty(value)) { File.Delete(KeyPath(endpoint)); return; }
            byte[] plain = Encoding.UTF8.GetBytes(value);
            try
            {
                var encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
                Write(KeyPath(endpoint), file => file.Write(encrypted, 0, encrypted.Length));
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }
    }
}
