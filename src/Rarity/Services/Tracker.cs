using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.DutyState;
using Dalamud.Plugin.Services;
using Rarity.Core;
using Rarity.Game;

namespace Rarity.Services;

/// <summary>Watches duties and turns what happens in them into counts.</summary>
internal sealed class Tracker : IDisposable
{
    /// <summary>How long to keep looking in the bags after leaving, for a roll won at the last second.</summary>
    private static readonly TimeSpan LootGrace = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan SlowInterval = TimeSpan.FromMilliseconds(250);

    private readonly Configuration config;
    private readonly Catalog catalog;
    private readonly LootReader loot = new();
    private readonly List<(LootReader.Slot Slot, LootSighting Sighting)> window = [];
    private readonly HashSet<LootReader.Slot> slotsThisRun = [];
    private readonly Dictionary<uint, long> heldAtStart = [];
    private HashSet<LootReader.Slot> slotsLastRun = [];
    private DutyRun? run;
    private ulong runCharacter;
    private CharacterLog? runLog;
    private DateTime? leftAt;
    private DateTime nextSlow = DateTime.MinValue;

    public Tracker(Configuration config, Catalog catalog)
    {
        this.config = config;
        this.catalog = catalog;
        Service.Framework.Update += OnUpdate;
        Service.DutyState.DutyWiped += OnWiped;
        Service.DutyState.DutyCompleted += OnCompleted;
        catalog.OwnedElsewhere += OnOwnedElsewhere;
    }

    /// <summary>An item dropped and is now yours.</summary>
    public event Action<Quarry, ItemStats>? Found;

    /// <summary>An item dropped and went to someone else.</summary>
    public event Action<Quarry, ItemStats>? Lost;

    /// <summary>The user is farming a duty and has not said how often they cleared it before.</summary>
    public event Action<uint>? AskAbout;

    /// <summary>The duty the character is standing in, or 0.</summary>
    public uint CurrentDuty { get; private set; }

    public bool IsLootReadable => loot.IsReadable;

    private void OnUpdate(IFramework framework)
    {
        var log = config.Current();
        if (!Service.ClientState.IsLoggedIn || log is null)
        {
            Finish(DateTime.UtcNow);
            CurrentDuty = 0;
            return;
        }

        var now = DateTime.UtcNow;
        if (run is not null && Service.PlayerState.ContentId != runCharacter)
            Finish(now);

        CurrentDuty = Service.DutyState.ContentFinderCondition.RowId;
        if (run is not null && CurrentDuty != run.Duty)
            leftAt ??= now;
        else if (run is not null)
            leftAt = null;

        // Owned states must be known first, or the plugin would hunt things you already have.
        if (CurrentDuty != 0 && CurrentDuty != run?.Duty && catalog.IsReady && catalog.Knows(CurrentDuty)
            && !IsLoading && !Service.Condition[ConditionFlag.DutyRecorderPlayback])
        {
            Finish(now);
            Begin(CurrentDuty, log, now);
        }

        if (run is null)
            return;

        if (leftAt is null)
            ReadLoot();
        if (now >= nextSlow)
        {
            nextSlow = now + SlowInterval;
            if (leftAt is null)
                run.SeeParty(Service.Party.Length);
            LookInBags(now);
        }

        if (leftAt is { } left && now - left > LootGrace && !IsLoading)
            Finish(now);
    }

