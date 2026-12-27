using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game;
using Rarity.Services;

namespace Rarity.Game;

/// <summary>Counts items on the character. Retainers and the saddlebag are not included.</summary>
internal sealed unsafe class Bags
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(1);
    private readonly Dictionary<uint, (long Count, DateTime Read)> cache = [];
    private bool loggedFailure;

    /// <summary>A count that may be up to a second old, cheap enough to ask for on every frame.</summary>
    public long Recent(uint itemId)
    {
        var now = DateTime.UtcNow;
        if (!cache.TryGetValue(itemId, out var entry) || now - entry.Read > Lifetime)
            cache[itemId] = entry = (Count(itemId), now);
        return entry.Count;
    }

    public long Count(uint itemId)
    {
        try
        {
            var inventory = InventoryManager.Instance();
            if (inventory == null)
                return 0;

            var currencies = CurrencyManager.Instance();
            return currencies != null && currencies->HasItem(itemId)
                ? currencies->GetItemCount(itemId)
                : inventory->GetInventoryItemCount(itemId);
        }
        catch (Exception ex)
        {
            if (!loggedFailure)
                Service.Log.Error(ex, "Could not count item {Item}", itemId);
            loggedFailure = true;
            return 0;
        }
    }
}
