using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Shape = System.Windows.Shapes;

namespace DayDayCat
{
    public partial class Widget
    {
        static readonly string[] Views = { "日", "周", "月", "年" };
        static readonly string[] Tags = { "课题组", "公司", "运动", "聚会", "面试" };
        static readonly string[] TagColors = { "#8851BC", "#197D76", "#AB611E", "#C04B77", "#246AC3" };
        static readonly string[] TagFills = { "#F4EDFC", "#E5F6F2", "#FFF2DF", "#FCEBF1", "#E9F3FF" };
        const double Hour = 74;
        const double Gutter = 49;
        const int StepMinutes = 30;
        const int Midnight = 24 * 60;
        const string Days = "一二三四五六日";
        Border nowMark;
        ScrollViewer timeline;
        DrawingBrush timeScale;
        readonly Button[] viewTabs = new Button[Views.Length];
        Button previous, next;
        bool selectingTime;
        readonly DispatcherTimer scrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };

        static int WeekIndex(DateTime date) { return ((int)date.DayOfWeek + 6) % 7; }
        static int TagIndex(string tag) { return Math.Max(0, Array.IndexOf(Tags, tag)); }

        void Pick(DateTime date, int nextView = 0)
        {
            selected = date.Date;
            view = nextView;
            DrawCalendar();
        }

        void Navigate(int direction)
        {
            if (view == 0) Pick(selected.AddDays(direction));
            else if (view == 1) Pick(selected.AddDays(direction * 7), 1);
            else Pick(selected.AddMonths(view == 2 ? direction : direction * 12), view);
        }

        void DrawCalendar(int? focus = null, bool keepScroll = false)
        {
            if (Content == null || selectingTime) return;
            double offset = keepScroll && timeline != null && timeline.ExtentHeight > 0 ? timeline.VerticalOffset : -1;
            timeline = null;
            nowMark = null;
            calendar.Children.Clear();
            previous.ToolTip = "上一" + Views[view];
            next.ToolTip = "下一" + Views[view];
            for (int i = 0; i < viewTabs.Length; i++)
            {
                var text = (TextBlock)viewTabs[i].Content;
                text.Foreground = Paint(i == view ? Blue : Muted);
                text.FontWeight = i == view ? FontWeights.SemiBold : FontWeights.Normal;
                viewTabs[i].Background = i == view ? Brushes.White : Brushes.Transparent;
            }
            var monday = selected.AddDays(-WeekIndex(selected));
            number.Text = selected.ToString("dd");
            weekday.Text = "星期" + Days[WeekIndex(selected)];
            dateContext.Text = selected.ToString("yyyy 年 M 月");
            if (view == 1)
            {
                number.Text = monday.ToString("dd");
                weekday.Text = "至 " + monday.AddDays(6).ToString("M 月 d 日");
                dateContext.Text = monday.ToString("yyyy 年 M 月");
            }
            if (view == 2)
            {
                number.Text = selected.ToString("MM");
                weekday.Text = "月";
                dateContext.Text = selected.ToString("yyyy 年");
            }
            if (view == 3)
            {
                number.Text = selected.ToString("yyyy");
                weekday.Text = "年";
                dateContext.Text = "";
            }

            if (view <= 1)
            {
                var week = data.ForDays(monday, 7);
                var strip = new UniformGrid { Rows = 1, Columns = 7, Height = 50, Margin = view == 0 ?
                    new Thickness(14, 0, 14, 4) : new Thickness(16 + Gutter, 0, 20, 4) };
                for (int i = 0; i < 7; i++)
                    strip.Children.Add(DateCell(monday.AddDays(i), week[i], true, false));
                Add(calendar, strip);
                DrawTimeline(monday, week, focus, offset);
            }
            else if (view == 2) Month();
            else Year();
        }

