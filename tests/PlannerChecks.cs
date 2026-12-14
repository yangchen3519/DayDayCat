using System;
using System.Diagnostics;
using System.Linq;
using DayDayUP;

static class PlannerChecks
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Main()
    {
        CheckOverlapsAndFood();
        var planner = new Planner { Anchor = "2027-12-30" };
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
        var p = new Planner { Anchor = day, Food = 1 };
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
}
