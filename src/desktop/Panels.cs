using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DayDayCat
{
    public partial class Widget
    {
        readonly HashSet<string> generating = new HashSet<string>();
        readonly HashSet<string> grading = new HashSet<string>();
        readonly Dictionary<string, string> failures = new Dictionary<string, string>();
        string keyError;
        string newsError;
        bool refreshing;
        bool newsCollapsed;
        ScrollViewer reader;

        StackPanel OpenPage(string title, string name, Action back = null)
        {
            ClosePage();
            page = name;
            var grid = new Grid { Margin = new Thickness(19, 10, 14, 15) };
            Rows(grid, 46, -1);
            var bar = Row(30, -1, 30);
            bar.Background = Brushes.Transparent;
            bar.MouseLeftButtonDown += Drag;
            Add(bar, Tool(Back, back == null ? "返回日程" : "返回上一页", back ?? ClosePage));
            Add(bar, Label(title, 17, Ink, true, 7), 1);
            Add(bar, Tool(CloseMark, "关闭", ClosePage), 2);
            Add(grid, bar);
            var content = new StackPanel { Margin = new Thickness(4, 8, 9, 4) };
            reader = Scroller(content);
            if (name == "edit" || name == "overlaps" || name == "todos" || name == "details") UsePreciseWheel(reader, 24);
            Add(grid, reader, 0, 1);
            panel = new Border { Child = grid, Background = Brushes.White, CornerRadius = new CornerRadius(20) };
            shell.Children.Add(panel);
            home.Visibility = Visibility.Hidden;
            return content;
        }

        void ClosePage()
        {
            if (panel == null) return;
            if (leaving != null) leaving();
            leaving = null;
            page = "";
            // Move input focus back into the persistent navigation before detaching the editor.
            home.Visibility = Visibility.Visible;
            if (panel.IsKeyboardFocusWithin) viewTabs[view].Focus();
            shell.Children.Remove(panel);
            panel = null;
            reader = null;
            if (nowMark != null) UpdateLine();
        }

        static void Section(Panel parent, string name, string info = null)
        {
            var heading = Label(name, 13, Ink, true);
            heading.Margin = new Thickness(0, 14, 0, 7);
            parent.Children.Add(heading);
            if (!String.IsNullOrWhiteSpace(info)) parent.Children.Add(Paragraph(info, 13, "#405977"));
        }

        static void Actions(Panel parent, params Button[] buttons)
        {
            var row = new UniformGrid { Rows = 1, Columns = buttons.Length, Margin = new Thickness(-3, 17, -3, 6) };
            foreach (var button in buttons)
            {
                button.Margin = new Thickness(3, 0, 3, 0);
                row.Children.Add(button);
            }
            parent.Children.Add(row);
        }

        static TextBox Field(string text, int max, int lines = 1)
        {
            var box = new TextBox { Text = text ?? "", MaxLength = max };
            if (lines > 1)
            {
                box.AcceptsReturn = true;
                box.TextWrapping = TextWrapping.Wrap;
                box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                box.Height = 18 * lines + 20;
                box.VerticalContentAlignment = VerticalAlignment.Top;
            }
            return box;
        }

        static TextBlock Headline(string value)
        {
            var title = Paragraph(value, 18);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0, 6, 0, 6);
            return title;
        }

        void NewEntry(DateTime date, int start, int end)
        {
            Editor(new Appointment { Id = Guid.NewGuid().ToString("N"), Date = Planner.Key(date),
                Start = start, End = end, Title = "", Tag = Tags[0], Notes = "" }, true);
        }

        void OverlapList(List<Appointment> entries)
        {
            var date = Planner.Day(entries[0].Date);
            var main = OpenPage(date.ToString("M 月 d 日") + " · " + entries.Count + " 项日程", "overlaps");
            foreach (var item in entries)
            {
                int tag = TagIndex(item.Tag);
                string color = TagColors[tag];
                var row = Row(-1, 31, 31);
                var text = new StackPanel { Margin = new Thickness(12, 9, 5, 9) };
                text.Children.Add(Label(Planner.Time(item.Start) + " – " + Planner.Time(item.End) + "  ·  " + item.Tag, 12, color));
                var name = Paragraph(item.Title, 14);
                name.FontWeight = FontWeights.SemiBold;
                if (data.Completed.Contains(item.Id)) name.TextDecorations = TextDecorations.Strikethrough;
                text.Children.Add(name);
                var open = Clickable(text, () => { if (item.IsTraining) Practice(item); else Editor(item); });
                open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                Add(row, open);
                Add(row, AddAtSameTime(item, color), 1);
                Add(row, Tool(Edit, "编辑日程", () => Editor(item), color, 16), 2);
                main.Children.Add(new Border { Background = Paint(TagFills[tag]), CornerRadius = new CornerRadius(9),
                    Child = row, Margin = new Thickness(0, 0, 0, 9), Padding = new Thickness(0, 0, 6, 0) });
            }
        }

        ComboBox TimePicker(int minute, bool ending)
        {
            var picker = new ComboBox { Style = (Style)Resources["TimePicker"], SelectedValuePath = "Tag" };
            int first = ending ? StepMinutes : 0;
            var times = Enumerable.Range(0, Midnight / StepMinutes).Select(i => first + i * StepMinutes);
            // Keep the exact timestamp when reopening an appointment from the earlier minute-based editor.
            foreach (int time in times.Union(new[] { minute }).OrderBy(t => t))
                picker.Items.Add(new ComboBoxItem { Content = Planner.Time(time), Tag = time });
            picker.SelectedValue = minute;
            picker.ApplyTemplate();
            var options = (ScrollViewer)picker.Template.FindName("OptionsScroll", picker);
            options.CanContentScroll = false;
            UsePreciseWheel(options, 29);
            return picker;
        }

        void Editor(Appointment item, bool isNew = false, Todo todo = null, Action back = null)
        {
            bool asTodo = todo != null;
            var main = OpenPage(isNew ? "新建事项" : asTodo ? "编辑待办" : "编辑日程", "edit", back);
            var modes = new UniformGrid { Rows = 1 };
            if (isNew) main.Children.Add(modes);
            Section(main, "标题");
            var title = Field(item.Title, 120);
            main.Children.Add(title);
            var dateLabel = Label("日期", 13, Ink, true);
            dateLabel.Margin = new Thickness(0, 14, 0, 7);
            main.Children.Add(dateLabel);
            var day = new DatePicker { SelectedDate = Planner.Day(item.Date), FirstDayOfWeek = DayOfWeek.Monday,
                DisplayDateEnd = DateTime.MaxValue.Date.AddDays(-1), Height = 35, Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN") };
            main.Children.Add(day);
            var options = new StackPanel();
            main.Children.Add(options);
            var clock = Field(todo != null && todo.Minute.HasValue ? Planner.Time(todo.Minute.Value) : "", 5);
            var reminder = new ComboBox { Style = (Style)Resources["TimePicker"] };
            if (isNew || asTodo) TodoOptions(options, day, clock, reminder, todo);
            var time = Row(-1, 12, -1);
            var start = TimePicker(item.Start, false);
            var end = TimePicker(item.End, true);
            int duration = item.End - item.Start;
            Action<int> limitEnd = from => {
                foreach (ComboBoxItem option in end.Items)
                    option.IsEnabled = (int)option.Tag > from;
            };
            limitEnd(item.Start);
            start.SelectionChanged += (sender, change) => {
                int from = (int)((ComboBoxItem)change.AddedItems[0]).Tag;
                limitEnd(from);
                int next = (from + duration + StepMinutes - 1) / StepMinutes * StepMinutes;
                end.SelectedValue = Math.Min(Midnight, next);
            };
            end.SelectionChanged += (sender, change) => {
                duration = (int)((ComboBoxItem)change.AddedItems[0]).Tag - (int)((ComboBoxItem)start.SelectedItem).Tag;
            };
            var first = new StackPanel();
            var last = new StackPanel();
            Section(first, "开始");
            Section(last, "结束");
            first.Children.Add(start);
            last.Children.Add(end);
            Add(time, first);
            Add(time, last, 2);
            main.Children.Add(time);
            var links = new StackPanel();
            main.Children.Add(links);
            var link = !isNew && asTodo ? null : LinkPicker(item, links);
            Section(main, "标签");
            var tagButtons = new UniformGrid { Rows = 1 };
            string tag = item.Tag;
            Action paint = () => {
                for (int i = 0; i < tagButtons.Children.Count; i++)
                {
                    var control = (Button)tagButtons.Children[i];
                    control.Content = Label(Tags[i], 12.5, tag == Tags[i] ? White : TagColors[i], true);
                    control.Background = Paint(tag == Tags[i] ? TagColors[i] : TagFills[i]);
                }
            };
            foreach (var name in Tags)
            {
                var button = Clickable(null, () => { tag = name; paint(); });
                button.Height = 31;
                button.Margin = new Thickness(0, 0, 4, 0);
                tagButtons.Children.Add(button);
            }
            paint();
            main.Children.Add(tagButtons);
            Section(main, "备注");
            var notes = Field(item.Notes, 2500, isNew || asTodo ? 3 : 4);
            main.Children.Add(notes);
            Action exit = back ?? ClosePage;
            var save = TextButton("保存日程", () => {
                if (String.IsNullOrWhiteSpace(title.Text) || !day.SelectedDate.HasValue)
                { Notify("请填写标题和日期。"); return; }
                DateTime date = day.SelectedDate.Value;
                if (asTodo)
                {
                    if (SaveTodo(todo, date, title.Text.Trim(), tag, notes.Text.Trim(), clock.Text.Trim(),
                        (int)reminder.SelectedValue)) exit();
                    return;
                }
                int from = (int)start.SelectedValue;
                int to = (int)end.SelectedValue;
                if (to <= from) { Notify("结束时间要晚于开始时间。"); return; }
                string parentId = link.SelectedValue as string;
                var change = new Appointment { Id = item.Id, Title = title.Text.Trim(), Date = Planner.Key(date), Tag = tag,
                    TodoId = String.IsNullOrEmpty(parentId) ? null : parentId,
                    Notes = notes.Text.Trim(), Start = from, End = to };
                data.Edits[item.Id] = change;
                bool saved = Save();
                ClosePage();
                selected = date;
                if (view != 1) view = 0;
                DrawCalendar(from);
                DrawTodos();
                CheckDeadlines();
                if (saved) WarnDeadline(change);
            }, White, Blue);
            Action<bool> choose = value => {
                asTodo = value;
                time.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
                links.Visibility = time.Visibility;
                options.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                dateLabel.Text = value ? "截止日期" : "日期";
                ((TextBlock)save.Content).Text = value ? "保存待办" : "保存日程";
                for (int i = 0; i < modes.Children.Count; i++)
                {
                    var mode = (Button)modes.Children[i];
                    bool active = (i == 0) == value;
                    mode.Background = Paint(active ? Blue : Quiet);
                    ((TextBlock)mode.Content).Foreground = Paint(active ? White : Muted);
                }
            };
            if (isNew)
            {
                modes.Children.Add(TextButton("待办", () => choose(true)));
                modes.Children.Add(TextButton("日程", () => choose(false)));
                Actions(main, TextButton("取消", exit), save);
            }
            else if (asTodo)
            {
                Actions(main, TextButton("删除", () => {
                    int count = data.Sessions(todo).Count;
                    if (MessageBox.Show(this, "删除这项待办？", "DayDayCat", MessageBoxButton.YesNo,
                        MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    var choice = count == 0 ? MessageBoxResult.No : MessageBox.Show(this,
                        "同时删除 " + count + " 个关联日程（包括已完成的记录）？\n选“否”会保留日程并解除关联。", "DayDayCat",
                        MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.No);
                    if (choice == MessageBoxResult.Cancel) return;
                    data.DeleteTodo(todo, choice == MessageBoxResult.Yes);
                    CommitTodos();
                    DrawCalendar(null, true);
                    ClosePage();
                }, "#B6404F", "#FFF1F3"), TextButton(todo.Done ? "撤销完成" : "标记完成",
                    () => { CompleteTodo(todo); exit(); }), save);
            }
            else
            {
                Actions(main, TextButton("删除", () => {
                    if (MessageBox.Show(this, "删除这项日程？", "DayDayCat", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    data.Delete(item);
                    Save();
                    ClosePage();
                    DrawCalendar();
                    DrawTodos();
                    CheckDeadlines();
                }, "#B6404F", "#FFF1F3"), TextButton(data.Completed.Contains(item.Id) ? "撤销完成" : "标记完成",
                    () => { ClosePage(); ToggleDone(item); }), save);
            }
            choose(asTodo);
            if (isNew) { title.Focus(); Keyboard.Focus(title); }
        }

        const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static string StartupCommand
        {
            get { return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\""; }
        }

        Func<bool> startsAtLogin = ReadStartup;
        Action<bool> setStartup = WriteStartup;

        static bool ReadStartup()
        {
            using (var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunPath))
                return run != null && run.GetValue("DayDayCat") != null;
        }

        static void WriteStartup(bool enabled)
        {
            using (var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunPath))
            {
                if (enabled) run.SetValue("DayDayCat", StartupCommand);
                else run.DeleteValue("DayDayCat", false);
            }
        }

        void Settings() { SettingsTab(0); }

        void SettingsTab(int selectedTab)
        {
            var pageContent = OpenPage("设置", "settings");
            var strip = new UniformGrid { Rows = 1, Columns = 4, Margin = new Thickness(-3,0,-3,12) };
            pageContent.Children.Add(strip);
            var tabs = new[] { "桌面", "日报", "面试", "模型" };
            var sections = tabs.Select(_ => new StackPanel()).ToArray();
            Action<int> show = index => {
                for (int j = 0; j < sections.Length; j++)
                {
                    sections[j].Visibility = j == index ? Visibility.Visible : Visibility.Collapsed;
                    var button = (Button)strip.Children[j];
                    button.Background = Paint(j == index ? Blue : Quiet);
                    ((TextBlock)button.Content).Foreground = Paint(j == index ? White : Muted);
                }
                reader.ScrollToTop();
            };
            for (int i = 0; i < tabs.Length; i++)
            {
                int n = i;
                var button = TextButton(tabs[i], () => show(n));
                button.Margin = new Thickness(3,0,3,0);
                strip.Children.Add(button);
                pageContent.Children.Add(sections[i]);
            }
            var main = sections[0];
            var pets = Row(-1, 0, 0, 0);
            Add(pets, Label("桌面小猫", 15, Ink, true));
            Add(pets, TextButton("玩逗猫棒", PlayWand), 1);
            var ball = TextButton("扑球", PlayBall);
            ball.Margin = new Thickness(6, 0, 0, 0);
            Add(pets, ball, 2);
            var tap = TextButton("试试敲碗", PreviewKnock);
            tap.Margin = new Thickness(6, 0, 0, 0);
            Add(pets, tap, 3);
            main.Children.Add(pets);
            var choices = new UniformGrid { Columns = 3, Margin = new Thickness(-3, 6, -3, 3) };
            main.Children.Add(choices);
            string breed = activeBreed;
            bool breedChosen = false;
            Action select = () => {
                foreach (Button button in choices.Children)
                {
                    bool selectedCat = (string)button.Tag == breed;
                    button.Background = Paint(selectedCat ? Pale : Quiet);
                    ((Border)button.Content).BorderBrush = selectedCat ? Paint(Blue) : Brushes.Transparent;
                }
                ShowBreed(breed);
            };
            foreach (var id in Breeds)
            {
                var content = Horizontal();
                var preview = new Image { Source = Portrait(id), Width = 43, Height = 46 };
                RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
                content.Children.Add(preview);
                var name = Label(BreedName(id), 12, Ink, true);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                content.Children.Add(name);
                var card = new Border { Child = content, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(1, 4, 1, 4) };
                content.HorizontalAlignment = HorizontalAlignment.Center;
                var choice = Clickable(card, () => {
                    if (!CatPacks.TryLoad(id))
                    {
                        Notify("无法读取 " + id + ".catpack，请检查资源包是否完整且与版本匹配。");
                        return;
                    }
                    breedChosen = true;
                    breed = id;
                    select();
                });
                if (!CatPacks.Available(id))
                {
                    choice.IsEnabled = false;
                    choice.ToolTip = "将 " + id + ".catpack 放在程序旁，重新打开设置即可使用。";
                    ToolTipService.SetShowOnDisabled(choice, true);
                }
                choice.Tag = id;
                choice.Margin = new Thickness(3);
                choice.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                choices.Children.Add(choice);
            }
            select();
            leaving = () => ShowBreed(data.CatBreed);
            main.Children.Add(Paragraph("右键摸摸，中键玩逗猫棒。未完成的日程结束前 " + Planner.ReminderMinutes +
                " 分钟，小猫会敲碗提醒。当天打勾领猫粮，点食碗投喂。", 12, Muted));

            var startup = new CheckBox { Content = "登录 Windows 后自动启动 DayDayCat", Foreground = Paint(Ink),
                Margin = new Thickness(0,18,0,4) };
            bool wasEnabled = false;
            try { wasEnabled = startsAtLogin(); startup.IsChecked = wasEnabled; }
            catch (Exception) { startup.IsEnabled = false; startup.ToolTip = "无法读取当前账户的启动设置"; }
            main.Children.Add(startup);

            var feedback = TextButton("给开发者的建议", () => {
                try { OpenLink("https://github.com/yangchen3519/DayDayCat/issues/new?template=feedback.yml"); }
                catch (Exception) { Notify("未能打开 GitHub，请到 DayDayCat 仓库的 Issues 提交建议。"); }
            });
            feedback.Margin = new Thickness(0, 16, 0, 5);
            main.Children.Add(feedback);
            main.Children.Add(Paragraph("在 GitHub 登录并确认提交后，建议会公开。请勿填写密钥、日程或个人信息。", 12, Muted));

            main = sections[1];
            Section(main, "日报方向", "选择默认行业。下方的描述可以进一步指定主题和写法。");
            const string custom = "自定义行业…";
            var industry = new ComboBox { Style = (Style)Resources["TimePicker"] };
            foreach (var name in Planner.Industries) industry.Items.Add(name);
            industry.Items.Add(custom);
            bool preset = Planner.Industries.Contains(data.Industry);
            industry.SelectedItem = preset ? data.Industry : custom;
            main.Children.Add(industry);
            var other = Field(preset ? "" : data.Industry, 40);
            other.Margin = new Thickness(0, 6, 0, 0);
            other.Visibility = preset ? Visibility.Collapsed : Visibility.Visible;
            other.ToolTip = "填写行业或岗位方向，例如建筑设计";
            industry.SelectionChanged += delegate {
                other.Visibility = (string)industry.SelectedItem == custom ? Visibility.Visible : Visibility.Collapsed;
                if (other.IsVisible) other.Focus();
            };
            main.Children.Add(other);
            Section(main, "你想收到怎样的日报？",
                "例如：只看国内 AI 芯片和算力政策。每天选 3 条，先写结论，再用一段话解释对研发团队的影响，不要融资新闻。");
            var brief = Field(data.BriefRequest,1200,6);
            main.Children.Add(brief);
            main.Children.Add(Paragraph("留空时按行业生成。修改后保存，开启自动生成时会更新本期。也可在日程页点击刷新。",12,Muted));
            main.Children.Add(TextButton("查看模型与联网能力", () => show(3)));

            main = sections[2];
            var training = new CheckBox { Content = "每天安排面试训练   07:30 – 08:30", IsChecked = data.DailyTraining,
                Foreground = Paint(Ink), Margin = new Thickness(0, 14, 0, 4) };
            main.Children.Add(training);
            Section(main, "面试范围", "可以指定岗位、题型、知识点和排除项。留空时沿用日报的默认行业。");
            var scope = Field(data.InterviewScope,600,5);
            main.Children.Add(scope);
            main.Children.Add(Paragraph("例如：后端开发，重点练习分布式事务与缓存一致性。用系统设计题，暂时不考算法。",12,Muted));
            Section(main,"难度");
            var level = new ComboBox { Style = (Style)Resources["TimePicker"], ItemsSource = Planner.Levels,
                SelectedItem = data.Difficulty };
            main.Children.Add(level);
            main.Children.Add(Paragraph("模型会按范围出题、点评和追问。调整范围后，已开始作答的练习和草稿会保留原题。",12,Muted));

            main = sections[3];
            Section(main, "模型厂商");
            var host = new ComboBox { Style = (Style)Resources["TimePicker"], ItemsSource = ModelHost.Choices,
                SelectedItem = ModelHost.For(data.Endpoint) };
            main.Children.Add(host);
            Section(main,"API 地址");
            var address = Field(data.Endpoint, 400);
            main.Children.Add(address);
            var capability = Paragraph("",12,Muted);
            main.Children.Add(capability);
            Section(main,"模型 ID");
            var model = Field(data.Model,160);
            main.Children.Add(model);
            Section(main,"API Key");
            var password = new PasswordBox { MaxLength = 4096 };
            main.Children.Add(password);
            var status = Paragraph("",12,Muted);
            main.Children.Add(status);
            var remove = TextButton("移除已存密钥", () => {
                string endpoint = ModelHost.Endpoint(address.Text);
                if (endpoint == null || Busy()) return;
                if (MessageBox.Show(this,"移除 " + new Uri(endpoint).Host + " 的本机密钥？","DayDayCat",
                    MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                try
                {
                    store.SetKey(endpoint,"");
                    if (endpoint == data.Endpoint) { apiKey = store.ReadKey(endpoint); keyError = null; }
                    password.Clear();
                    status.Text = "已移除此地址的本机密钥。";
                    DrawNews();
                }
                catch (Exception) { Notify("未能移除密钥，请检查本机配置。"); }
            }, "#AB4152", "#FFF1F3");
            main.Children.Add(remove);
            Action describe = () => {
                var endpoint = ModelHost.Endpoint(address.Text);
                bool valid = endpoint != null;
                bool saved = valid && store.HasSavedKey(endpoint);
                var provider = valid ? ModelHost.For(endpoint) : null;
                bool env = valid && provider.Variable != null && !String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(provider.Variable));
                remove.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
                status.Text = saved ? "已加密保存。留空沿用此地址的密钥。" :
                    env ? "将使用 " + provider.Variable + "。" : "不同接口的密钥分开保存，不会跨地址复用。";
                if (endpoint == data.Endpoint && keyError != null) status.Text = keyError;
                capability.Text = !valid ? "请填入 HTTPS 接口地址，百炼请替换工作空间 ID。支持本机 HTTP 地址。" :
                    endpoint.EndsWith("/responses") ? "Responses · 日报需要模型支持联网检索与结构化输出。" :
                    "Chat Completions · 生成非实时的模型专题，不提供未经核实的新闻链接。";
            };
            host.SelectionChanged += delegate {
                var choice = (ModelHost)host.SelectedItem;
                password.Clear();
                address.Text = choice.Address;
                model.Text = choice.Model;
                describe();
            };
            address.TextChanged += delegate { password.Clear(); describe(); };
            describe();
            var auto = new CheckBox { Content = "自动生成日报和已安排的训练题", IsChecked = data.Auto,
                Foreground = Paint(Ink), Margin = new Thickness(0, 15, 0, 7) };
            main.Children.Add(auto);
            main.Children.Add(Paragraph("模型会收到你填写的日报需求、面试范围、相关作答和近期学习要点。调用可能产生费用。请只填写可信的接口。",12,Muted));
            show(selectedTab);
            var buttons = new List<Button>();
            buttons.Add(TextButton("保存设置", () => {
                string token = password.Password.Trim();
                string field = (string)industry.SelectedItem == custom ? other.Text.Trim() : (string)industry.SelectedItem;
                if (String.IsNullOrWhiteSpace(field))
                { show(1); other.Focus(); Notify("请填写自定义行业。"); return; }
                string endpoint = ModelHost.Endpoint(address.Text);
                if (endpoint == null || String.IsNullOrWhiteSpace(model.Text) || model.Text.Any(Char.IsControl))
                { show(3); Notify("请核对接口地址和模型 ID。"); return; }
                if (token.Any(ch => ch < 33 || ch > 126))
                { show(3); Notify("密钥包含空格或不可用的字符。"); return; }
                bool update = field != data.Industry || token.Length > 0 || model.Text.Trim() != data.Model ||
                    endpoint != data.Endpoint || brief.Text.Trim() != data.BriefRequest ||
                    scope.Text.Trim() != data.InterviewScope || (string)level.SelectedItem != data.Difficulty ||
                    training.IsChecked != data.DailyTraining || auto.IsChecked != data.Auto;
                if (update && Busy()) return;
                if (startup.IsEnabled && startup.IsChecked != wasEnabled)
                {
                    try { setStartup(startup.IsChecked == true); wasEnabled = startup.IsChecked == true; }
                    catch (Exception) { show(0); Notify("无法更改当前账户的启动项。"); return; }
                }
                if (endpoint != data.Endpoint || token.Length > 0)
                {
                    try
                    {
                        if (token.Length > 0) store.SetKey(endpoint, token);
                        apiKey = store.ReadKey(endpoint);
                        password.Clear();
                        keyError = null;
                    }
                    catch (Exception) { show(3); Notify("无法读取或保存密钥，请检查本机配置。"); return; }
                }
                data.Endpoint = endpoint;
                data.BriefRequest = brief.Text.Trim();
                data.InterviewScope = scope.Text.Trim();
                data.Difficulty = (string)level.SelectedItem;
                data.Model = model.Text.Trim();
                data.Auto = auto.IsChecked == true;
                if (breedChosen) data.CatBreed = breed;
                data.SetDailyTraining(training.IsChecked == true, today);
                if (update) failures.Clear();
                data.Industry = field;
                if (!Save()) return;
                ClosePage();
                if (update)
                {
                    newsError = null;
                    DrawCalendar();
                    DrawNews();
                    CheckDeadlines();
                    Daily();
                }
            }, White, Blue));
            // Keep Save in reach while the settings scroll on short displays.
            var layout = (Grid)panel.Child;
            Rows(layout, 0);
            var footer = new StackPanel { Margin = new Thickness(4, -6, 9, 0) };
            Actions(footer, buttons.ToArray());
            Add(layout, footer, 0, 2);
        }

        bool Busy()
        {
            if (!refreshing && generating.Count == 0 && grading.Count == 0) return false;
            Notify("请求进行中，请在返回结果后更改接口设置。");
            return true;
        }

        void DrawNews()
        {
            if (Content == null) return;
            bulletin.Children.Clear();
            const int storyHeight = 58;
            var content = new Grid { Margin = new Thickness(18, 0, 10, 8) };
            Rows(content, 1, 40, 0);
            Add(content, new Border { Height = 1, Background = Paint(Rule) });
            var title = Row(21, -1, 0, 30);
            title.Margin = new Thickness(0, 0, 8, 0);
            Add(title, Symbol(Paper, 18, Blue));
            var caption = Horizontal();
            caption.Children.Add(Label("行业日报", 14.5, Ink, true, 5));
            caption.Children.Add(Symbol(newsCollapsed ? Forward : "M5 8 L10 13 L15 8", 15, Muted));
            var fold = Clickable(caption, () => { newsCollapsed = !newsCollapsed; DrawNews(); },
                newsCollapsed ? "展开日报" : "收起日报，放大日程区");
            fold.HorizontalAlignment = HorizontalAlignment.Left;
            Add(title, fold, 1);
            var digest = data.CurrentDigest;
            var stories = digest.Stories.Count > 0 ? digest.Stories : data.ReadingList();
            bool live = data.Endpoint.EndsWith("/responses");
            string edition = digest.Stories.Count == 0 ? (stories.Count > 0 ? "离线精选" : "日报来源") :
                !data.DigestMatches ? "上次日报" : digest.Date == Planner.Key(today) ?
                (live ? "今日 · 联网" : "模型专题") : digest.Date + " · 缓存";
            if (apiKey.Length == 0) edition = "设置模型";
            if (newsError != null) edition = "更新失败 · 查看";
            if (refreshing) edition = "正在生成…";
            var field = Clickable(Label(data.Industry, 11.5, Blue, true), () => SettingsTab(1), "定制日报 · " + data.Industry);
            field.HorizontalAlignment = HorizontalAlignment.Right;
            field.VerticalAlignment = VerticalAlignment.Center;
            field.Padding = new Thickness(6, 4, 6, 4);
            field.Background = Paint(Pale);
            field.MaxWidth = 90;
            Add(title, field, 1);
            var info = Clickable(Label(edition, 11.5, newsError == null ? Muted : "#B6404F"), () => {
                if (apiKey.Length == 0) SettingsTab(3);
                else if (newsError != null) Notify(newsError);
                else if (!refreshing) NewsSources();
            });
            info.Padding = new Thickness(7, 5, 7, 5);
            Add(title, info, 2);
            var refresh = Tool(Reload, "按当前描述重新生成日报", RefreshNews, Muted, 17);
            refresh.IsEnabled = !refreshing;
            Add(title, refresh, 3);
            Add(content, title, 0, 1);
            bulletin.Children.Add(content);
            if (newsCollapsed) return;

            if (stories.Count == 0)
            {
                string hint = refreshing ? "模型正在撰写日报…" :
                    apiKey.Length == 0 ? "设置模型 后，可在这里阅读行业日报。" : "暂无本行业日报，点击刷新获取近期动态。";
                var empty = TextButton(hint, apiKey.Length == 0 ? (Action)(() => SettingsTab(3)) : RefreshNews, Muted);
                empty.IsEnabled = !refreshing;
                empty.Height = 44;
                Add(content, empty, 0, 2);
                return;
            }
            var list = new StackPanel();
            string[] icons = { data.Industry == Planner.Chips ? Chip : Paper, Layers, Graph };
            string[] colors = { "#307ACB", "#247E77", "#A96727" };
            string[] fills = { "#E9F3FF", "#E4F5F0", "#FFF2E3" };
            for (int i = 0; i < stories.Count; i++)
            {
                var article = stories[i];
                var line = Row(34, -1, 16);
                line.Height = storyHeight;
                line.Margin = new Thickness(0, 0, 8, 0);
                var icon = new Border { Width = 33, Height = 33, CornerRadius = new CornerRadius(10), Background = Paint(fills[i % fills.Length]),
                    Child = Symbol(icons[i % icons.Length], 18, colors[i % colors.Length]) };
                Add(line, icon);
                var words = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                words.Children.Add(Label(article.Title, 13.5, Ink, true));
                var summary = Label(article.Summary, 12, Muted);
                summary.Margin = new Thickness(0, 4, 0, 0);
                words.Children.Add(summary);
                Add(line, words, 1);
                Add(line, Symbol(Forward, 14, "#8198AE"), 2);
                if (i > 0)
                    Add(line, new Border { Height = 1, Background = Paint("#EFF3F8"),
                        VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 0, 0, 0) }, 1);
                var open = Clickable(line, () => ArticlePage(article), article.Title + " · " + SourceText(article));
                open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                list.Children.Add(open);
            }
            if (stories.Count <= 2) Add(content, list, 0, 2);
            else
            {
                var scroller = Scroller(list);
                scroller.MaxHeight = 2 * storyHeight;
                Add(content, scroller, 0, 2);
            }
        }

        static string SourceText(Article article)
        {
            if (String.IsNullOrWhiteSpace(article.Url)) return "模型专题 · 未联网   ·   " + article.Date;
            return new Uri(article.Url).Host.Replace("www.", "") + "   ·   " + article.Date;
        }

        static void OpenLink(string address)
        {
            Uri uri;
            if (Uri.TryCreate(address, UriKind.Absolute, out uri) && uri.Scheme == "https" && uri.UserInfo == "")
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }

        void ArticlePage(Article article)
        {
            var main = OpenPage("行业日报", "article");
            main.Children.Add(Label(SourceText(article), 12, Muted));
            main.Children.Add(Headline(article.Title));
            main.Children.Add(Paragraph(article.Summary, 13.5, Blue));
            main.Children.Add(Paragraph(article.Detail, 14));
            if (!String.IsNullOrWhiteSpace(article.Impact)) Section(main, "影响与建议", article.Impact);
            if (String.IsNullOrWhiteSpace(article.Url)) return;
            Actions(main, TextButton("阅读原文 ↗", () => {
                try { OpenLink(article.Url); }
                catch (Exception) { Notify("系统未能打开原文链接。"); }
            }, White, Blue));
        }

        void NewsSources()
        {
            var main = OpenPage("日报来源", "sources");
            main.Children.Add(TextButton("定制我的日报", () => SettingsTab(1)));
            var digest = data.CurrentDigest;
            Section(main, data.Industry, digest.Stories.Any(a => String.IsNullOrWhiteSpace(a.Url)) ?
                "模型生成的非实时知识专题，未联网核实。" : "联网日报只展示带有检索来源和发布日期的条目。");
            if (!String.IsNullOrWhiteSpace(digest.Request)) Section(main, "本期要求", digest.Request);
            foreach (var item in data.CurrentDigest.Stories)
            {
                Section(main, item.Title);
                main.Children.Add(TextButton(SourceText(item), () => ArticlePage(item)));
            }
            var offline = data.ReadingList();
            if (offline.Count > 0) Section(main, "离线精选");
            foreach (var item in offline)
            {
                var button = TextButton(item.Title, () => ArticlePage(item));
                button.Margin = new Thickness(0, 4, 0, 0);
                main.Children.Add(button);
            }
        }

        ModelClient Service() { return new ModelClient(apiKey, data.Model, lifetime.Token, data.Endpoint); }

        static string ErrorMessage(Exception error)
        {
            if (error is TaskCanceledException) return "连接超时，稍后可以重试。";
            if (error is HttpRequestException) return "暂时无法连接模型接口，请检查网络。";
            if (error is InvalidOperationException && !error.Message.Contains("sk-") && error.Message.Length < 120)
                return error.Message;
            return "接口返回的内容无法使用，请重试。";
        }

        async void RefreshNews()
        {
            if (refreshing) return;
            if (apiKey.Length == 0) { SettingsTab(3); return; }
            refreshing = true;
            newsError = null;
            DrawNews();
            var date = today;
            try
            {
                string field = data.Industry;
                var recent = data.DigestMatches ? data.CurrentDigest.Stories.Select(item => item.Title) : new string[0];
                var articles = await Service().Brief(date, field, recent, data.BriefRequest);
                data.Digests[field] = new Digest { Stories = articles, Date = Planner.Key(date),
                    Request = data.BriefRequest, Generator = data.Generator };
                Save();
            }
            catch (Exception error) { newsError = ErrorMessage(error); Notify(newsError); }
            finally
            {
                refreshing = false;
                DrawNews();
                if (date != today && data.Auto && !lifetime.IsCancellationRequested) RefreshNews();
            }
        }

        void Practice(Appointment item)
        {
            Exercise task = data.ExerciseFor(item.Id);
            var main = OpenPage("面试训练 · " + (task == null ? data.Industry : task.Industry), item.Id);
            var when = Row(-1, 0);
            Add(when, Label(item.Date + "    " + Planner.Time(item.Start) + " – " + Planner.Time(item.End), 12.5, Muted));
            Add(when, TextButton("编辑日程", () => Editor(item)), 1);
            main.Children.Add(when);
            string failure;
            if (failures.TryGetValue(item.Id, out failure)) main.Children.Add(Paragraph(failure, 12.5, "#AC4550"));
            if (!String.IsNullOrWhiteSpace(item.Notes)) Section(main, "备注", item.Notes);
            string scope = task == null ? data.InterviewScope : task.Scope;
            string difficulty = task == null ? data.Difficulty : task.Difficulty;
            Section(main, "面试范围 · " + difficulty, String.IsNullOrWhiteSpace(scope) ?
                (task == null ? data.Industry : task.Industry) : scope);
            if (task == null)
            {
                main.Children.Add(Headline(item.Title));
                Section(main, "练习安排", "结合所选行业和之前的面试反馈，按本次时长生成一道面试题。");
                bool busy = generating.Contains(item.Id);
                var generate = TextButton(busy ? "正在生成…" : apiKey.Length == 0 ? "设置模型" : "生成面试题",
                    () => Generate(item), White, Blue);
                generate.IsEnabled = !busy;
                Actions(main, TextButton("调整范围", () => SettingsTab(2)), generate);
                return;
            }
            main.Children.Add(Headline(task.Topic));
            Section(main, "背景与已知条件", task.Conditions);
            Section(main, "请独立作答", task.Question);
            Section(main, "练习步骤", task.Plan);
            foreach (var turn in task.Reviews)
            {
                Section(main, "你的回答", turn.Answer);
                Section(main, "面试反馈", turn.Feedback);
                Section(main, "下一次练习重点", turn.Focus);
                Section(main, "追问", turn.FollowUp);
            }
            Section(main, task.Reviews.Count > 0 ? "回答追问" : "你的回答");
            string initialDraft = task.Draft;
            var answer = Field(initialDraft, 5000, 5);
            answer.TextChanged += delegate { task.Draft = answer.Text; };
            main.Children.Add(answer);
            leaving = delegate { if (task.Draft != initialDraft) Save(); };
            bool pending = grading.Contains(item.Id);
            answer.IsReadOnly = pending;
            var submit = TextButton(pending ? "正在批改…" : "提交并获取反馈", () => {
                if (String.IsNullOrWhiteSpace(task.Draft)) { answer.Focus(); Notify("请先写下你的回答。"); return; }
                Submit(item, task);
            }, White, Blue);
            submit.IsEnabled = !pending;
            Actions(main, TextButton(data.Completed.Contains(item.Id) ? "撤销完成" : "标记完成", () => {
                ClosePage();
                ToggleDone(item);
            }), submit);
            if (task.Reviews.Count > 0 || pending || failure != null)
                reader.Dispatcher.BeginInvoke(new Action(reader.ScrollToEnd), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        async void Generate(Appointment item)
        {
            if (apiKey.Length == 0) { SettingsTab(3); return; }
            if (data.ExerciseFor(item.Id) != null || !generating.Add(item.Id)) return;
            failures.Remove(item.Id);
            if (page == item.Id) Practice(item);
            DrawCalendar(null, true);
            try
            {
                var question = await Service().Question(item, data);
                data.Exercises[item.Id] = question;
                Save();
            }
            catch (Exception error) { failures[item.Id] = ErrorMessage(error); Notify(failures[item.Id]); }
            finally
            {
                generating.Remove(item.Id);
                DrawCalendar(null, true);
                if (page == item.Id) Practice(item);
            }
        }

        async void Submit(Appointment item, Exercise task)
        {
            if (apiKey.Length == 0) { SettingsTab(3); return; }
            if (!grading.Add(item.Id)) return;
            failures.Remove(item.Id);
            Save();
            Practice(item);
            try
            {
                var review = await Service().Assess(task, task.Draft.Trim());
                task.Reviews.Add(review);
                task.Draft = "";
                Save();
            }
            catch (Exception error) { failures[item.Id] = ErrorMessage(error); }
            finally
            {
                grading.Remove(item.Id);
                if (page == item.Id) Practice(item);
            }
        }
    }
}