        Grid BuildNavigation()
        {
            var nav = Row(27, 46, 27, -1, 144, 14, 29);
            nav.Margin = new Thickness(12, 0, 18, 0);
            previous = Tool(Back, null, () => Navigate(-1));
            next = Tool(Forward, null, () => Navigate(1));
            Add(nav, previous);
            Add(nav, Clickable(Label("今天", 13, Ink, true), () => Pick(today)), 1);
            Add(nav, next, 2);
            var tabs = new UniformGrid { Rows = 1, Columns = 4 };
            for (int i = 0; i < 4; i++)
            {
                int target = i;
                var tab = Clickable(Label(Views[i], 12.5),
                    () => Pick(selected, target), Views[i] + "视图");
                viewTabs[i] = tab;
                tabs.Children.Add(tab);
            }
            Add(nav, new Border { Background = Paint("#F0F4F9"), CornerRadius = new CornerRadius(10),
                Child = tabs, Padding = new Thickness(3), Height = 31 }, 4);
            var create = Tool(Plus, "新建待办或日程", () => NewTodo(selected), White, 21);
            create.Width = create.Height = 29;
            create.Background = Paint(Blue);
            Add(nav, create, 6);
            return nav;
        }

        Button DateCell(DateTime date, List<Appointment> entries, bool strip, bool faded)
        {
            bool chosen = date == selected;
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (strip)
            {
                var day = Label(Days[WeekIndex(date)].ToString(), 11.5, chosen ? Blue : Muted, chosen);
                day.HorizontalAlignment = HorizontalAlignment.Center;
                content.Children.Add(day);
            }
            var numberText = Label(date.Day.ToString(), strip ? 14 : 13,
                chosen ? White : faded ? "#9DAEBE" : date == today ? Blue : Ink, chosen || strip);
            numberText.HorizontalAlignment = HorizontalAlignment.Center;
            content.Children.Add(new Border { CornerRadius = new CornerRadius(15),
                Width = strip ? 28 : 25, Height = strip ? 28 : 25, Margin = new Thickness(0, strip ? 2 : 0, 0, 0),
                Background = chosen ? Paint(Blue) : date == today ? Paint(Pale) : Brushes.Transparent, Child = numberText });
            var markers = Horizontal();
            markers.Height = 5;
            markers.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var tag in entries.Where(e => !strip || !e.IsTraining).Select(e => e.Tag).Distinct().Take(4))
                markers.Children.Add(new Shape.Ellipse { Width = 4, Height = 4, Margin = new Thickness(1, 0, 1, 0),
                    Fill = Paint(TagColors[TagIndex(tag)]) });
            content.Children.Add(markers);
            return Clickable(content, () => Pick(date), date.ToString("M月d日") + " · " + entries.Count + " 项日程");
        }

        void Month()
        {
            var first = new DateTime(selected.Year, selected.Month, 1);
            int count = DateTime.DaysInMonth(first.Year, first.Month);
            int cells = (WeekIndex(first) + count + 6) / 7 * 7;
            var days = new UniformGrid { Columns = 7, Rows = 1 + cells / 7, Margin = new Thickness(14, 0, 14, 8),
                MinHeight = (1 + cells / 7) * 32 };
            foreach (char c in Days)
            {
                var day = Label(c.ToString(), 12, Muted);
                day.HorizontalAlignment = HorizontalAlignment.Center;
                days.Children.Add(day);
            }
            var start = first.AddDays(-WeekIndex(first));
            var entries = data.ForDays(start, cells);
            for (int i = 0; i < cells; i++)
            {
                var date = start.AddDays(i);
                days.Children.Add(DateCell(date, entries[i], false, date.Month != selected.Month));
            }
            Add(calendar, CalendarScroller(days), 0, 1);
        }

        void Year()
        {
            var months = new UniformGrid { Columns = 3, Rows = 4, Margin = new Thickness(14, 0, 14, 10), MinHeight = 216 };
            var counts = data.MonthCounts(selected.Year);
            for (int i = 1; i <= 12; i++)
            {
                var first = new DateTime(selected.Year, i, 1);
                var stack = new StackPanel();
                bool current = today.Month == i && today.Year == first.Year;
                stack.Children.Add(Label(i + " 月", 14, current ? Blue : Ink, true));
                stack.Children.Add(Label(counts[i - 1] + " 项日程", 11, Muted));
                var month = Clickable(stack, () => Pick(first, 2));
                month.Margin = new Thickness(3);
                month.Background = Paint(current ? Pale : Quiet);
                months.Children.Add(month);
            }
            Add(calendar, CalendarScroller(months), 0, 1);
        }

        static ScrollViewer Scroller(UIElement content)
        {
            return new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, PanningMode = PanningMode.VerticalOnly };
        }

        static ScrollViewer CalendarScroller(UIElement content)
        {
            var viewer = Scroller(content);
            UsePreciseWheel(viewer, Hour / 2);
            return viewer;
        }

        static void UsePreciseWheel(ScrollViewer viewer, double distance)
        {
            // WPF commits scroll offsets during layout. Keep small deltas from the same frame.
            double? pending = null;
            viewer.ScrollChanged += (s, e) => {
                if (e.OriginalSource == viewer) pending = null;
            };
            viewer.PreviewMouseWheel += (s, e) => {
                for (var child = e.OriginalSource as Visual; child != null && child != viewer;
                     child = VisualTreeHelper.GetParent(child) as Visual)
                {
                    var nested = child as ScrollViewer;
                    if (nested != null && nested.ScrollableHeight > 0) return;
                }
                double offset = (pending ?? viewer.VerticalOffset) - distance * e.Delta / Mouse.MouseWheelDeltaForOneLine;
                pending = Math.Max(0, Math.Min(viewer.ScrollableHeight, offset));
                viewer.ScrollToVerticalOffset(pending.Value);
                e.Handled = true;
            };
        }

        // Both timelines share the same immutable ruler and half-hour grid.
        DrawingBrush TimeScale(double width, double height)
        {
            if (timeScale != null) return timeScale;
            var drawing = new DrawingGroup();
            var face = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            using (var context = drawing.Open())
            {
                for (int minute = 0; minute <= Midnight; minute += StepMinutes)
                {
                    bool hour = minute % 60 == 0;
                    double y = minute * Hour / 60;
                    var label = new FormattedText(Planner.Time(minute), CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight, face, 11.5, Paint(hour ? Muted : "#8698AB"), pixelsPerDip);
                    context.DrawText(label, new Point(0, y + 1));
                    context.DrawRectangle(Paint(hour ? Rule : "#EFF3F8"), null, new Rect(Gutter, y + 8, width, 1));
                }
            }
            var bounds = new Rect(0, 0, width + Gutter, height);
            timeScale = new DrawingBrush(drawing) {
                ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds,
                ViewportUnits = BrushMappingMode.Absolute, Viewport = bounds
            };
            timeScale.Freeze();
            return timeScale;
        }

        void DrawTimeline(DateTime monday, List<Appointment>[] week, int? focus, double offset)
        {
            int columns = view == 0 ? 1 : 7;
            int selectedIndex = WeekIndex(selected);
            double available = Width - 24 - 16 - 10 - SystemParameters.VerticalScrollBarWidth - Gutter;
            double width = Math.Floor(available / columns);
            const double height = 24 * Hour + 17;
            var grid = new Canvas { Height = height, Background = TimeScale(available, height), ClipToBounds = true };
            timeline = CalendarScroller(grid);
            timeline.Margin = new Thickness(16, 7, 10, 8);
            timeline.VerticalScrollBarVisibility = ScrollBarVisibility.Visible;
            Add(calendar, timeline, 0, 1);
            int earliest = Midnight;
            for (int i = 0; i < columns; i++)
            {
                int index = columns == 1 ? selectedIndex : i;
                var day = monday.AddDays(index);
                var entries = week[index];
                if (entries.Count > 0) earliest = Math.Min(earliest, entries[0].Start);
                var column = new Canvas { Width = width, Height = grid.Height, Tag = day, Background = Brushes.Transparent,
                    Cursor = Cursors.Cross, ClipToBounds = true };
                At(grid, column, Gutter + width * i, 0);
                if (columns > 1) At(column, new Border { Height = grid.Height, Width = 1, Background = Paint(Rule) }, 0, 0);
                if (day == today)
                {
                    nowMark = new Border { Height = 1, Width = width, Background = Paint("#EE8868"), IsHitTestVisible = false };
                    At(column, nowMark, 0, 0);
                    UpdateLine();
                }
                BindDrag(column, day);
                foreach (var group in Clusters(entries)) PlaceGroup(column, group, width);
            }
            var chosen = week[selectedIndex];
            int minute = focus ?? (chosen.Count > 0 ? chosen[0].Start : earliest == Midnight ? 540 : earliest);
            timeline.ScrollToVerticalOffset(offset >= 0 ? offset : Math.Max(0, minute * Hour / 60 - Hour / 2));
        }

        static void At(Canvas canvas, UIElement control, double left, double top)
        {
            Canvas.SetLeft(control, left);
            Canvas.SetTop(control, top);
            canvas.Children.Add(control);
        }

        void UpdateLine() { Canvas.SetTop(nowMark, DateTime.Now.TimeOfDay.TotalMinutes * Hour / 60 + 8); }

        // Once a cluster ends, appointments can occupy the entire column again.
        static IEnumerable<List<Appointment>> Clusters(List<Appointment> events)
        {
            int end = 0;
            var group = new List<Appointment>();
            foreach (var entry in events)
            {
                if (entry.Start >= end && group.Count > 0)
                {
                    yield return group;
                    group = new List<Appointment>();
                }
                group.Add(entry);
                end = Math.Max(end, entry.End);
            }
            if (group.Count > 0) yield return group;
        }

        void PlaceGroup(Canvas column, List<Appointment> events, double width)
        {
            var ends = new List<int>();
            var lanes = new List<int>();
            foreach (var entry in events)
            {
                int lane = 0;
                while (lane < ends.Count && ends[lane] > entry.Start) lane++;
                if (lane == ends.Count)
                {
                    // Lane count can only grow. As soon as the group needs
                    // a summary, further per-card lane assignments are wasted.
                    if (lane > 0 && width / (lane+1) < 80)
                    {
                        int from = events[0].Start, to = events.Max(e => e.End);
                        var summary = OverlapButton(events, width - 3, Math.Max(10, (to - from) * Hour / 60 - 3));
                        At(column, summary, 1, Math.Min(column.Height - summary.Height, from * Hour / 60 + 9));
                        return;
                    }
                    ends.Add(entry.End);
                }
                else ends[lane] = entry.End;
                lanes.Add(lane);
            }
            double slot = width / ends.Count;
            for (int i = 0; i < events.Count; i++)
            {
                var item = events[i];
                double h = (item.End - item.Start) * Hour / 60;
                var block = EventButton(item, Math.Max(4, slot - 3), Math.Max(10, h - 3));
                At(column, block, lanes[i] * slot + 1, Math.Min(column.Height - block.Height, item.Start * Hour / 60 + 9));
            }
        }

        Button OverlapButton(List<Appointment> entries, double width, double height)
        {
            var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var count = Label(entries.Count + " 项", width < 80 ? 11.5 : 13, Blue, true);
            count.HorizontalAlignment = HorizontalAlignment.Center;
            body.Children.Add(count);
            if (width < 80 && height >= 30)
            {
                var markers = Horizontal();
                markers.HorizontalAlignment = HorizontalAlignment.Center;
                markers.Margin = new Thickness(0, 3, 0, 0);
                foreach (var item in entries.Take(4))
                    markers.Children.Add(new Shape.Ellipse { Width = 5, Height = 5, Margin = new Thickness(1, 0, 1, 0),
                        Fill = Paint(TagColors[TagIndex(item.Tag)]) });
                body.Children.Add(markers);
            }
            else if (width >= 80 && height >= 44)
            {
                var titles = Label(String.Join(" · ", entries.Take(4).Select(e => e.Title)), 12, Ink);
                titles.Margin = new Thickness(10, 3, 10, 0);
                titles.HorizontalAlignment = HorizontalAlignment.Center;
                body.Children.Add(titles);
            }
            string hint = String.Join("\n", entries.Take(5).Select(e =>
                Planner.Time(e.Start) + " – " + Planner.Time(e.End) + "  " + e.Title));
            var card = Clickable(body, () => OverlapList(entries), hint + "\n点击查看全部，拖动新建日程");
            card.Tag = entries;
            card.Background = Paint(Pale);
            card.Width = width;
            card.Height = height;
            card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return card;
        }

        Button AddAtSameTime(Appointment item, string color)
        {
            return Tool(Plus, "在同一时段新建日程",
                () => NewEntry(Planner.Day(item.Date), item.Start, item.End), color, 17);
        }

        Grid EventButton(Appointment item, double width, double height)
        {
            int index = TagIndex(item.Tag);
            string color = TagColors[index];
            string times = Planner.Time(item.Start) + " – " + Planner.Time(item.End);
            var parent = data.LinkedTodo(item);
            string title = (parent == null ? "" : "↗ ") + item.Title;
            if (item.IsTraining && generating.Contains(item.Id)) title = "正在生成面试题…";
            var body = new Grid { ClipToBounds = true };
            bool done = width >= 80 && data.Completed.Contains(item.Id);
            if (width < 80)
            {
                var mini = Label(title, 11, color, true);
                mini.TextWrapping = TextWrapping.Wrap;
                mini.Margin = new Thickness(2, 1, 2, 1);
                body.Children.Add(mini);
            }
            else
            {
                body.Children.Add(new Border { Width = 3, CornerRadius = new CornerRadius(2), Background = Paint(color),
                    Margin = new Thickness(4, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Left });
                var copy = new StackPanel { Margin = new Thickness(width < 128 ? 10 : 15, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
                if (height >= 44)
                {
                    var info = Horizontal();
                    if (width >= 216)
                    {
                        info.Children.Add(Symbol(item.IsTraining ? Cap : Paper, 16, color));
                        info.Children.Add(Label(item.IsTraining ? "面试训练" : item.Tag, 11.8, color, true, 5));
                        info.Children.Add(Label("·", 13, color, false, 7));
                    }
                    info.Children.Add(Label(times, width < 128 ? 11 : 12, color, false, width < 216 ? 0 : 7));
                    info.Margin = new Thickness(0, 0, 0, height > 53 ? 4 : 0);
                    copy.Children.Add(info);
                }
                var name = Label(title, height < 30 ? 11.5 : width < 216 ? 13 : 14.5, Ink, true);
                if (done) name.TextDecorations = TextDecorations.Strikethrough;
                copy.Children.Add(name);
                body.Children.Add(copy);
            }
            var card = Clickable(body, () => { if (item.IsTraining) Practice(item); else Editor(item); },
                title + "\n" + times + " · " + item.Tag + (item.IsTraining ? "\n点击练习，右键编辑日程" : "") +
                "\n上下拖动可新建重叠日程");
            card.Tag = item;
            card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            card.VerticalContentAlignment = VerticalAlignment.Stretch;
            card.Background = Paint(TagFills[index]);
            card.MouseRightButtonUp += (o, e) => { e.Handled = true; Editor(item); };
            var frame = new Grid { Width = width, Height = height, Cursor = Cursors.Arrow };
            frame.Children.Add(card);
            if (width > 128 && height > 24)
            {
                var actions = Horizontal();
                actions.HorizontalAlignment = HorizontalAlignment.Right;
                actions.Margin = new Thickness(0, 0, 5, 0);
                if (width >= 216) actions.Children.Add(AddAtSameTime(item, color));
                if (parent != null && width >= 180)
                    actions.Children.Add(Tool(LinkIcon, "查看关联待办 · " + parent.Title, () => TodoDetails(parent), color, 16));
                if (item.IsTraining && width > 240)
                    actions.Children.Add(Tool(Edit, "编辑面试日程", () => Editor(item), color, 16));
                string circle = "M10 2 A8 8 0 1 1 9.99 2 Z";
                actions.Children.Add(Tool(done ? circle + " M6 10 L9 13 L14 7" : circle, done ? "撤销完成" :
                    parent != null ? "完成时段，奖励一份猫粮" : "标记完成，日程当天可得一份猫粮",
                    () => ToggleDone(item), color, 19));
                body.Margin = new Thickness(0, 0, actions.Children.Count * 27 + 4, 0);
                frame.Children.Add(actions);
            }
            if (height > 20) AddResizeHandle(frame, item);
            return frame;
        }

        static int Slot(double y, bool nearest)
        {
            double index = (y - 8) / Hour * 60 / StepMinutes;
            int minute = (int)(nearest ? Math.Round(index, MidpointRounding.AwayFromZero) : Math.Floor(index)) * StepMinutes;
            return Math.Max(0, Math.Min(Midnight, minute));
        }

        static void Range(double anchorY, double y, out int from, out int to)
        {
            bool dragging = Math.Abs(y - anchorY) >= SystemParameters.MinimumVerticalDragDistance;
            int origin = Slot(anchorY, dragging);
            int current = dragging ? Slot(y, true) : origin;
            from = Math.Min(Midnight - StepMinutes, Math.Min(origin, current));
            to = origin == current ? from + StepMinutes : Math.Max(origin, current);
        }

        void BindDrag(Canvas column, DateTime date)
        {
            Border preview = null;
            double anchorY = 0;
            int previousStart = -1, previousEnd = -1;
            Action update = () => {
                int start, end;
                Range(anchorY, Mouse.GetPosition(column).Y, out start, out end);
                if (start == previousStart && end == previousEnd) return;
                previousStart = start;
                previousEnd = end;
                preview.Height = (end - start) * Hour / 60;
                Canvas.SetTop(preview, start * Hour / 60 + 8);
                ((TextBlock)preview.Child).Text = Planner.Time(start) + (column.Width < 80 ? "\n" : " – ") + Planner.Time(end);
            };
            EventHandler edgeScroll = delegate {
                if (Math.Abs(Mouse.GetPosition(column).Y - anchorY) < SystemParameters.MinimumVerticalDragDistance) return;
                double y = Mouse.GetPosition(timeline).Y;
                if (y < 12) timeline.ScrollToVerticalOffset(timeline.VerticalOffset - 5);
                if (y > timeline.ViewportHeight - 12) timeline.ScrollToVerticalOffset(timeline.VerticalOffset + 5);
                update();
            };
            Func<bool> begin = () => {
                if (selectingTime || !column.CaptureMouse()) return false;
                selectingTime = true;
                if (preview == null)
                    preview = new Border { Background = Paint("#DEDEEDFF"), CornerRadius = new CornerRadius(7),
                        Width = column.Width, BorderBrush = Paint(Blue), BorderThickness = new Thickness(1),
                        IsHitTestVisible = false, Child = Label("", 11.5, Blue, true, 5) };
                column.Children.Add(preview);
                scrollTimer.Tick += edgeScroll;
                scrollTimer.Start();
                update();
                return true;
            };
            // Button captures the press. Leave clicks and action icons alone, but
            // transfer a vertical drag on a card to the same selector as empty time.
            column.PreviewMouseLeftButtonDown += (o, e) => {
                if (!selectingTime) anchorY = e.GetPosition(column).Y;
            };
            column.MouseLeftButtonDown += (o, e) => { e.Handled = begin(); };
            column.PreviewMouseMove += (o, e) => {
                if (selectingTime || e.LeftButton != MouseButtonState.Pressed) return;
                var card = Mouse.Captured as Button;
                if (card == null || !(card.Tag is Appointment || card.Tag is List<Appointment>)) return;
                if (Math.Abs(e.GetPosition(column).Y - anchorY) >= SystemParameters.MinimumVerticalDragDistance)
                    e.Handled = begin();
            };
            column.LostMouseCapture += delegate {
                if (preview == null || preview.Parent != column) return;
                scrollTimer.Stop();
                scrollTimer.Tick -= edgeScroll;
                selectingTime = false;
                column.Children.Remove(preview);
            };
            column.MouseLeftButtonUp += (o, e) => {
                if (!selectingTime || !column.IsMouseCaptured) return;
                int start, end;
                Range(anchorY, e.GetPosition(column).Y, out start, out end);
                column.ReleaseMouseCapture();
                e.Handled = true;
                NewEntry(date, start, end);
            };
        }
    }
}
