using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Rarity.Core;

public enum DropKind
{
    Mount,
    Minion,
    Card,
    Roll,
    Other,
}

/// <summary>One place an item can come from. Rate is the copies expected per clear; 0 means unknown.</summary>
/// <param name="Duty">ContentFinderCondition row, or 0 for something counted by hand.</param>
/// <param name="Party">How many people normally share the chest.</param>
/// <param name="Clears">How many logged clears the rate is based on. 0 for the user's own items.</param>
public sealed record Drop(uint Duty, uint Item, DropKind Kind, double Rate, int Party, int Clears, string Since)
{
    public const uint ByHand = 0;

    /// <summary>The chest always holds it, so not seeing it means there was no chest to roll on.</summary>
    public bool Guaranteed => Clears > 0 && Rate >= 0.95;

    public string Key => $"{Duty}:{Item}";
}

public sealed record DropTable(string Updated, IReadOnlyList<Drop> Drops)
{
    public static DropTable Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var drops = new List<Drop>();
        foreach (var duty in document.RootElement.GetProperty("duties").EnumerateArray())
        {
            var id = duty.GetProperty("duty").GetUInt32();
            var party = duty.GetProperty("party").GetInt32();
            drops.AddRange(duty.GetProperty("drops").EnumerateArray().Select(drop => new Drop(
                id,
                drop.GetProperty("item").GetUInt32(),
                Enum.Parse<DropKind>(drop.GetProperty("kind").GetString()!),
                drop.GetProperty("rate").GetDouble(),
                party,
                drop.GetProperty("clears").GetInt32(),
                drop.GetProperty("since").GetString()!)));
        }

        return new DropTable(document.RootElement.GetProperty("updated").GetString()!, drops);
    }
}
