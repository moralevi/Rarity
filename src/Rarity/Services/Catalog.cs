using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Rarity.Core;
using Rarity.Game;

namespace Rarity.Services;

/// <summary>What a shop asks for an item, such as 99 totems.</summary>
internal sealed record Price(uint Currency, string CurrencyName, uint Amount);

/// <summary>An item the plugin can hunt, with its names from the game and its state for the current character.</summary>
internal sealed class Quarry
{
    public required uint Id { get; init; }
    public required string Name { get; init; }
    public required uint Icon { get; init; }
    public required DropKind Kind { get; init; }
    public required bool Tradeable { get; init; }

    /// <summary>For a faded copy, the finished orchestrion roll it is crafted into.</summary>
    public uint Makes { get; init; }

    public List<Drop> Sources { get; } = [];
    public bool Custom { get; set; }
    public Price? Price { get; set; }

    /// <summary>Unlocked, or in your bags waiting to be used.</summary>
    public bool Owned { get; set; }
}

/// <summary>Every known drop, joined with the game's own data. Only touched on the framework thread.</summary>
internal sealed class Catalog : IDisposable
{
    /// <summary>Lower ids in shop price columns are slot numbers for old scrips and tomestones, not items.</summary>
    private const uint FirstRealCurrency = 20;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

    private readonly Configuration config;
    private readonly DropTable table;
    private readonly Dictionary<uint, uint> crafted;
    private readonly ConcurrentQueue<System.Action> pending = new();
    private Dictionary<uint, Quarry> quarries = [];
    private ILookup<uint, Drop> byDuty = Array.Empty<Drop>().ToLookup(d => d.Duty);
    private Dictionary<uint, Price> prices = [];
    private DateTime nextRefresh = DateTime.MinValue;
    private volatile bool disposed;

    public Catalog(Configuration config)
    {
        this.config = config;
        using (var stream = typeof(Catalog).Assembly.GetManifestResourceStream("drops.json")!)
        using (var reader = new StreamReader(stream))
            table = DropTable.Parse(reader.ReadToEnd());

        crafted = FindCraftedRolls();
        Rebuild();
        Service.Framework.Update += OnUpdate;
        Service.ClientState.Logout += OnLogout;
        _ = Task.Run(FindPrices);
        _ = Task.Run(IndexItemNames);
    }

    /// <summary>Raised when an item turns out to be owned without having dropped in a tracked run.</summary>
    public event Action<Quarry>? OwnedElsewhere;

    public Bags Bags { get; } = new();
    public string DataDate => table.Updated;
    public IReadOnlyCollection<Quarry> All => quarries.Values;

    /// <summary>Goes up whenever the list or an owned state changes, so windows know to filter again.</summary>
    public int Revision { get; private set; }

    /// <summary>False until owned states have been read for the current character.</summary>
    public bool IsReady { get; private set; }

    /// <summary>All item names for the search box, or null while they are still being read.</summary>
    public IReadOnlyList<(uint Id, string Name)>? ItemNames { get; private set; }

    public Quarry? Find(uint item) => quarries.GetValueOrDefault(item);

    public bool Knows(uint duty) => byDuty.Contains(duty);

    public IEnumerable<Drop> DropsIn(uint duty) => byDuty[duty];

    public static string DutyName(uint duty)
    {
        if (duty == Drop.ByHand)
            return "Counted by hand";

        var name = Service.Data.GetExcelSheet<ContentFinderCondition>().GetRowOrDefault(duty)?.Name.ExtractText() ?? string.Empty;
        return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : $"Duty {duty}";
    }

    public static bool IsDutyUnlocked(uint duty)
    {
        if (Service.Data.GetExcelSheet<ContentFinderCondition>().GetRowOrDefault(duty) is not { } row)
            return false;

        // Only instances can be checked. Anything else is shown rather than wrongly hidden.
        return !row.Content.TryGetValue<InstanceContent>(out var instance) || Service.UnlockState.IsInstanceContentUnlocked(instance);
    }

    public double Rate(Drop drop) => config.RateOverrides.TryGetValue(drop.Key, out var rate) ? rate : drop.Rate;

    public ItemStats Stats(Quarry quarry)
    {
        var log = config.Current();
        return Luck.For(quarry.Sources, log?.Items.GetValueOrDefault(quarry.Id), id => log?.Duties.GetValueOrDefault(id), Rate);
    }

    /// <summary>Whether the item still counts as something to hunt on this character.</summary>
    public bool IsWanted(Quarry quarry)
    {
        if (quarry.Owned || !quarry.Custom && config.IgnoredKinds.Contains(quarry.Kind))
            return false;

        var log = config.Current()?.Items.GetValueOrDefault(quarry.Id);
        return log is null || !log.Hidden && log.FoundUtc is null;
    }

