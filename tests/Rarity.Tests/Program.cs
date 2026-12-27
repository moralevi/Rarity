using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rarity.Core;

var passed = 0;
var failures = new List<string>();

void Test(string name, Action body)
{
    try
    {
        body();
        passed++;
    }
    catch (Exception ex)
    {
        failures.Add($"{name}: {ex.Message}");
    }
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"expected {expected}, got {actual}");
}

static void Close(double expected, double? actual, double tolerance = 1e-6)
{
    if (actual is not { } value || Math.Abs(expected - value) > tolerance)
        throw new Exception($"expected {expected}, got {actual?.ToString() ?? "null"}");
}

const uint Trial = 63, Savage = 690, Mount = 7844, Nightmare = 6994, SavageMount = 26779;
var t0 = new DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

Drop Make(uint duty, uint item, double rate, int party = 8, int clears = 5000) => new(duty, item, DropKind.Mount, rate, party, clears, "7.55");
var trialDrops = new[] { Make(Trial, Mount, 0.2), Make(Trial, Nightmare, 0.03) };
var savageDrops = new[] { Make(Savage, SavageMount, 1) };
DutyRun Enter(CharacterLog log, uint duty, Drop[] drops, int party = 8)
{
    var run = new DutyRun(duty, t0, drops, log);
    run.SeeParty(party);
    return run;
}

ItemStats Stats(CharacterLog log, uint item, params Drop[] sources) =>
    Luck.For(sources, log.Items.GetValueOrDefault(item), id => log.Duties.GetValueOrDefault(id), d => d.Rate);

Test("a clear with no drop counts for every missing item", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops);
    run.Complete(t0.AddMinutes(8));
    var end = run.Finish(t0.AddMinutes(9), true);
    Equal(1, log.Item(Mount).Tracked);
    Equal(1, log.Item(Nightmare).Tracked);
    Equal(0, log.Item(Mount).Seen);
    Equal(1, log.Duty(Trial).Clears);
    Equal(480d, log.Duty(Trial).Seconds);
    Equal(0, end.Lost.Count);
    Equal(0, end.Blocked.Count);
    Equal(Trial, log.LastDuty);
});

Test("completing twice counts once", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops);
    run.Complete(t0.AddMinutes(8));
    run.Complete(t0.AddMinutes(9));
    run.Finish(t0.AddMinutes(9), true);
    run.Finish(t0.AddMinutes(10), true);
    Equal(1, log.Item(Mount).Tracked);
    Equal(1, log.Duty(Trial).Clears);
});

Test("wipes are kept apart from attempts", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops);
    run.Wipe();
    run.Wipe();
    run.Finish(t0.AddMinutes(20), true);
    Equal(2, log.Duty(Trial).Wipes);
    Equal(0, log.Duty(Trial).Clears);
    Equal(false, log.Items.ContainsKey(Mount));
    Equal(1200d, log.Duty(Trial).Seconds);
    Equal(null, log.Duty(Trial).AverageClear);
});

Test("dropped and lost the roll", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops);
    run.Complete(t0.AddMinutes(8));
    Equal(true, run.See(new LootSighting(Mount, true, LootChoice.Undecided)));
    Equal(false, run.See(new LootSighting(Mount, true, LootChoice.Rolled)));
    var end = run.Finish(t0.AddMinutes(9), true);
    Equal(1, log.Item(Mount).Seen);
    Equal(1, log.Item(Mount).LostRolls);
    Equal(1, log.Item(Mount).Tracked);
    Equal(0, log.Item(Nightmare).Seen);
    Equal(Mount, end.Lost.Single());
});

Test("passing is not a lost roll", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops);
    run.Complete(t0.AddMinutes(8));
    run.See(new LootSighting(Mount, true, LootChoice.Undecided));
    run.See(new LootSighting(Mount, true, LootChoice.Passed));
    var end = run.Finish(t0.AddMinutes(9), true);
    Equal(0, log.Item(Mount).LostRolls);
    Equal(1, log.Item(Mount).Passed);
    Equal(0, end.Lost.Count);
});

Test("winning the roll", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops);
    run.Complete(t0.AddMinutes(8));
    run.See(new LootSighting(Mount, true, LootChoice.Rolled));
    Equal(true, run.Found(Mount, t0.AddMinutes(9)));
    Equal(false, run.Found(Mount, t0.AddMinutes(9)));
    run.Finish(t0.AddMinutes(10), true);
    Equal(1, log.Item(Mount).Tracked);
    Equal(1, log.Item(Mount).Seen);
    Equal(0, log.Item(Mount).LostRolls);
    Equal(t0.AddMinutes(9), log.Item(Mount).FoundUtc);
    Equal(Nightmare, run.Hunting.Single());
});

