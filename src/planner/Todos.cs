using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DayDayCat
{
    public partial class Widget
    {
        readonly StackPanel todoStrip = new StackPanel { Margin = new Thickness(16, 0, 16, 4) };
        bool todosCollapsed;
        bool showingDone;

        void NewTodo(DateTime date, Action back = null)
        {
            int nextSlot = ((int)DateTime.Now.TimeOfDay.TotalMinutes / StepMinutes + 1) * StepMinutes;
            int start = date == today ? Math.Min(Midnight - StepMinutes, nextSlot) : 540;
            Editor(new Appointment { Id = Guid.NewGuid().ToString("N"), Title = "", Notes = "", Tag = Tags[0],
                Date = Planner.Key(date), Start = start, End = start + StepMinutes }, true, new Todo(), back);
        }

        void EditTodo(Todo task, Action back)
        {
            Editor(new Appointment { Title = task.Title, Notes = task.Notes, Tag = task.Tag,
                Date = task.Date, Start = 540, End = 570 }, false, task, back);
        }

        static void TodoOptions(Panel options, DatePicker day, TextBox clock, ComboBox reminder, Todo task)
        {
            var quick = new UniformGrid { Rows = 1, Margin = new Thickness(0, 6, 0, 0) };
            quick.Children.Add(TextButton("今天", () => day.SelectedDate = DateTime.Today));
            quick.Children.Add(TextButton("明天", () => day.SelectedDate = DateTime.Today.AddDays(1)));
            quick.Children.Add(TextButton("本周五", () => day.SelectedDate = DateTime.Today.AddDays(4 - WeekIndex(DateTime.Today))));
            quick.Children.Add(TextButton("下周一", () => day.SelectedDate = DateTime.Today.AddDays(7 - WeekIndex(DateTime.Today))));
            options.Children.Add(quick);
            var fields = Row(-1, 12, -1);
            var left = new StackPanel();
            var right = new StackPanel();
            Section(left, "截止时间 · 可选");
            clock.ToolTip = "24 小时制，如 18:45。留空则当天结束时截止。";
            left.Children.Add(clock);
            Section(right, "猫咪提醒");
            reminder.SelectedValuePath = "Tag";
            foreach (int lead in new[] { -1, 1440, 60, 10, 0 })
                reminder.Items.Add(new ComboBoxItem { Tag = lead, Content = lead == -1 ? "分三次提醒" :
                    lead == 1440 ? "提前 1 天" : lead == 60 ? "提前 1 小时" : lead == 10 ? "提前 10 分钟" : "不提醒" });
            reminder.SelectedValue = task == null ? -1 : task.Reminder;
            right.Children.Add(reminder);
            Add(fields, left);
            Add(fields, right, 2);
            options.Children.Add(fields);
            options.Children.Add(Paragraph("如 18:45，留空则当天结束。默认提前 1 天、1 小时、10 分钟提醒。", 11.5, Muted));
        }

        bool SaveTodo(Todo task, DateTime date, string title, string tag, string notes, string clock, int reminder)
        {
            int? minute = null;
            if (clock.Length > 0)
            {
                DateTime parsed;
                if (!DateTime.TryParseExact(clock.Replace('：', ':'), "H:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out parsed))
                { Notify("请填写 00:00 到 23:59 之间的时间，例如 18:45。"); return false; }
                minute = parsed.Hour * 60 + parsed.Minute;
            }
            if (task == null || task.Id == null)
            {
                task = new Todo { Id = "todo-" + Guid.NewGuid().ToString("N") };
                data.Todos.Add(task);
                todosCollapsed = false;
            }
            if (task.Date != Planner.Key(date) || task.Minute != minute || task.Reminder != reminder)
                task.LastReminder = 0;
            task.Date = Planner.Key(date);
            task.Title = title;
            task.Tag = tag;
            task.Notes = notes;
            task.Minute = minute;
            task.Reminder = reminder;
            CommitTodos();
            int late = data.Sessions(task).Count(a => Planner.PastDeadline(a, task));
            if (late > 0) Notify(late + " 个关联日程超出截止时间，已保留原安排。");
            return true;
        }

        bool CommitTodos()
        {
            bool saved = Save();
            DrawTodos();
            CheckDeadlines();
            return saved;
        }

        void CompleteTodo(Todo task)
        {
            if (!task.Done)
            {
                var future = data.FutureSessions(task, DateTime.Now);
                if (future.Count > 0 && MessageBox.Show(this, "同时取消 " + future.Count +
                    " 个还没开始的关联日程？\n选“否”会保留原安排。", "DayDayCat", MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                {
                    foreach (var session in future) data.Delete(session);
                    DrawCalendar(null, true);
                }
            }
            bool reward = data.ToggleTodo(task);
            UpdateBowl();
            if (!CommitTodos()) return;
            if (reward && kitten != null) Perform(Activity.Pet);
            Notify(reward ? "猫粮 +1  ·  已完成待办" : task.Done ? "已完成 · 这项待办已领过猫粮" : "已撤销完成");
        }

        void DrawTodos()
        {
            todoStrip.Children.Clear();
            var pending = data.OrderedTodos().ToList();
            var header = Row(0, -1, 0, 28);
            header.Height = 32;
            var caption = Horizontal();
            caption.Children.Add(Symbol(todosCollapsed ? Forward : "M5 8 L10 13 L15 8", 15, Muted));
            caption.Children.Add(Label("待办事项  " + pending.Count, 14, Ink, true, 4));
            Add(header, Clickable(caption, () => { todosCollapsed = !todosCollapsed; DrawTodos(); },
                todosCollapsed ? "展开待办" : "收起待办"));
            Add(header, Clickable(Label("查看全部  ›", 12, Blue, true), () => TodoList(false)), 2);
            Add(header, Tool(Plus, "新建待办", () => NewTodo(today), Blue), 3);
            todoStrip.Children.Add(header);
            if (!todosCollapsed)
                foreach (var task in pending.Take(4)) todoStrip.Children.Add(TodoRow(task, false));
            todoStrip.Children.Add(new Border { Background = Paint(Rule), Height = 1 });
        }

        void TodoList(bool done)
        {
            showingDone = done;
            var main = OpenPage("全部待办", "todos");
            var tabs = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 10) };
            int count = data.Todos.Count(t => t.Done);
            tabs.Children.Add(TextButton("未完成 " + (data.Todos.Count - count), () => TodoList(false),
                done ? Muted : Blue, done ? Quiet : Pale));
            tabs.Children.Add(TextButton("已完成 " + count, () => TodoList(true), done ? Blue : Muted, done ? Pale : Quiet));
            tabs.Children.Add(TextButton("＋ 新建", () => NewTodo(today, () => TodoList(false)), White, Blue));
            main.Children.Add(tabs);
            foreach (var task in data.OrderedTodos(done)) main.Children.Add(TodoRow(task, true));
            if (main.Children.Count == 1)
                main.Children.Add(Paragraph(done ? "完成的待办会保留在这里。" : "没有未完成的待办。", 13, Muted));
        }

        Grid TodoRow(Todo task, bool detailed)
        {
            var row = Row(29, -1);
            row.Height = detailed ? 53 : 29;
            string color = TagColors[TagIndex(task.Tag)];
            string circle = "M10 2 A8 8 0 1 1 9.99 2 Z";
            Add(row, Tool(task.Done ? circle + " M6 10 L9 13 L14 7" : circle,
                task.Done ? "撤销完成" : "完成待办", () => {
                    double offset = detailed ? reader.VerticalOffset : 0;
                    CompleteTodo(task);
                    if (detailed) { TodoList(showingDone); reader.ScrollToVerticalOffset(offset); }
                }, task.Done ? Muted : color, 18));
            var content = Row(-1, 0, 0);
            var title = Label(task.Title, 13, task.Done ? Muted : Ink);
            if (task.Done) title.TextDecorations = TextDecorations.Strikethrough;
            Add(content, title);
            var due = Label("", 12, Muted, false, 6);
            Add(content, due, 2);
            Action update = () => SetTodoTime(task, due, DateTime.Now);
            update();
            row.Tag = update;
            var sessions = data.Sessions(task);
            if (detailed)
            {
                Rows(content, 22, 19);
                var info = Label(sessions.Count == 0 ? task.Tag + "  ·  " + TodoStamp(task) :
                    TodoStamp(task) + "    " + Totals(sessions), 11.5, Muted);
                Grid.SetColumnSpan(info, 3);
                Add(content, info, 0, 1);
            }
            else if (sessions.Count > 0)
            {
                var count = sessions.Count(a => data.Completed.Contains(a.Id));
                Add(content, Label(count + "/" + sessions.Count + " 时段", 11, Muted, false, 4), 1);
            }
            var open = Clickable(content, () => {
                Action back = null;
                if (detailed) back = () => TodoList(showingDone);
                TodoDetails(task, back);
            }, task.Title + "\n" + TodoStamp(task) + (sessions.Count > 0 ? "\n" + Totals(sessions) : "") +
                (task.Done ? "" : "\n拖到日或周时间轴安排执行时间"));
            if (!task.Done) BindTodoDrag(open, task);
            open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            Add(row, open, 1);
            return row;
        }

        static string TodoStamp(Todo task)
        {
            return task.Date + (task.Minute.HasValue ? " " + Planner.Time(task.Minute.Value) : " 当天结束");
        }

        void UpdateTodoTimes()
        {
            foreach (FrameworkElement row in todoStrip.Children)
                if (row.Tag is Action) ((Action)row.Tag)();
            if (page == "todos")
                foreach (FrameworkElement row in ((Panel)reader.Content).Children)
                    if (row.Tag is Action) ((Action)row.Tag)();
        }

        static void SetTodoTime(Todo task, TextBlock label, DateTime now)
        {
            if (task.Done) { label.Text = "已完成"; return; }
            var left = task.Deadline() - now;
            var day = Planner.Day(task.Date);
            int days = (day - now.Date).Days;
            string time = task.Minute.HasValue ? " " + Planner.Time(task.Minute.Value) : "";
            label.Foreground = Paint(left.TotalMinutes <= 0 ? "#BC3649" : days == 0 ? "#B45113" :
                days == 1 ? "#946600" : days <= 7 ? Blue : Muted);
            if (left.TotalMinutes <= 0)
                label.Text = left.TotalMinutes > -1 ? "刚刚到期" : "已逾期 " + (left.TotalDays <= -1 ? -left.Days + " 天" :
                    left.TotalHours <= -1 ? (int)-left.TotalHours + " 小时" : (int)-left.TotalMinutes + " 分钟");
            else if (left.TotalMinutes <= 60) label.Text = "剩余 " + Math.Ceiling(left.TotalMinutes) + " 分钟";
            else label.Text = days == 0 ? "今天" + time : days == 1 ? "明天" + time :
                days <= 7 ? "剩余 " + days + " 天" : day.ToString(day.Year == now.Year ? "M 月 d 日" : "yyyy/M/d");
        }
    }
}
