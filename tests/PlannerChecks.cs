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
        CheckOverlapsAndFood();
        CheckDataDirectory();
        CheckPreferences();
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