Test("solo loot that skips the loot window still counts as a drop", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops, 1);
    run.Found(Mount, t0.AddMinutes(1));
    run.Complete(t0.AddMinutes(2));
    run.Finish(t0.AddMinutes(3), true);
    Equal(1, log.Item(Mount).Seen);
    Equal(1, log.Item(Mount).Tries["63:1"]);
});

Test("a drop from an early chest counts even without a clear", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops);
    run.See(new LootSighting(Mount, true, LootChoice.Rolled));
    run.Finish(t0.AddMinutes(5), true);
    Equal(1, log.Item(Mount).Tracked);
    Equal(1, log.Item(Mount).LostRolls);
    Equal(false, log.Items.ContainsKey(Nightmare));
    Equal(0, log.Duty(Trial).Clears);
});

Test("savage with the weekly chest gone does not count", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Savage, savageDrops);
    run.Complete(t0.AddMinutes(12));
    Equal(1, log.Item(SavageMount).Tracked);
    var end = run.Finish(t0.AddMinutes(13), true);
    Equal(0, log.Item(SavageMount).Tracked);
    Equal(1, log.Duty(Savage).Clears);
    Equal(SavageMount, end.Blocked.Single());
});

Test("savage loot you may only pass on does not count", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Savage, savageDrops);
    run.Complete(t0.AddMinutes(12));
    run.See(new LootSighting(SavageMount, false, LootChoice.Undecided));
    var end = run.Finish(t0.AddMinutes(13), true);
    Equal(0, log.Item(SavageMount).Tracked);
    Equal(0, log.Item(SavageMount).Seen);
    Equal(0, log.Item(SavageMount).LostRolls);
    Equal(1, end.Blocked.Count);
});

Test("an unreadable loot window never takes a clear away", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Savage, savageDrops);
    run.Complete(t0.AddMinutes(12));
    run.Finish(t0.AddMinutes(13), false);
    Equal(1, log.Item(SavageMount).Tracked);
});

Test("taking a clear back leaves earlier ones alone", () =>
{
    var log = new CharacterLog();
    log.Item(SavageMount).Tries["690:8"] = 4;
    var run = Enter(log, Savage, savageDrops);
    run.Complete(t0.AddMinutes(12));
    Equal(5, log.Item(SavageMount).Tracked);
    run.Finish(t0.AddMinutes(13), true);
    Equal(4, log.Item(SavageMount).Tracked);
});

Test("items that are not hunted are ignored", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, []);
    Equal(false, run.See(new LootSighting(Mount, true, LootChoice.Undecided)));
    Equal(false, run.Found(Mount, t0));
    run.Complete(t0.AddMinutes(8));
    Equal(0, log.Items.Count);
    Equal(0u, log.LastDuty);
    Equal(1, log.Duty(Trial).Clears);
});

Test("the party only grows and stays between 1 and 8", () =>
{
    var run = Enter(new CharacterLog(), Trial, trialDrops, 0);
    Equal(1, run.Party);
    run.SeeParty(8);
    run.SeeParty(3);
    Equal(8, run.Party);
    run.SeeParty(24);
    Equal(8, run.Party);
});

Test("odds for one clear", () =>
{
    Close(0.025, Luck.PerClear(0.2, 8));
    Close(0.2, Luck.PerClear(0.2, 1));
    Close(0.125, Luck.PerClear(1, 8));
    Close(1 - Math.Pow(7 / 8d, 3), Luck.PerClear(3, 8));
    Close(1, Luck.PerClear(3, 1));
    Close(0, Luck.PerClear(0, 8));
});

Test("luck mixes solo clears, full groups and earlier clears", () =>
{
    var log = new CharacterLog();
    log.Item(Mount).Tries["63:8"] = 10;
    log.Item(Mount).Tries["63:1"] = 2;
    log.Item(Mount).Tries["630:8"] = 99; // another duty with a similar number
    log.Duty(Trial).Before = 5;
    var stats = Luck.For([trialDrops[0]], log.Items[Mount], id => log.Duties.GetValueOrDefault(id), d => d.Rate);
    Equal(17, stats.Attempts);
    Close(1 - Math.Pow(0.975, 15) * Math.Pow(0.8, 2), stats.ChanceByNow);
});

Test("an item from several duties adds them up", () =>
{
    var log = new CharacterLog();
    log.Item(Nightmare).Tries["63:8"] = 3;
    log.Item(Nightmare).Tries["64:8"] = 4;
    var stats = Stats(log, Nightmare, Make(63, Nightmare, 0.03), Make(64, Nightmare, 0.03));
    Equal(7, stats.Attempts);
    Close(1 - Math.Pow(1 - (0.03 / 8), 7), stats.ChanceByNow);
});

