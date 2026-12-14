using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DayDayUP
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

        StackPanel OpenPage(string title, string name)
        {
            ClosePage();
            page = name;
            var grid = new Grid { Margin = new Thickness(19, 10, 14, 15) };
            Rows(grid, 46, -1);
            var bar = Row(30, -1, 30);
            bar.Background = Brushes.Transparent;
            bar.MouseLeftButtonDown += Drag;
            Add(bar, Tool(Back, "返回日程", ClosePage));
            Add(bar, Label(title, 17, Ink, true, 7), 1);
            Add(bar, Tool(CloseMark, "关闭", ClosePage), 2);
            Add(grid, bar);
            var content = new StackPanel { Margin = new Thickness(4, 8, 9, 4) };
            reader = Scroller(content);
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
            return picker;
        }

        void Editor(Appointment item, bool isNew = false)
        {
            var main = OpenPage(isNew ? "新建日程" : "编辑日程", "edit");
            Section(main, "标题");
            var title = Field(item.Title, 120);
            main.Children.Add(title);
            Section(main, "日期");
            var day = new DatePicker { SelectedDate = Planner.Day(item.Date), FirstDayOfWeek = DayOfWeek.Monday,
                Height = 35, Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN") };
            main.Children.Add(day);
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
            var notes = Field(item.Notes, 2500, 4);
            main.Children.Add(notes);
            var save = TextButton("保存日程", () => {
                int from = (int)start.SelectedValue;
                int to = (int)end.SelectedValue;
                if (String.IsNullOrWhiteSpace(title.Text) || !day.SelectedDate.HasValue)
                { Notify("请填写标题和日期。"); return; }
                if (to <= from) { Notify("结束时间要晚于开始时间。"); return; }
                DateTime date = day.SelectedDate.Value;
                var change = new Appointment { Id = item.Id, Title = title.Text.Trim(), Date = Planner.Key(date), Tag = tag,
                    Notes = notes.Text.Trim(), Start = from, End = to };
                data.Edits[item.Id] = change;
                Save();
                ClosePage();
                selected = date;
                if (view != 1) view = 0;
                DrawCalendar(from);
                CheckDeadlines();
            }, White, Blue);
            if (isNew) Actions(main, TextButton("取消", ClosePage), save);
            else
            {
                Actions(main, TextButton("删除", () => {
                    if (MessageBox.Show(this, "删除这项日程？", "DayDayUP", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    data.Delete(item);
                    Save();
                    ClosePage();
                    DrawCalendar();
                    CheckDeadlines();
                }, "#B6404F", "#FFF1F3"), TextButton(data.Completed.Contains(item.Id) ? "撤销完成" : "标记完成",
                    () => { ClosePage(); ToggleDone(item); }), save);
            }
            if (isNew) { title.Focus(); Keyboard.Focus(title); }
        }

        void Settings()
        {
            var main = OpenPage("设置", "settings");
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
                var choice = Clickable(card, () => { breed = id; select(); });
                choice.Tag = id;
                choice.Margin = new Thickness(3);
                choice.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                choices.Children.Add(choice);
            }
            select();
            leaving = () => ShowBreed(data.CatBreed);
            main.Children.Add(Paragraph("右键摸摸，中键玩逗猫棒。未完成的日程结束前 " + Planner.ReminderMinutes +
                " 分钟，小猫会敲碗提醒。当天打勾领猫粮，点食碗投喂。", 12, Muted));

            Section(main, "OpenAI");
            var status = store.HasSavedKey ? "密钥已加密保存在当前 Windows 账户。" :
                apiKey.Length > 0 ? "已使用 OPENAI_API_KEY 环境变量。" : "输入密钥以启用联网日报和面试训练。";
            main.Children.Add(Paragraph(keyError ?? status, 12.5, Muted));
            Section(main, apiKey.Length > 0 ? "替换 API Key   ·   留空沿用当前密钥" : "API Key");
            var password = new PasswordBox { MaxLength = 512 };
            main.Children.Add(password);
            Section(main, "模型");
            var model = Field(data.Model, 90);
            main.Children.Add(model);
            var auto = new CheckBox { Content = "每天自动生成日报和当天面试题", IsChecked = data.Auto,
                Foreground = Paint(Ink), Margin = new Thickness(0, 17, 0, 8) };
            main.Children.Add(auto);
            main.Children.Add(Paragraph("组件运行时每天检查一次，错过后在下次启动时生成。日报调用联网搜索，训练会发送题目、作答和近期学习要点。调用使用 OpenAI API 额度。", 12.5, Muted));
            var buttons = new List<Button>();
            if (store.HasSavedKey) buttons.Add(TextButton("移除密钥", () => {
                if (Busy()) return;
                if (MessageBox.Show(this, "移除本机保存的密钥？", "DayDayUP", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                try { store.SetKey(""); apiKey = store.ReadKey(); keyError = null; }
                catch (Exception) { Notify("未能删除密钥，请检查本机配置。"); return; }
                Settings();
                DrawNews();
            }, "#AB4152", "#FFF1F3"));
            buttons.Add(TextButton("保存设置", () => {
                if (Busy()) return;
                string token = password.Password.Trim();
                if (token.Length > 0 && !Regex.IsMatch(token, @"^sk-[A-Za-z0-9_\-]{16,}$"))
                { Notify("请填写完整的 OpenAI API Key。"); return; }
                if (!Regex.IsMatch(model.Text.Trim(), @"^[A-Za-z0-9._:\-]+$"))
                { Notify("请核对模型名称。"); return; }
                try
                {
                    if (token.Length > 0) { store.SetKey(token); apiKey = token; keyError = null; }
                    password.Clear();
                }
                catch (Exception) { Notify("密钥加密保存失败。"); return; }
                data.Model = model.Text.Trim();
                data.Auto = auto.IsChecked == true;
                data.CatBreed = breed;
                if (!Save()) return;
                ClosePage();
                newsError = null;
                DrawNews();
                Daily();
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
            string edition = data.News.Count == 0 ? "离线精选" :
                data.Edition == Planner.Key(today) ? "今日 · 联网检索" : data.Edition + " · 缓存";
            if (apiKey.Length == 0) edition = "设置 OpenAI";
            if (newsError != null) edition = "更新失败 · 查看";
            if (refreshing) edition = "正在联网检索…";
            var info = Clickable(Label(edition, 11.5, newsError == null ? Muted : "#B6404F"), () => {
                if (apiKey.Length == 0) Settings();
                else if (newsError != null) Notify(newsError);
                else if (!refreshing) NewsSources();
            });
            info.Padding = new Thickness(7, 5, 7, 5);
            Add(title, info, 2);
            var refresh = Tool(Reload, "重新联网检索行业日报", RefreshNews, Muted, 17);
            refresh.IsEnabled = !refreshing;
            Add(title, refresh, 3);
            Add(content, title, 0, 1);
            bulletin.Children.Add(content);
            if (newsCollapsed) return;

            var stories = data.News.Count > 0 ? data.News : Planner.ReadingList();
            var list = new StackPanel();
            string[] icons = { Chip, Layers, Graph };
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
            Section(main, "发生了什么", article.Detail);
            Section(main, "架构影响与验证", article.Impact);
            Actions(main, TextButton("阅读原文 ↗", () => {
                try { OpenLink(article.Url); }
                catch (Exception) { Notify("系统未能打开原文链接。"); }
            }, White, Blue));
        }

        void NewsSources()
        {
            var main = OpenPage("日报来源", "sources");
            Section(main, "联网检索", "面向 AI 芯片和存储架构，检索论文、会议、厂商技术资料与开源发布。优先关注近两天的进展，材料较少时扩展到近一周。");
            foreach (var item in data.News)
            {
                Section(main, item.Title);
                main.Children.Add(TextButton(SourceText(item), () => ArticlePage(item)));
            }
            Section(main, "离线精选");
            foreach (var item in Planner.ReadingList())
            {
                var button = TextButton(item.Title, () => ArticlePage(item));
                button.Margin = new Thickness(0, 4, 0, 0);
                main.Children.Add(button);
            }
        }

        OpenAI Service() { return new OpenAI(apiKey, data.Model, lifetime.Token); }

        static string ErrorMessage(Exception error)
        {
            if (error is TaskCanceledException) return "连接超时，稍后可以重试。";
            if (error is HttpRequestException) return "暂时无法连接 OpenAI，请检查网络。";
            if (error is InvalidOperationException && !error.Message.Contains("sk-") && error.Message.Length < 120)
                return error.Message;
            return "接口返回的内容无法使用，请重试。";
        }

        async void RefreshNews()
        {
            if (refreshing) return;
            if (apiKey.Length == 0) { Settings(); return; }
            refreshing = true;
            newsError = null;
            DrawNews();
            var date = today;
            try
            {
                var articles = await Service().Brief(date, data.News.Select(item => item.Title));
                data.News = articles;
                data.Edition = Planner.Key(date);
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
            var main = OpenPage("面试训练", item.Id);
            var when = Row(-1, 0);
            Add(when, Label(item.Date + "    " + Planner.Time(item.Start) + " – " + Planner.Time(item.End), 12.5, Muted));
            Add(when, TextButton("编辑日程", () => Editor(item)), 1);
            main.Children.Add(when);
            string failure;
            if (failures.TryGetValue(item.Id, out failure)) main.Children.Add(Paragraph(failure, 12.5, "#AC4550"));
            if (!String.IsNullOrWhiteSpace(item.Notes)) Section(main, "备注", item.Notes);
            Exercise task;
            if (!data.Exercises.TryGetValue(item.Id, out task))
            {
                main.Children.Add(Headline(item.Title));
                Section(main, "练习安排", "结合之前的面试反馈，生成一道包含定量推导、机制分析和验证方法的架构题。");
                bool busy = generating.Contains(item.Id);
                var generate = TextButton(busy ? "正在生成…" : apiKey.Length == 0 ? "设置 OpenAI" : "生成面试题",
                    () => Generate(item), White, Blue);
                generate.IsEnabled = !busy;
                Actions(main, generate);
                return;
            }
            main.Children.Add(Headline(task.Topic));
            Section(main, "已知条件与实测值", task.Conditions);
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
                if (String.IsNullOrWhiteSpace(task.Draft)) { answer.Focus(); Notify("请先写下你的推导。"); return; }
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
            if (apiKey.Length == 0) { Settings(); return; }
            if (data.Exercises.ContainsKey(item.Id) || !generating.Add(item.Id)) return;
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
            if (apiKey.Length == 0) { Settings(); return; }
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
