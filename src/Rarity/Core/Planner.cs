using System;
using System.Collections.Generic;
using System.Linq;

namespace Rarity.Core;

/// <param name="Chance">Chance that one clear gives you this item.</param>
public readonly record struct PlanItem(uint Item, DropKind Kind, double Chance);

/// <param name="Chance">Chance that one clear gives you at least one thing you are missing.</param>
public sealed record PlanRow(uint Duty, IReadOnlyList<PlanItem> Items, double Chance, TimeSpan? AverageClear)
{
    public double? PerHour => AverageClear is { TotalMinutes: > 0.5 } time ? Chance * (60 / time.TotalMinutes) : null;
}

public static class Planner
{
    /// <summary>Duties with something missing, best chance first.</summary>
    /// <param name="alone">Work out odds as if nobody else rolls, for old duties cleared solo.</param>
    public static List<PlanRow> Rank(IEnumerable<Drop> missing, bool alone, Func<Drop, double> rate, Func<uint, DutyLog?> duties) =>
        missing
            .Where(drop => drop.Duty != Drop.ByHand)
            .GroupBy(drop => drop.Duty)
            .Select(group =>
            {
                var items = group
                    .Select(drop => new PlanItem(drop.Item, drop.Kind, Luck.PerClear(rate(drop), alone ? 1 : drop.Party)))
                    .OrderBy(item => item.Kind)
                    .ThenByDescending(item => item.Chance)
                    .ToList();
                var chance = 1 - items.Aggregate(1.0, (miss, item) => miss * (1 - item.Chance));
                return new PlanRow(group.Key, items, chance, duties(group.Key)?.AverageClear);
            })
            .OrderByDescending(row => row.Chance)
            .ThenBy(row => row.Duty)
            .ToList();
}