Test("no luck figure without a known rate", () =>
{
    var log = new CharacterLog();
    log.Item(Mount).Tries["63:8"] = 3;
    Equal(null, Stats(log, Mount, Make(Trial, Mount, 0)).ChanceByNow);
    Equal(null, Stats(new CharacterLog(), Mount, trialDrops[0]).ChanceByNow);
});

Test("own rate only uses clears the plugin saw", () =>
{
    var log = new CharacterLog();
    log.Item(Mount).Tries["63:8"] = 10;
    log.Item(Mount).Seen = 2;
    log.Duty(Trial).Before = 100;
    var stats = Stats(log, Mount, trialDrops[0]);
    Equal(110, stats.Attempts);
    Close(0.2, stats.OwnRate);
});

Test("changes by hand go both ways and stop at zero", () =>
{
    var log = new CharacterLog();
    log.Item(Mount).Tries["63:8"] = 3;
    log.Item(Mount).Adjusted = 2;
    Equal(5, Stats(log, Mount, trialDrops[0]).Attempts);
    log.Item(Mount).Adjusted = -2;
    Equal(1, Stats(log, Mount, trialDrops[0]).Attempts);
    Close(0.025, Stats(log, Mount, trialDrops[0]).ChanceByNow);
    log.Item(Mount).Adjusted = -50;
    Equal(0, Stats(log, Mount, trialDrops[0]).Attempts);
});

Test("items counted by hand", () =>
{
    var log = new CharacterLog();
    log.Item(1).Adjusted = 12;
    var stats = Stats(log, 1, new Drop(Drop.ByHand, 1, DropKind.Other, 0.1, 1, 0, ""));
    Equal(12, stats.Attempts);
    Close(1 - Math.Pow(0.9, 12), stats.ChanceByNow);
});

Test("starting again keeps an item hidden", () =>
{
    var item = new ItemLog { Adjusted = 3, Seen = 2, FoundUtc = t0, Hidden = true };
    item.Tries["63:8"] = 4;
    item.Restart();
    Equal(0, item.Tracked);
    Equal(null, item.FoundUtc);
    Equal(true, item.Hidden);
});

Test("clearing the list keeps every count", () =>
{
    var log = new CharacterLog();
    log.Item(Mount).Tries["63:8"] = 40;
    log.Item(Mount).Seen = 7;
    log.Item(Mount).LostRolls = 6;
    log.Duty(Trial).Before = 12;
    log.Item(500).Adjusted = 3;
    Equal(2, log.ClearList([]));
    Equal(true, log.Item(Mount).Cleared);
    Equal(false, log.Item(Mount).OnList);
    Equal(40, log.Item(Mount).Tracked);
    Equal(7, log.Item(Mount).Seen);
    Equal(6, log.Item(Mount).LostRolls);
    Equal(52, Stats(log, Mount, trialDrops[0]).Attempts);
    Equal(3, log.Item(500).Adjusted);
    Equal(0, log.ClearList([]));
});

Test("farming a cleared item again carries on from the old count", () =>
{
    var log = new CharacterLog();
    log.Item(Mount).Tries["63:8"] = 40;
    log.ClearList([]);
    var run = Enter(log, Trial, trialDrops);
    Equal(false, log.Item(Mount).Cleared);
    run.Complete(t0.AddMinutes(8));
    run.Finish(t0.AddMinutes(9), true);
    Equal(41, log.Item(Mount).Tracked);
    Equal(true, log.Item(Mount).OnList);
});

Test("farming something else leaves cleared items alone", () =>
{
    var log = new CharacterLog();
    log.Item(Mount).Tries["63:8"] = 40;
    log.ClearList([]);
    Enter(log, Savage, savageDrops).Complete(t0.AddMinutes(8));
    Equal(true, log.Item(Mount).Cleared);
    Equal(1, log.Listed([]).Count);
});

Test("clearing in the middle of a run still counts that clear", () =>
{
    var log = new CharacterLog();
    var run = Enter(log, Trial, trialDrops);
    Equal(2, log.ClearList([Mount, Nightmare]));
    Equal(0, log.Listed([Mount, Nightmare]).Count);
    run.Complete(t0.AddMinutes(8));
    Equal(1, log.Item(Mount).Tracked);
    Equal(false, log.Item(Mount).Cleared);
});

