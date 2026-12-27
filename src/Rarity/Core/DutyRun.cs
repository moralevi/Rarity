using System;
using System.Collections.Generic;
using System.Linq;

namespace Rarity.Core;

public enum LootChoice
{
    Undecided,
    Rolled,
    Passed,
}

/// <summary>One item in the loot window, as it looks right now.</summary>
public readonly record struct LootSighting(uint Item, bool CanRoll, LootChoice Choice);

/// <param name="Lost">Dropped, was rolled for (or left alone), and went to someone else.</param>
/// <param name="Blocked">Did not count, because it could not have dropped for this character.</param>
public sealed record RunSummary(uint Duty, bool Completed, IReadOnlyList<uint> Lost, IReadOnlyList<uint> Blocked);

/// <summary>
/// Follows one visit to one duty and writes what happened to the logs. Counts go in as soon as they are known,
/// so nothing is lost if the game closes, and a clear that turns out not to count is taken back at the end.
/// </summary>
public sealed class DutyRun
{
    private sealed class Entry
    {
        public string? CountedAs;
        public bool Seen;
        public bool CanRoll;
        public LootChoice Choice;
        public bool Found;
    }

    private readonly CharacterLog log;
    private readonly DateTime entered;
    private readonly Dictionary<uint, Entry> items;
    private readonly HashSet<uint> guaranteed;
    private bool timed;
    private bool finished;

    public DutyRun(uint duty, DateTime entered, IEnumerable<Drop> needed, CharacterLog log)
    {
        Duty = duty;
        this.entered = entered;
        this.log = log;
        var drops = needed.Where(drop => drop.Duty == duty).ToList();
        items = drops.Select(drop => drop.Item).Distinct().ToDictionary(id => id, _ => new Entry());
        guaranteed = drops.Where(drop => drop.Guaranteed).Select(drop => drop.Item).ToHashSet();
        if (items.Count > 0)
            log.LastDuty = duty;

        // Coming back to farm something picks the old count up again.
        foreach (var id in items.Keys)
        {
            if (log.Items.TryGetValue(id, out var item))
                item.Cleared = false;
        }
    }

    public uint Duty { get; }
    public bool Completed { get; private set; }

    /// <summary>The most people seen sharing the chest this run.</summary>
    public int Party { get; private set; } = 1;

    /// <summary>Items still being hunted in this run.</summary>
    public IEnumerable<uint> Hunting => items.Where(pair => !pair.Value.Found).Select(pair => pair.Key);

    public bool Tracks(uint item) => items.ContainsKey(item);

    public void SeeParty(int size) => Party = Math.Max(Party, Math.Clamp(size, 1, 8));

    /// <summary>Returns true the first time a hunted item shows up in the loot window.</summary>
    public bool See(LootSighting sighting)
    {
        if (finished || !items.TryGetValue(sighting.Item, out var entry) || entry.Found)
            return false;

        if (sighting.Choice != LootChoice.Undecided)
            entry.Choice = sighting.Choice;
        if (entry.Seen)
            return false;

        entry.Seen = true;
        entry.CanRoll = sighting.CanRoll;
        log.Item(sighting.Item).Seen++;
        return true;
    }

    public void Wipe()
    {
        if (!finished && !Completed)
            log.Duty(Duty).Wipes++;
    }

    public void Complete(DateTime now)
    {
        if (finished || Completed)
            return;

        Completed = true;
        log.Duty(Duty).Clears++;
        AddTime(now);
        foreach (var (id, entry) in items)
        {
            if (!entry.Found)
                Count(id, entry, now);
        }
    }

    /// <summary>The item reached the character. Returns false if it was not being hunted or was already found.</summary>
    public bool Found(uint item, DateTime now)
    {
        if (finished || !items.TryGetValue(item, out var entry) || entry.Found)
            return false;

        entry.Found = true;
        Count(item, entry, now);
        var itemLog = log.Item(item);
        if (!entry.Seen)
        {
            // Alone in a duty, loot can skip the loot window.
            entry.Seen = true;
            itemLog.Seen++;
        }

        itemLog.FoundUtc = now;
        return true;
    }

    /// <param name="left">When the character left the duty.</param>
    /// <param name="lootReadable">False if the loot window could not be read, so its silence proves nothing.</param>
    public RunSummary Finish(DateTime left, bool lootReadable)
    {
        var lost = new List<uint>();
        var blocked = new List<uint>();
        if (finished)
            return new RunSummary(Duty, Completed, lost, blocked);

        if (!Completed)
            AddTime(left);

        foreach (var (id, entry) in items)
        {
            if (entry.Found)
                continue;

            if (entry.Seen && !entry.CanRoll || !entry.Seen && lootReadable && guaranteed.Contains(id))
            {
                if (Uncount(id, entry))
                    blocked.Add(id);
                continue;
            }

            if (!entry.Seen)
                continue;

            // A drop from an early chest was a real chance, even if the group fell apart later.
            Count(id, entry, left);
            if (entry.Choice == LootChoice.Passed)
            {
                log.Item(id).Passed++;
            }
            else
            {
                log.Item(id).LostRolls++;
                lost.Add(id);
            }
        }

        finished = true;
        return new RunSummary(Duty, Completed, lost, blocked);
    }

    private void Count(uint id, Entry entry, DateTime now)
    {
        if (entry.CountedAs is not null)
            return;

        entry.CountedAs = ItemLog.Key(Duty, Party);
        var itemLog = log.Item(id);
        itemLog.Tries[entry.CountedAs] = itemLog.Tries.GetValueOrDefault(entry.CountedAs) + 1;
        itemLog.LastTryUtc = now;
        itemLog.Cleared = false;
    }

    private bool Uncount(uint id, Entry entry)
    {
        var itemLog = log.Item(id);
        if (entry.Seen)
        {
            // It was never up for grabs, so it should not raise the drop rate either.
            itemLog.Seen--;
        }

        if (entry.CountedAs is not { } key)
            return false;

        entry.CountedAs = null;
        if (itemLog.Tries.GetValueOrDefault(key) > 1)
            itemLog.Tries[key]--;
        else
            itemLog.Tries.Remove(key);
        return true;
    }

    private void AddTime(DateTime until)
    {
        if (timed)
            return;

        timed = true;
        log.Duty(Duty).Seconds += Math.Max(0, (until - entered).TotalSeconds);
    }
}