    private static bool IsLoading => Service.Condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51);

    private void Begin(uint duty, CharacterLog log, DateTime now)
    {
        var wanted = catalog.WantedIn(duty).ToList();
        log.Name = Service.PlayerState.CharacterName;
        run = new DutyRun(duty, now, wanted.SelectMany(quarry => quarry.Sources), log);
        runLog = log;
        runCharacter = Service.PlayerState.ContentId;
        leftAt = null;
        slotsThisRun.Clear();
        heldAtStart.Clear();
        foreach (var quarry in wanted)
            heldAtStart[quarry.Id] = catalog.Bags.Count(quarry.Id);

        // A mount is always worth asking about. Anything else waits for a second visit, or every roulette would ask.
        var history = log.Duty(duty);
        if (config.AskBefore && !history.Asked
            && (history.Clears > 0 && wanted.Count > 0 || wanted.Any(quarry => quarry.Custom || quarry.Kind == DropKind.Mount)))
            AskAbout?.Invoke(duty);
        config.Save();
    }

    private void ReadLoot()
    {
        loot.Read(window);
        foreach (var (slot, sighting) in window)
        {
            // Left over from the previous duty.
            if (slotsLastRun.Contains(slot))
                continue;

            slotsThisRun.Add(slot);
            if (run!.See(sighting))
            {
                config.Save();
                catalog.Touch();
            }
        }
    }

    private void LookInBags(DateTime now)
    {
        foreach (var item in run!.Hunting.ToList())
        {
            if (catalog.Find(item) is not { } quarry)
                continue;

            var gained = catalog.Bags.Count(item) > heldAtStart.GetValueOrDefault(item);
            if (!gained && !catalog.ReadOwned(quarry))
                continue;

            if (!run.Found(item, now))
                continue;

            quarry.Owned = !Catalog.IsRepeatable(quarry);
            var stats = catalog.Stats(quarry);
            runLog!.Item(item).FoundOnTry = stats.Attempts;
            config.Save();
            catalog.Touch();
            Found?.Invoke(quarry, stats);
        }
    }

    private void OnWiped(IDutyStateEventArgs args)
    {
        if (run is null || leftAt is not null)
            return;

        run.Wipe();
        config.Save();
        catalog.Touch();
    }

    private void OnCompleted(IDutyStateEventArgs args)
    {
        if (run is null || leftAt is not null)
            return;

        run.SeeParty(Service.Party.Length);
        run.Complete(DateTime.UtcNow);
        config.Save();
        catalog.Touch();
    }

    private void Finish(DateTime now)
    {
        if (run is not { } ended)
            return;

        run = null;
        runLog = null;
        var summary = ended.Finish(leftAt ?? now, loot.IsReadable);
        leftAt = null;
        slotsLastRun = [.. slotsThisRun];
        config.Save();
        catalog.Touch();

        if (runCharacter != Service.PlayerState.ContentId)
            return;

        foreach (var quarry in summary.Lost.Select(catalog.Find).OfType<Quarry>())
            Lost?.Invoke(quarry, catalog.Stats(quarry));
    }

    /// <summary>Stores how often a duty was cleared before the plugin, and corrects finds that were already counted.</summary>
    public void SetEarlierClears(uint duty, int clears)
    {
        if (config.Current() is not { } log)
            return;

        var history = log.Duty(duty);
        history.Before = Math.Max(0, clears);
        history.Asked = true;
        foreach (var quarry in catalog.DropsIn(duty).Select(drop => catalog.Find(drop.Item)).OfType<Quarry>())
        {
            if (log.Items.GetValueOrDefault(quarry.Id) is { FoundUtc: not null } item)
                item.FoundOnTry = catalog.Stats(quarry).Attempts;
        }

        config.Save();
        catalog.Touch();
    }

    /// <summary>False while earlier clears are unknown, so an attempt number would be a guess.</summary>
    public bool IsCountComplete(Quarry quarry) =>
        config.Current() is { } log
        && quarry.Sources.All(drop => drop.Duty == Drop.ByHand || !log.Duties.TryGetValue(drop.Duty, out var duty) || duty.Asked);

    private void OnOwnedElsewhere(Quarry quarry)
    {
        // A run in progress reports its own finds.
        if (config.Current() is not { } log || run is not null && run.Tracks(quarry.Id))
            return;

        var item = log.Item(quarry.Id);
        item.FoundUtc = DateTime.UtcNow;
        item.FoundElsewhere = true;
        item.FoundOnTry = catalog.Stats(quarry).Attempts;
        config.Save();
    }

    public void Dispose()
    {
        Service.Framework.Update -= OnUpdate;
        Service.DutyState.DutyWiped -= OnWiped;
        Service.DutyState.DutyCompleted -= OnCompleted;
        catalog.OwnedElsewhere -= OnOwnedElsewhere;

        // Unloading mid-duty keeps what was counted, without deciding anything about loot still on the table.
        config.Save();
    }
}