    public IEnumerable<Quarry> WantedIn(uint duty) =>
        byDuty[duty].Select(drop => Find(drop.Item)).OfType<Quarry>().Distinct().Where(IsWanted);

    /// <summary>Whether the user took the item off the list. It still counts as wanted when they farm it again.</summary>
    public bool IsCleared(Quarry quarry) => config.Current()?.Items.GetValueOrDefault(quarry.Id) is { Cleared: true };

    /// <summary>What the bar shows: hunts in the duty you are in, otherwise the last ones you farmed.</summary>
    public List<Quarry> Showing(uint currentDuty)
    {
        if (config.Current() is not { } log)
            return [];

        if (OnBar(currentDuty) is { Count: > 0 } here)
            return here;
        if (OnBar(log.LastDuty) is { Count: > 0 } last)
            return last;

        // Everything from the last duty is found or cleared, so fall back to whatever was tried most recently.
        return All
            .Where(quarry => IsWanted(quarry) && log.Items.GetValueOrDefault(quarry.Id) is { Cleared: false } item && item.LastTryUtc != default)
            .OrderByDescending(quarry => log.Items[quarry.Id].LastTryUtc)
            .Take(1)
            .ToList();
    }

    /// <summary>Hunts in one duty that have not been cleared from the list, most wanted first.</summary>
    public List<Quarry> OnBar(uint duty) =>
        duty == Drop.ByHand
            ? []
            : WantedIn(duty).Where(quarry => !IsCleared(quarry)).OrderBy(quarry => quarry.Kind).ThenBy(quarry => quarry.Name).ToList();

    /// <summary>Joins the drop table with the user's own items.</summary>
    public void Rebuild()
    {
        var drops = table.Drops.ToList();
        var known = drops.Select(drop => drop.Key).ToHashSet();
        var custom = new HashSet<uint>();
        foreach (var entry in config.CustomDrops)
        {
            var kind = table.Drops.FirstOrDefault(drop => drop.Item == entry.Item)?.Kind ?? KindOf(entry.Item);
            var drop = new Drop(entry.Duty, entry.Item, kind, entry.Rate, Math.Clamp(entry.Party, 1, 8), 0, string.Empty);
            if (known.Add(drop.Key))
            {
                drops.Add(drop);
                custom.Add(entry.Item);
            }
        }

        var items = Service.Data.GetExcelSheet<Item>();
        var next = new Dictionary<uint, Quarry>();
        foreach (var drop in drops)
        {
            if (!next.TryGetValue(drop.Item, out var quarry))
            {
                if (items.GetRowOrDefault(drop.Item) is not { } row || row.Name.IsEmpty)
                    continue;

                next[drop.Item] = quarry = new Quarry
                {
                    Id = drop.Item,
                    Name = row.Name.ExtractText().Trim(),
                    Icon = row.Icon,
                    Kind = drop.Kind,
                    Tradeable = !row.IsUntradable,
                    Makes = crafted.GetValueOrDefault(drop.Item),
                    Custom = custom.Contains(drop.Item),
                    Price = prices.GetValueOrDefault(drop.Item),
                    Owned = quarries.GetValueOrDefault(drop.Item)?.Owned ?? false,
                };
            }

            quarry.Sources.Add(drop);
        }

        quarries = next;
        byDuty = next.Values.SelectMany(quarry => quarry.Sources).ToLookup(drop => drop.Duty);
        nextRefresh = DateTime.MinValue;
        Revision++;
    }

    public bool ReadOwned(Quarry quarry)
    {
        var items = Service.Data.GetExcelSheet<Item>();
        if (items.GetRowOrDefault(quarry.Id) is { } item && Service.UnlockState.IsItemUnlocked(item))
            return true;
        if (quarry.Makes != 0 && items.GetRowOrDefault(quarry.Makes) is { } roll
            && (Service.UnlockState.IsItemUnlocked(roll) || Bags.Count(quarry.Makes) > 0))
            return true;

        // Something the user added may be an ordinary item they already carry a few of, so only the hunt itself can end it.
        return !IsRepeatable(quarry) && Bags.Count(quarry.Id) > 0;
    }

    /// <summary>True for items that are not unlocked by using them, such as gear or materials the user added.</summary>
    public static bool IsRepeatable(Quarry quarry) =>
        quarry.Custom
        && Service.Data.GetExcelSheet<Item>().GetRowOrDefault(quarry.Id) is { } item
        && !Service.UnlockState.IsItemUnlockable(item);

    public void Touch() => Revision++;

