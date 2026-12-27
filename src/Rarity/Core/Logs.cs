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
    public bool Hidden { get; set; }

    public int Tracked => Tries.Values.Sum();

    public static string Key(uint duty, int party) => $"{duty}:{party}";

    /// <summary>Clears the hunt but keeps whether the item is hidden.</summary>
    public void Restart()
    {
        Tries.Clear();
        Adjusted = Seen = LostRolls = Passed = FoundOnTry = 0;
        FoundUtc = null;
        FoundElsewhere = false;
        LastTryUtc = default;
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

    public DutyLog Duty(uint id)
    {
        if (!Duties.TryGetValue(id, out var log))
            Duties[id] = log = new DutyLog();
        return log;
    }
}