Test("clearing skips found and stopped items", () =>
{
    var log = new CharacterLog();
    log.Item(1).Tries["1:8"] = 5;
    log.Item(1).FoundUtc = t0;
    log.Item(2).Tries["1:8"] = 5;
    log.Item(2).Hidden = true;
    log.Item(3).Tries["1:8"] = 5;
    Equal(1, log.ClearList([1, 2]));
    Equal(false, log.Item(1).Cleared);
    Equal(false, log.Item(2).Cleared);
});

Test("bringing the list back restores all of it", () =>
{
    var log = new CharacterLog();
    log.Item(1).Tries["1:8"] = 5;
    log.Item(2).Adjusted = 2;
    log.ClearList([]);
    Equal(2, log.BringBack());
    Equal(2, log.Listed([]).Count);
    Equal(0, log.BringBack());
});

Test("next up puts the best chance first", () =>
{
    var missing = new[] { Make(1, 10, 0.2), Make(2, 20, 0.05), Make(2, 21, 0.3), Make(Drop.ByHand, 30, 1) };
    var rows = Planner.Rank(missing, false, d => d.Rate, _ => null);
    Equal(2u, rows[0].Duty);
    Equal(2, rows.Count);
    Close(1 - ((1 - 0.05 / 8) * (1 - 0.3 / 8)), rows[0].Chance);
    Close(0.2, Planner.Rank(missing, true, d => d.Rate, _ => null).Single(r => r.Duty == 1).Chance);
});

Test("chance per hour uses your own clear time", () =>
{
    var log = new DutyLog { Clears = 4, Seconds = 4 * 600 };
    var row = Planner.Rank([Make(1, 10, 0.8)], false, d => d.Rate, _ => log).Single();
    Close(0.1 * 6, row.PerHour);
});

Test("percentages read well", () =>
{
    Equal("0%", Voice.Percent(0));
    Equal("under 0.1%", Voice.Percent(0.0004));
    Equal("2.5%", Voice.Percent(0.025));
    Equal("12.5%", Voice.Percent(0.125));
    Equal("47%", Voice.Percent(0.468));
    Equal("over 99%", Voice.Percent(0.9999));
    Equal("100%", Voice.Percent(1));
});

Test("every line can be written in both voices", () =>
{
    foreach (var dramatic in new[] { true, false })
    foreach (var chance in new double?[] { null, 0.01, 0.5, 0.95 })
    foreach (var attempts in Enumerable.Range(0, 12))
    {
        var stats = new ItemStats(attempts, attempts, chance, null);
        if (Voice.FoundTitle(dramatic, stats).Length == 0)
            throw new Exception("empty title");
        if (!string.Format(Voice.FoundChat(dramatic, stats), "Item").Contains("Item"))
            throw new Exception("chat line lost the item");
        if (!string.Format(Voice.Lost(dramatic, attempts), "Item").Contains("Item"))
            throw new Exception("lost line lost the item");
        Voice.Mood(dramatic, stats);
        if (!Voice.Cleared(dramatic, attempts).Contains(attempts.ToString()))
            throw new Exception("cleared line lost the count");
    }

    Equal("On the first clear I counted", Voice.FoundDetail(new ItemStats(1, 1, 0.02, null), false));
    Equal(false, Voice.FoundChat(true, new ItemStats(1, 1, 0.02, null), false).Contains("very first"));
    Equal("Attempt 38, luckier than 54% of players", Voice.FoundDetail(new ItemStats(38, 38, 0.46, null)));
});

Test("the bundled drop table loads and makes sense", () =>
{
    using var stream = typeof(Drop).Assembly.GetManifestResourceStream("drops.json")!;
    var table = DropTable.Parse(new StreamReader(stream).ReadToEnd());
    if (table.Drops.Count < 400)
        throw new Exception($"only {table.Drops.Count} drops");
    foreach (var drop in table.Drops)
    {
        if (drop.Duty == 0 || drop.Item == 0 || drop.Rate is <= 0 or > 4 || drop.Party is not (4 or 8) || drop.Clears < 100)
            throw new Exception($"odd entry {drop}");
    }

    Equal(table.Drops.Count, table.Drops.Select(d => d.Key).Distinct().Count());
    Close(0.2, table.Drops.Single(d => d.Duty == 63 && d.Item == 7844).Rate, 0.02);
    Equal(true, table.Drops.Single(d => d.Duty == 690 && d.Item == 26779).Guaranteed);
    Equal(3, table.Drops.Count(d => d.Item == 6994));
});

foreach (var failure in failures)
    Console.WriteLine("FAIL " + failure);
Console.WriteLine($"{passed} passed, {failures.Count} failed");
return failures.Count == 0 ? 0 : 1;
