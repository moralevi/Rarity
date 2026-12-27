using System;
using System.Collections.Generic;
using System.Linq;

namespace Rarity.Core;

/// <summary>Everything counted for one item on one character.</summary>
[Serializable]
public sealed class ItemLog
{
    /// <summary>Attempts the plugin saw, keyed by "duty:people sharing the chest", because odds depend on both.</summary>
    public Dictionary<string, int> Tries { get; set; } = [];

    /// <summary>Added or removed by hand. Can be negative.</summary>
    public int Adjusted { get; set; }

    /// <summary>Runs where it dropped, whoever got it.</summary>
    public int Seen { get; set; }
    public int LostRolls { get; set; }
    public int Passed { get; set; }

    public DateTime? FoundUtc { get; set; }
    public int FoundOnTry { get; set; }

    /// <summary>Bought, traded or found some other way instead of dropping.</summary>
    public bool FoundElsewhere { get; set; }

    public DateTime LastTryUtc { get; set; }

    /// <summary>Never hunted again until the user says so.</summary>
    public bool Hidden { get; set; }

    /// <summary>Taken off the list with its counts kept. Farming the item again puts it back.</summary>
    public bool Cleared { get; set; }

    public int Tracked => Tries.Values.Sum();

    /// <summary>Being hunted, with something counted already.</summary>
    public bool OnList => !Hidden && !Cleared && FoundUtc is null && Tracked + Adjusted > 0;

    public static string Key(uint duty, int party) => $"{duty}:{party}";

    /// <summary>Sets every count back to zero but keeps whether the item is hidden.</summary>
    public void Restart()
    {
        Tries.Clear();
        Adjusted = Seen = LostRolls = Passed = FoundOnTry = 0;
        FoundUtc = null;
        FoundElsewhere = false;
        LastTryUtc = default;
        Cleared = false;
    }
}

/// <summary>Everything counted for one duty on one character. Shared by all the items that drop there.</summary>
[Serializable]
public sealed class DutyLog
{
    /// <summary>Clears from before the plugin was installed, as told by the user.</summary>
    public int Before { get; set; }
    public bool Asked { get; set; }

    public int Clears { get; set; }
    public int Wipes { get; set; }
    public double Seconds { get; set; }

    public TimeSpan? AverageClear => Clears > 0 && Seconds > 0 ? TimeSpan.FromSeconds(Seconds / Clears) : null;
}

[Serializable]
public sealed class CharacterLog
{
    public string Name { get; set; } = string.Empty;
    public Dictionary<uint, ItemLog> Items { get; set; } = [];
    public Dictionary<uint, DutyLog> Duties { get; set; } = [];

    /// <summary>The last duty with something to hunt. The bar keeps showing it after you leave.</summary>
    public uint LastDuty { get; set; }

    public ItemLog Item(uint id)
    {
        if (!Items.TryGetValue(id, out var log))
            Items[id] = log = new ItemLog();
        return log;
    }

    /// <summary>Everything on the list: hunts with an attempt, and whatever the bar shows right now.</summary>
    public IReadOnlyList<uint> Listed(IEnumerable<uint> showing) =>
        Items.Where(pair => pair.Value.OnList)
            .Select(pair => pair.Key)
            .Union(showing.Where(id => Items.GetValueOrDefault(id) is null or { Cleared: false, Hidden: false, FoundUtc: null }))
            .ToList();

    /// <summary>Takes everything off the list and keeps the counts. Returns how many hunts were on it.</summary>
    public int ClearList(IEnumerable<uint> showing)
    {
        var listed = Listed(showing);
        foreach (var id in listed)
            Item(id).Cleared = true;
        return listed.Count;
    }

    /// <summary>Puts cleared hunts back on the list, with the counts they had.</summary>
    public int BringBack()
    {
        var cleared = Items.Values.Where(item => item.Cleared).ToList();
        foreach (var item in cleared)
            item.Cleared = false;
        return cleared.Count;
    }

    public DutyLog Duty(uint id)
    {
        if (!Duties.TryGetValue(id, out var log))
            Duties[id] = log = new DutyLog();
        return log;
    }
}
