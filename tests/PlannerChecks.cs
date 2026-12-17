using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using DayDayCat;

static class PlannerChecks
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Main()
    {
        CheckTodos();
        CheckOverlapsAndFood();
        CheckDataDirectory();
        CheckPreferences();
        CheckPlannerFiles();
        CheckAnnualHistory();
        ApiChecks.Run();
        CheckDeadlines();
        var planner = new Planner { Anchor = "2027-12-30", DailyTraining = true };
        planner.Edits["training-2027-12-30"] = new Appointment {
            Id = "training-2027-12-30", Date = "2027-12-30", Start = 1260, End = 1320
        };
        planner.Edits["training-2027-12-31"] = new Appointment {
            Id = "training-2027-12-31", Date = "2028-01-01", Start = 540, End = 600
        };
        planner.Delete(new Appointment { Id = "training-2028-02-29" });
        var days = planner.ForDays(new DateTime(2027, 12, 29), 5);
        Check(days[0].Count == 0 && days[1].Single().Start == 1260, "Anchor and manual edit");
        Check(days[2].Count == 0 && days[3].Count == 2, "Moved training");
        Check(days[3][0].Start == 450 && days[3][1].Start == 540, "Sort order");
        Check(days[4].Single().End == 510, "Daily training duration");
        Check(planner.MonthCounts(2027).Sum() == 1, "Outgoing training");
        Check(planner.MonthCounts(2028)[0] == 32, "Incoming training");
        Check(planner.MonthCounts(2028)[1] == 28, "Leap day deletion");

        var first = new DateTime(2028, 1, 1);
        for (int i = 0; i < 2000; i++)
        {
            string id = "event-" + i;
            planner.Edits[id] = new Appointment {
                Id = id, Date = Planner.Key(first.AddDays(i % 366)), Start = 600, End = 615 + (i % 3) * 15
            };
        }
        var all = planner.ForDays(first, 366);
        var counts = planner.MonthCounts(2028);
        Check(counts.Sum() == 2366, "Year total");
        for (int month = 1; month <= 12; month++)
        {
            int start = new DateTime(2028, month, 1).DayOfYear - 1;
            var entries = all.Skip(start).Take(DateTime.DaysInMonth(2028, month));
            Check(entries.Sum(day => day.Count) == counts[month - 1], "Month total " + month);
        }
        foreach (var day in all)
            Check(day.SequenceEqual(day.OrderBy(e => e.Start).ThenByDescending(e => e.End)), "Overlaps");

        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 100; i++) planner.MonthCounts(2028);
        Console.WriteLine("PASS. Year aggregation with 2000 events: {0:F2} ms per call.",
            clock.Elapsed.TotalMilliseconds / 100);
    }

    static void CheckAnnualHistory()
    {
        var p = new Planner();
        var first = new DateTime(2028, 1, 1);
        for (int i = 0; i < 5000; i++)
        {
            p.Completed.Add("completed-" + i);
            p.Rewarded.Add("rewarded-" + i);
        }
        string completed = Planner.SessionId(first);
        string rewarded = Planner.SessionId(first.AddDays(1));
        string drafted = Planner.SessionId(first.AddDays(2));
        p.Completed.Add(completed);
        p.Rewarded.Add(rewarded);
        p.Exercises[drafted] = new Exercise { Draft = "In progress" };
        p.Exercises[completed] = new Exercise { Industry = "Other", Topic = "Keep my exercise" };
        Check(p.MonthCounts(2028)[0] == 3 && p.ForDays(first, 7)[0].Single().Title == "Keep my exercise",
            "Completed, rewarded and drafted sessions survive opt-out");
        p.Completed.Remove(completed);
        p.Edits[rewarded] = null;
        p.Edits[drafted] = new Appointment { Id = drafted, Date = "2028-02-29" };
        var counts = p.MonthCounts(2028);
        Check(counts[0] == 0 && counts[1] == 1 && counts.Sum() == 1, "Annual history updates after undo or move");
        Check(p.ForDays(first, 366).Sum(d => d.Count) == counts.Sum(), "History matches day lists");
    }

    static void CheckTodos()
    {
        var p = new Planner();
        var midnight = new DateTime(2028, 3, 1);
        var day = new Todo { Id = "todo-day", Date = "2028-02-29" };
        var early = new Todo { Id = "todo-early", Date = day.Date, Minute = 75 };
        p.Todos.Add(day);
        p.Todos.Add(early);
        Check(day.Deadline() == midnight && early.Deadline() == midnight.AddDays(-1).AddMinutes(75),
            "A date-only deadline includes the whole day");
        Check(p.OrderedTodos().First() == early && p.On(midnight.AddDays(-1)).Count == 0,
            "Overdue tasks stay first and occupy no calendar slots");
        Check(day.Alert(midnight.AddMinutes(-1441)) == 0 && day.Alert(midnight.AddDays(-1)) == 1440 &&
            day.Alert(midnight.AddHours(-1)) == 60 && day.Alert(midnight.AddMinutes(-10)) == 10 &&
            day.Alert(midnight) == 0, "Reminder boundaries");
        day.Reminder = 60;
        Check(day.Alert(midnight.AddMinutes(-61)) == 0 && day.Alert(midnight.AddMinutes(-3)) == 60, "Single reminder");
        day.Reminder = 0;
        Check(day.Alert(midnight.AddMinutes(-5)) == 0, "Mute reminders");
        day.Reminder = -1;
        Check(p.ToggleTodo(day) && p.Food == 1 && day.Alert(midnight.AddMinutes(-1)) == 0 &&
            p.OrderedTodos(true).Single() == day, "Early completion rewards and silences task");
        Check(!p.ToggleTodo(day) && !p.ToggleTodo(day) && p.Food == 1, "No duplicate reward");
        var first = new Appointment { Id = "first", Date = early.Date, Start = 0, End = 75, TodoId = early.Id };
        var next = new Appointment { Id = "next", Date = "2028-03-01", Start = 30, End = 90, TodoId = early.Id };
        p.Edits[next.Id] = next;
        p.Edits[first.Id] = first;
        Check(p.Sessions(early).First() == first && !Planner.PastDeadline(first, early) &&
            Planner.PastDeadline(next, early), "Sessions ordered, deadline inclusive");
        Check(p.FutureSessions(early, midnight).Single() == next, "Cancel only unstarted sessions");
        Check(p.Toggle(next, midnight.AddDays(-2)) && !early.Done && p.FutureSessions(early, midnight).Count == 0,
            "Early session independent of task and retained after completion");
        Check(!p.Toggle(next, midnight) && !p.Toggle(next, midnight) && p.ToggleTodo(early) && p.Food == 3,
            "Each session and parent reward once");
        p.DeleteTodo(early, false);
        Check(p.Edits.Count == 2 && next.TodoId == null && first.TodoId == null, "Keep sessions on delete");
        first.TodoId = day.Id;
        p.DeleteTodo(day, true);
        Check(p.Edits.Values.Single() == next, "Remove only linked sessions on delete");
    }

    static void CheckPlannerFiles()
    {
        string temp = Path.Combine(Path.GetTempPath(), "DayDayCat-format-" + Guid.NewGuid().ToString("N"));
        var store = new LocalStore(temp);
        try
        {
            string path = Path.Combine(temp, "planner.json");
            var p = new Planner { Industry = "AI & 教育 / 校园", Food = 12, DailyRewardsMigrated = true,
                Auto = false, Pinned = true, CatLeft = -41.5, CatTop = 244.25, CatBreed = "Tabby" };
            const string notes = "换行\n路径 C:\\work\\test\t\"🐱\"";
            string id = "training-2028-02-29";
            p.Edits["training-2028-01-20"] = null;
            p.Edits[id] = new Appointment { Id = id, Date = "2028-03-02", Notes = notes, Start = 480, End = 540 };
            p.Completed.Add(id);
            p.Todos.Add(new Todo { Id = "todo-test", Date = "2028-02-29", Minute = 730, LastReminder = 60, Notes = notes });
            p.Rewarded.Add(id);
            p.Exercises[id] = new Exercise { Draft = notes, Reviews = { new Review { Answer = notes } } };
            p.Digests[p.Industry] = new Digest { Request = notes, Stories = { new Article { Summary = notes } } };
            var js = LocalStore.Json();
            var legacy = js.Deserialize<System.Collections.Generic.Dictionary<string, object>>(js.Serialize(p));
            legacy.Remove("Todos");
            File.WriteAllText(path, js.Serialize(legacy));
            Check(store.Load().Todos.Count == 0 && store.Load().Food == 12, "Open planner from before todos");
            File.WriteAllText(path, js.Serialize(p), System.Text.Encoding.UTF8);
            var loaded = store.Load();
            store.Save(loaded);
            foreach (var copy in new[] { loaded, store.Load(), js.Deserialize<Planner>(File.ReadAllText(path)) })
            {
                Check(copy.CatBreed == p.CatBreed && copy.CatLeft == p.CatLeft && copy.CatTop == p.CatTop &&
                    copy.Pinned && !copy.Auto, "Preserve settings and coordinates");
                Check(copy.Completed.Single() == id && copy.Rewarded.Single() == id &&
                    copy.DailyRewardsMigrated && copy.Food == 12, "Preserve rewards");
                Check(copy.Todos.Single().Minute == 730 && copy.Todos[0].LastReminder == 60 &&
                    copy.Todos[0].Notes == notes, "Preserve todos and reminder progress");
                Check(copy.Edits["training-2028-01-20"] == null && copy.Edits[id].Notes == notes &&
                    copy.MonthCounts(2028)[2] == 1, "Preserve deleted and moved sessions");
                Check(copy.Exercises[id].Draft == notes && copy.Exercises[id].Reviews.Single().Answer == notes &&
                    copy.CurrentDigest.Stories.Single().Summary == notes, "Preserve drafts, reviews, and custom digests");
            }
            foreach (var industry in new[] { "__type", "/Date(111)/" })
            {
                var custom = new Planner { Industry = industry };
                custom.Digests[industry] = new Digest { Request = notes };
                store.Save(custom);
                Check(store.Load().CurrentDigest.Request == notes, "Literal custom industry name " + industry);
            }
            store.Save(new Planner());
            Check(store.Load().Industry == Planner.General && !File.Exists(path+".tmp"), "Default planner round trip");
        }
        finally
        {
            File.Delete(Path.Combine(temp, "planner.json"));
            File.Delete(Path.Combine(temp, "planner.json.tmp"));
            Directory.Delete(temp);
        }
    }

    static void CheckOverlapsAndFood()
    {
        var now = new DateTime(2028, 2, 29, 22, 30, 0);
        var day = Planner.Key(now);
        var p = new Planner { Anchor = day, Food = 1, DailyTraining = true };
        var session = p.On(now).Single();
        p.Completed.Add(session.Id);
        p.Rewarded.Add(session.Id);
        var meeting = new Appointment { Id = "meeting", Date = day, Start = 450, End = 510 };
        var exercise = new Appointment { Id = "exercise", Date = day, Start = 480, End = 540 };
        p.Edits[meeting.Id] = meeting;
        p.Edits[exercise.Id] = exercise;
        p.Completed.Add(meeting.Id);
        Check(p.On(now).Count == 3, "Identical and partly overlapping slots");
        Check(p.MigrateDailyRewards(now) == 1 && p.Food == 2, "Grant missed food once");
        Check(p.Toggle(exercise, now) && p.Food == 3, "Stack food after scheduled end");
        Check(!p.Toggle(exercise, now) && !p.Toggle(exercise, now) && p.Food == 3, "No double reward");
        Check(!p.Toggle(p.On(now.AddDays(1)).Single(), now), "No future reward");
        var json = LocalStore.Json();
        var reopened = json.Deserialize<Planner>(json.Serialize(p));
        Check(reopened.MigrateDailyRewards(now.AddDays(1)) == 0 && reopened.Food == 3, "No repeat on restart");
        reopened.Delete(meeting);
        Check(reopened.On(now).Count == 2 && reopened.On(now).Any(e => e.Id == session.Id), "Delete one only");
    }

    static void CheckDataDirectory()
    {
        foreach (string legacy in LocalStore.LegacyFolders) CheckDataDirectory(legacy);
    }

    static void CheckDataDirectory(string legacy)
    {
        string root = Path.Combine(Path.GetTempPath(), "DayDayCat-" + Guid.NewGuid().ToString("N"));
        string oldFolder = Path.Combine(root, legacy);
        string newFolder = Path.Combine(root, "DayDayCat");
        try
        {
            var oldStore = new LocalStore(oldFolder);
            oldStore.Save(new Planner { Food = 7 });
            var other = Path.Combine(root, LocalStore.LegacyFolders.Single(name => name != legacy));
            new LocalStore(other).Save(new Planner { Food = 2 });
            File.SetLastWriteTimeUtc(Path.Combine(other, "planner.json"), DateTime.UtcNow.AddDays(-1));
            File.WriteAllBytes(Path.Combine(oldFolder, "openai.bin"), new byte[] { 1, 2, 3 });
            var store = LocalStore.OpenDefault(root);
            Check(!Directory.Exists(oldFolder) && Directory.Exists(newFolder), "Rename data directory");
            Check(store.Load().Food == 7 && store.HasSavedKey(ModelHost.Default), "Keep planner and encrypted key file");
            Check(new LocalStore(other).Load().Food == 2, "Preserve the other legacy profile");
            new LocalStore(oldFolder).Save(new Planner { Food = 1 });
            Check(LocalStore.OpenDefault(root).Load().Food == 7, "Prefer existing DayDayCat data");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    static void CheckPreferences()
    {
        var date = new DateTime(2028, 3, 4);
        var p = new Planner();
        Check(p.On(date).Count == 0 && p.MonthCounts(2028).Sum() == 0, "No recurring training by default");
        Check(p.Industry == Planner.General && p.ReadingList().Count == 0, "No chip news in general");
        p.Industry = "建筑设计";
        p.SetDailyTraining(true, date);
        Check(p.On(date.AddDays(-1)).Count == 0 && p.On(date).Single().Title.Contains(p.Industry), "Opt in from today");
        string id = Planner.SessionId(date);
        p.Exercises[id] = new Exercise { Industry = Planner.Chips, Topic = "Chip" };
        Check(p.ExerciseFor(id) == null && !p.On(date).Single().Title.Contains("Chip"), "Skip unused old question");
        p.Exercises[id].Draft = "draft";
        p.SetDailyTraining(false, date);
        Check(p.ExerciseFor(id).Industry == Planner.Chips && p.On(date).Single().Title == "Chip", "Keep active draft");
        Check(p.MonthCounts(2028).Sum() == 1, "Hide only recurring sessions");
        p.SetDailyTraining(true, date.AddDays(3));
        Check(p.On(date.AddDays(1)).Count == 0, "No backfill on re-enable");

        string temp = Path.Combine(Path.GetTempPath(), "DayDayCat-" + Guid.NewGuid().ToString("N"));
        var store = new LocalStore(temp);
        try
        {
            File.WriteAllText(Path.Combine(temp, "planner.json"), LocalStore.Json().Serialize(new {
                Anchor = "2028-01-01", Edition = "2028-02-02", News = new[] { new Article { Title = "Cached" } },
                Edits = new System.Collections.Generic.Dictionary<string, Appointment> {
                    { id, new Appointment { Id = id, Start = 555, End = 610, Date = Planner.Key(date) } },
                    { Planner.SessionId(date.AddDays(1)), null }
                },
                Completed = new[] { "training-2028-03-01" }
            }));
            p = store.Load();
            Check(!p.DailyTraining && p.MonthCounts(2028).Sum() == 2, "Migration preserves edits and completions");
            Check(p.Industry == Planner.Chips && p.CurrentDigest.Date == "2028-02-02", "Migrate chip digest");
            p.Industry = "教育";
            p.CatBreed = "Bangs";
            Check(p.CurrentDigest.Stories.Count == 0 && p.ReadingList().Count == 0, "Isolate digest and offline stories");
            p.Digests[p.Industry] = new Digest { Date = "2028-03-04" };
            store.Save(p);
            p = store.Load();
            Check(p.Industry == "教育" && p.CatBreed == "Bangs" && p.CurrentDigest.Date == "2028-03-04", "Persist settings");
            p.Industry = Planner.Chips;
            Check(p.CurrentDigest.Stories.Single().Title == "Cached" && p.ReadingList().Count > 0, "Restore previous digest");
            Check(p.On(date).Single().Start == 555, "Preserve manual edit");
        }
        finally
        {
            File.Delete(Path.Combine(temp, "planner.json"));
            Directory.Delete(temp);
        }
    }

    static void CheckDeadlines()
    {
        var now = new DateTime(2028, 2, 29, 23, 50, 0);
        var p = new Planner();
        p.Edits["midnight"] = new Appointment { Id = "midnight", Date = Planner.Key(now), Start = 1410, End = 1440 };
        p.Edits["urgent"] = new Appointment { Id = "urgent", Date = Planner.Key(now), Start = 1410, End = 1435 };
        p.Edits["past"] = new Appointment { Id = "past", Date = Planner.Key(now), Start = 1410, End = 1430 };
        Check(!p.DueSoon(now.AddSeconds(-1)).Any(a => a.Id == "midnight"), "Too early");
        Check(p.DueSoon(now).Select(a => a.Id).SequenceEqual(new[] { "urgent", "midnight" }), "Nearest unfinished first");
        p.Toggle(p.Edits["urgent"], now);
        Check(p.DueSoon(now).Single().Id == "midnight" && p.Food == 1, "Skip completed without changing food");
        Check(p.DueSoon(now.AddMinutes(10)).Count == 0, "Skip expired across midnight");
    }
}