    private static DropKind KindOf(uint item)
    {
        if (Service.Data.GetExcelSheet<Item>().GetRowOrDefault(item)?.ItemAction.ValueNullable is not { } action)
            return DropKind.Other;
        return action.Action.RowId switch
        {
            1322 => DropKind.Mount,
            853 => DropKind.Minion,
            3357 => DropKind.Card,
            25183 => DropKind.Roll,
            _ => DropKind.Other,
        };
    }

    private Dictionary<uint, uint> FindCraftedRolls()
    {
        var rolls = table.Drops.Where(drop => drop.Kind == DropKind.Roll).Select(drop => drop.Item).ToHashSet();
        var found = new Dictionary<uint, uint>();
        foreach (var recipe in Service.Data.GetExcelSheet<Recipe>())
        {
            if (recipe.ItemResult.RowId == 0)
                continue;
            foreach (var ingredient in recipe.Ingredient)
            {
                if (rolls.Contains(ingredient.RowId))
                    found.TryAdd(ingredient.RowId, recipe.ItemResult.RowId);
            }
        }

        return found;
    }

    private void FindPrices()
    {
        try
        {
            var items = Service.Data.GetExcelSheet<Item>();
            var english = Service.Data.GetExcelSheet<Item>(ClientLanguage.English);
            var found = new Dictionary<uint, Price>();
            foreach (var shop in Service.Data.GetExcelSheet<SpecialShop>())
            {
                if (disposed)
                    return;

                // Seasonal event shops are shut outside their event.
                if (shop.RequiredFestival.RowId != 0)
                    continue;

                foreach (var row in shop.Item)
                {
                    var costs = row.ItemCosts.Where(cost => cost.ItemCost.RowId != 0).ToList();
                    if (costs.Count != 1 || costs[0].CurrencyCost == 0 || costs[0].ItemCost.RowId < FirstRealCurrency)
                        continue;

                    // Irregular tomestones expire with each Moogle Treasure Trove.
                    var currency = costs[0].ItemCost.RowId;
                    if (english.GetRowOrDefault(currency) is not { } name
                        || name.Name.ExtractText().StartsWith("Irregular Tomestone", StringComparison.Ordinal))
                        continue;

                    foreach (var received in row.ReceiveItems)
                    {
                        var item = received.Item.RowId;
                        if (item != 0 && !found.ContainsKey(item))
                            found[item] = new Price(currency, items.GetRow(currency).Name.ExtractText(), costs[0].CurrencyCost);
                    }
                }
            }

            pending.Enqueue(() =>
            {
                prices = found;
                foreach (var quarry in quarries.Values)
                    quarry.Price = found.GetValueOrDefault(quarry.Id);
            });
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, "Could not read totem prices from the game files");
        }
    }

    private void IndexItemNames()
    {
        try
        {
            var names = Service.Data.GetExcelSheet<Item>()
                .Where(row => row.RowId != 0 && !row.Name.IsEmpty)
                .Select(row => (row.RowId, row.Name.ExtractText().Trim()))
                .ToList();
            pending.Enqueue(() => ItemNames = names);
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, "Could not read item names");
        }
    }

    private void OnLogout(int type, int code)
    {
        IsReady = false;
        foreach (var quarry in quarries.Values)
            quarry.Owned = false;
        nextRefresh = DateTime.MinValue;
        Revision++;
    }

    private void OnUpdate(IFramework framework)
    {
        while (pending.TryDequeue(out var apply))
        {
            apply();
            Revision++;
        }

        var now = DateTime.UtcNow;
        if (now < nextRefresh || !Service.ClientState.IsLoggedIn || config.Current() is not { } log)
            return;

        nextRefresh = now + RefreshInterval;
        try
        {
            var changed = !IsReady;
            foreach (var quarry in quarries.Values)
            {
                var owned = ReadOwned(quarry);
                if (owned == quarry.Owned)
                    continue;

                quarry.Owned = owned;
                changed = true;
                if (owned && log.Items.GetValueOrDefault(quarry.Id) is { FoundUtc: null } item && item.Tracked + item.Adjusted > 0)
                    OwnedElsewhere?.Invoke(quarry);
            }

            IsReady = true;
            if (changed)
                Revision++;
        }
        catch (Exception ex)
        {
            // Back off, so a broken read after a game patch cannot fill the log.
            nextRefresh = now.AddMinutes(5);
            Service.Log.Error(ex, "Could not read which items are unlocked");
        }
    }

    public void Dispose()
    {
        disposed = true;
        Service.Framework.Update -= OnUpdate;
        Service.ClientState.Logout -= OnLogout;
    }
}
