using System;
using System.Collections.Generic;
using System.Linq;

namespace Rarity.Core;

/// <param name="Attempts">Everything: clears before the plugin, clears it saw, and changes by hand.</param>
/// <param name="ChanceByNow">Share of players who would have it after this many attempts, or null when a rate is unknown.</param>
/// <param name="OwnRate">How often it dropped in runs the plugin saw, or null before the first one.</param>
public readonly record struct ItemStats(int Attempts, int Tracked, double? ChanceByNow, double? OwnRate);

public static class Luck
{
    /// <summary>Chance that one clear ends with the item in your bags, if everyone sharing the chest rolls the same way.</summary>
    public static double PerClear(double rate, int party)
    {
        if (rate <= 0)
            return 0;

        var share = 1.0 / Math.Max(1, party);

        // Several copies in one chest are rolled for separately.
        return rate <= 1 ? rate * share : 1 - Math.Pow(1 - share, rate);
    }

    /// <summary>Average clears needed, or null when it can never happen.</summary>
    public static double? Expected(double chance) => chance > 0 ? 1 / chance : null;

    public static ItemStats For(IReadOnlyList<Drop> sources, ItemLog? log, Func<uint, DutyLog?> duties, Func<Drop, double> rate)
    {
        // Attempts, grouped by the odds each one had.
        var groups = new List<(Drop Source, int Party, int Count)>();
        foreach (var source in sources)
        {
            if (duties(source.Duty) is { Before: > 0 } duty)
                groups.Add((source, source.Party, duty.Before));
            if (log is null)
                continue;

            var prefix = $"{source.Duty}:";
            foreach (var (key, count) in log.Tries)
            {
                if (key.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(key.AsSpan(prefix.Length), out var party))
                    groups.Add((source, party, count));
            }
        }

        var adjusted = log?.Adjusted ?? 0;
        if (adjusted > 0 && sources.Count > 0)
            groups.Add((sources[0], sources[0].Party, adjusted));

        var attempts = groups.Sum(g => g.Count);
        for (var i = 0; adjusted < 0 && i < groups.Count; i++)
        {
            var taken = Math.Min(groups[i].Count, -adjusted);
            groups[i] = groups[i] with { Count = groups[i].Count - taken };
            attempts -= taken;
            adjusted += taken;
        }

        double? chance = null;
        if (attempts > 0 && groups.All(g => g.Count == 0 || rate(g.Source) > 0))
            chance = 1 - groups.Aggregate(1.0, (miss, g) => miss * Math.Pow(1 - PerClear(rate(g.Source), g.Party), g.Count));

        var tracked = log?.Tracked ?? 0;
        return new ItemStats(attempts, tracked, chance, tracked > 0 ? Math.Min(1, (double)log!.Seen / tracked) : null);
    }
}
