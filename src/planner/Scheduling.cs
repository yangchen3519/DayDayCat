using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DayDayCat
{
    public partial class Widget
    {
        const string LinkIcon = "M8 12 L12 8 M7 8 L5 8 Q1 9 2 14 Q3 19 8 18 L12 14 M8 6 L12 2 Q18 0 18 7 L15 10";
        static string Duration(int minutes)
        {
            if (minutes % 60 == 0) return minutes / 60 + " 小时";
            return (minutes >= 60 ? minutes / 60 + " 小时 " : "") + minutes % 60 + " 分钟";
        }

        string Totals(List<Appointment> sessions)
        {
            int all = sessions.Sum(a => a.End - a.Start);
            int done = sessions.Where(a => data.Completed.Contains(a.Id)).Sum(a => a.End - a.Start);
            return "已安排 " + Duration(all) + "    ·    已完成 " + Duration(done);
        }

        void TodoDetails(Todo task, Action back = null)
        {
            var main = OpenPage("待办详情", "details", back);
            var sessions = data.Sessions(task);
            main.Children.Add(Headline(task.Title));
            main.Children.Add(Paragraph(task.Tag + "   ·   " + TodoStamp(task) + " 截止", 13, TagColors[TagIndex(task.Tag)]));
            if (!String.IsNullOrWhiteSpace(task.Notes)) main.Children.Add(Paragraph(task.Notes, 13, Muted));
            Action refresh = () => TodoDetails(task, back);
            Actions(main, TextButton("编辑待办", () => EditTodo(task, refresh)),
                TextButton(task.Done ? "撤销完成" : "标记完成", () => { CompleteTodo(task); refresh(); }, White, Blue));
            var heading = Row(-1, 0);
            heading.Margin = new Thickness(0, 20, 0, 8);
            Add(heading, Label("执行安排", 15, Ink, true));
            if (!task.Done) Add(heading, TextButton("＋ 安排时间", () => {
                var date = selected < today ? today : selected;
                int start = date == today ? Math.Min(Midnight - StepMinutes,
                    (int)Math.Ceiling(DateTime.Now.TimeOfDay.TotalMinutes / StepMinutes) * StepMinutes) : 540;
                Editor(Session(task, date, start), true, null, refresh);
            }), 1);
            main.Children.Add(heading);
            main.Children.Add(new Border { Child = Label(Totals(sessions), 13, Blue, true), Background = Paint(Pale),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10) });
            if (sessions.Count == 0)
                main.Children.Add(Paragraph("还没有安排时间。可将待办标题拖到日视图或周视图的时间轴上。", 13, Muted));
            foreach (var item in sessions)
            {
                var row = Row(29, -1, 30);
                row.Margin = new Thickness(0, 9, 0, 0);
                bool done = data.Completed.Contains(item.Id);
                Add(row, Tool("M10 2 A8 8 0 1 1 9.99 2 Z" + (done ? " M6 10 L9 13 L14 7" : ""),
                    done ? "撤销时段完成" : "完成时段", () => { ToggleDone(item); refresh(); }, Blue));
                bool late = Planner.PastDeadline(item, task);
                var text = new StackPanel();
                text.Children.Add(Label(item.Date + "   " + Planner.Time(item.Start) + " – " + Planner.Time(item.End) +
                    (late ? "  超出截止时间" : ""), 12, late ? "#B6404F" : Muted));
                var name = Label(item.Title, 13, done ? Muted : Ink, true);
                if (done) name.TextDecorations = TextDecorations.Strikethrough;
                text.Children.Add(name);
                var jump = Clickable(text, () => {
                    ClosePage();
                    selected = Planner.Day(item.Date);
                    view = 0;
                    DrawCalendar(item.Start);
                }, "定位到日程");
                jump.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                Add(row, jump, 1);
                Add(row, Tool(Edit, "编辑执行安排", () => Editor(item, false, null, refresh)), 2);
                main.Children.Add(row);
            }
        }

        static Appointment Session(Todo task, DateTime day, int start)
        {
            return new Appointment { Id = Guid.NewGuid().ToString("N"), TodoId = task.Id, Date = Planner.Key(day),
                Title = task.Title, Tag = task.Tag, Notes = "", Start = start, End = Math.Min(Midnight, start + 60) };
        }

        ComboBox LinkPicker(Appointment item, Panel container)
        {
            var picker = new ComboBox { Style = (Style)Resources["TimePicker"], SelectedValuePath = "Tag" };
            picker.Items.Add(new ComboBoxItem { Content = "不关联待办", Tag = "" });
            foreach (var task in data.OrderedTodos().Concat(data.OrderedTodos(true)))
            {
                var title = (task.Done ? "已完成 · " : "") + task.Title + "  ·  " + task.Date;
                picker.Items.Add(new ComboBoxItem { Content = title, Tag = task.Id, MaxWidth = 325, ToolTip = title });
            }
            picker.SelectedIndex = 0;
            var parent = data.LinkedTodo(item);
            if (parent != null) picker.SelectedValue = parent.Id;
            if (data.Todos.Count > 0)
            {
                Section(container, "关联待办");
                var row = Row(-1, 0);
                Add(row, picker);
                if (parent != null)
                {
                    var jump = Tool(LinkIcon, "查看关联待办", () => TodoDetails(parent), Blue);
                    picker.SelectionChanged += delegate { jump.IsEnabled = parent.Id == picker.SelectedValue as string; };
                    Add(row, jump, 1);
                }
                container.Children.Add(row);
            }
            return picker;
        }

        void WarnDeadline(Appointment item)
        {
            if (Planner.PastDeadline(item, data.LinkedTodo(item))) Notify("已保存，安排的结束时间超出了待办截止时间。");
        }

        void BindTodoDrag(Button title, Todo task)
        {
            Point origin = new Point();
            title.PreviewMouseLeftButtonDown += (s, e) => origin = e.GetPosition(this);
            title.PreviewMouseMove += (s, e) => {
                if (!title.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var delta = e.GetPosition(this) - origin;
                if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                if (timeline == null) { title.ReleaseMouseCapture(); Notify("请切换到日视图或周视图再拖入待办。"); return; }
                StartScheduleDrag(task, null);
                e.Handled = true;
            };
        }

        void AddResizeHandle(Grid frame, Appointment item)
        {
            var grip = new Border { Height = 7, VerticalAlignment = VerticalAlignment.Bottom,
                Cursor = Cursors.SizeNS, Background = Brushes.Transparent, ToolTip = "上下拖动调整结束时间",
                Child = new Border { Width = Math.Min(24, frame.Width / 2), Height = 2,
                    CornerRadius = new CornerRadius(1), Background = Paint(TagColors[TagIndex(item.Tag)]), Opacity = .5 } };
            grip.MouseLeftButtonDown += (s, e) => { e.Handled = true; StartScheduleDrag(null, item); };
            frame.Children.Add(grip);
        }

        // Positions are in the scrollable canvas, including the time ruler and top margin.
        static Appointment DropTarget(Canvas grid, Point point, Todo task, Appointment resize, Border ghost = null)
        {
            foreach (var column in grid.Children.OfType<Canvas>())
            {
                if (resize == null && (point.X < Canvas.GetLeft(column) || point.X >= Canvas.GetLeft(column) + column.Width)) continue;
                var day = (DateTime)column.Tag;
                Appointment target;
                if (resize == null) target = Session(task, day, Math.Min(Midnight - StepMinutes, Slot(point.Y, true)));
                else
                {
                    if (Planner.Key(day) != resize.Date) continue;
                    int end = Math.Min(Midnight, Math.Max(resize.Start + StepMinutes, Slot(point.Y, true)));
                    target = new Appointment { Id = resize.Id, Date = resize.Date, Start = resize.Start, End = end,
                        Title = resize.Title, Notes = resize.Notes, Tag = resize.Tag, TodoId = resize.TodoId };
                }
                if (ghost != null)
                {
                    Canvas.SetLeft(ghost, Canvas.GetLeft(column));
                    Canvas.SetTop(ghost, 8 + target.Start * Hour / 60);
                    ghost.Width = column.Width;
                    ghost.Height = (target.End - target.Start) * Hour / 60;
                    ghost.Visibility = Visibility.Visible;
                    ((TextBlock)ghost.Child).Text = Planner.Time(target.Start) + (column.Width < 80 ? "\n" : " – ") +
                        Planner.Time(target.End) + (column.Width < 80 ? "" : "   " + target.Title);
                    ghost.BorderBrush = Paint(Planner.PastDeadline(target, task) ? "#B6404F" : Blue);
                }
                return target;
            }
            return null;
        }

        void SaveDrop(Appointment item)
        {
            data.Edits[item.Id] = item;
            bool saved = Save();
            DrawCalendar(null, true);
            DrawTodos();
            CheckDeadlines();
            if (saved) WarnDeadline(item);
        }

        static Border DropPreview(Canvas grid)
        {
            var caption = Label("", 11, Blue, true, 3);
            var ghost = new Border { Background = Paint("#E2DEEDFF"), BorderBrush = Paint(Blue),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), IsHitTestVisible = false,
                Child = caption, Visibility = Visibility.Collapsed };
            Panel.SetZIndex(ghost, 100);
            At(grid, ghost, 0, 0);
            return ghost;
        }

        void StartScheduleDrag(Todo task, Appointment resize)
        {
            if (selectingTime || timeline == null || !CaptureMouse()) return;
            selectingTime = true;
            if (resize != null) task = data.LinkedTodo(resize);
            var list = panel;
            if (list != null) { list.Visibility = Visibility.Hidden; home.Visibility = Visibility.Visible; }
            var grid = (Canvas)timeline.Content;
            var ghost = DropPreview(grid);
            var start = Mouse.GetPosition(this);
            bool moved = resize == null;
            Func<Appointment> update = () => {
                var p = Mouse.GetPosition(timeline);
                if (!moved && Math.Abs(Mouse.GetPosition(this).Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return null;
                moved = true;
                var target = p.X < 0 || p.X >= timeline.ViewportWidth || p.Y < 0 || p.Y > timeline.ViewportHeight ?
                    null : DropTarget(grid, Mouse.GetPosition(grid), task, resize, ghost);
                if (target == null) ghost.Visibility = Visibility.Collapsed;
                return target;
            };
            MouseEventHandler move = (s, e) => update();
            EventHandler edge = delegate {
                var p = Mouse.GetPosition(timeline);
                if (!moved || p.X < 0 || p.X >= timeline.ViewportWidth || p.Y < 0 || p.Y > timeline.ViewportHeight) return;
                if (p.Y < 14 || p.Y > timeline.ViewportHeight - 14)
                {
                    timeline.ScrollToVerticalOffset(timeline.VerticalOffset + (p.Y < 14 ? -6 : 6));
                    update();
                }
            };
            MouseButtonEventHandler release = (s, e) => {
                var result = update();
                ReleaseMouseCapture();
                e.Handled = true;
                if (result == null || (resize != null && resize.End == result.End)) return;
                if (list != null) ClosePage();
                SaveDrop(result);
            };
            KeyEventHandler cancel = (s, e) => {
                if (e.Key == Key.Escape) { e.Handled = true; ReleaseMouseCapture(); }
            };
            MouseEventHandler cleanup = null;
            cleanup = (s, e) => {
                if (e.OriginalSource != this) return;
                scrollTimer.Stop();
                scrollTimer.Tick -= edge;
                PreviewMouseMove -= move;
                PreviewMouseLeftButtonUp -= release;
                PreviewKeyDown -= cancel;
                LostMouseCapture -= cleanup;
                grid.Children.Remove(ghost);
                if (list != null) { list.Visibility = Visibility.Visible; home.Visibility = Visibility.Hidden; }
                selectingTime = false;
            };
            LostMouseCapture += cleanup;
            PreviewMouseMove += move;
            PreviewMouseLeftButtonUp += release;
            PreviewKeyDown += cancel;
            scrollTimer.Tick += edge;
            scrollTimer.Start();
            update();
        }
    }
}
