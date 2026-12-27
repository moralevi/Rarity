using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Rarity.Core;
using Rarity.Services;

namespace Rarity.Game;

/// <summary>Reads the list behind the game's loot window. It never rolls or changes anything.</summary>
internal sealed unsafe class LootReader
{
    /// <summary>High-quality items are stored with this added to their id.</summary>
    private const uint HighQuality = 1_000_000;

    /// <summary>A chest's entity id and the slot inside it, which together name one drop.</summary>
    public readonly record struct Slot(uint Chest, uint Index, uint Item);

    /// <summary>Turns false after a failure, so nobody mistakes "could not look" for "nothing dropped".</summary>
    public bool IsReadable { get; private set; } = true;

    public void Read(List<(Slot Slot, LootSighting Sighting)> into)
    {
        into.Clear();
        if (!IsReadable)
            return;

        try
        {
            var loot = Loot.Instance();
            if (loot == null)
                return;

            foreach (ref readonly var entry in loot->Items)
            {
                if (entry.ItemId == 0)
                    continue;

                var item = entry.ItemId % HighQuality;
                var canRoll = entry.RollState != RollState.UpToPass && entry.LootMode != LootMode.Unavailable;
                var choice = entry.RollResult switch
                {
                    RollResult.Passed => LootChoice.Passed,
                    RollResult.Needed or RollResult.Greeded or RollResult.Awarded => LootChoice.Rolled,
                    _ => LootChoice.Undecided,
                };
                into.Add((new Slot(entry.ChestObjectId, entry.ChestItemIndex, item), new LootSighting(item, canRoll, choice)));
            }
        }
        catch (Exception ex)
        {
            IsReadable = false;
            Service.Log.Error(ex, "Could not read the loot window. Clears still count, but drops will not be seen until the plugin is updated");
        }
    }
}
