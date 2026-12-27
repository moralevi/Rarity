using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Rarity.Core;
using Rarity.Services;

namespace Rarity.Windows;

/// <summary>Suggests which duty to farm next, and which items can nearly be bought instead.</summary>
internal sealed class NextTab(Configuration config, Catalog catalog, Action<uint?> openHunt)
{
    private const int MaxRows = 40;
    private const double NearlyThere = 0.6;

    private List<PlanRow> rows = [];
    private int locked;
    private int seenRevision = -1;
    private DateTime nextRefresh;

    public void Draw()
    {
        if (!catalog.IsReady || config.Current() is not { } log)
        {
            ImGui.TextColored(Theme.Muted, "Log in to a character to see suggestions.");
            return;
        }

        // Unlocking a duty is not announced anywhere, so look again now and then.
        var changed = seenRevision != catalog.Revision || DateTime.UtcNow >= nextRefresh;
        var alone = config.PlanAlone;
        if (ImGui.Checkbox("I clear these alone", ref alone))
        {
            config.PlanAlone = alone;
            config.Save();
            changed = true;
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Nobody to roll against, for older duties you can solo with an unrestricted party");

        ImGui.SameLine();
        var mounts = config.PlanMountsOnly;
        if (ImGui.Checkbox("Mounts only", ref mounts))
        {
            config.PlanMountsOnly = mounts;
            config.Save();
            changed = true;
        }

        if (changed)
            Refresh(log);

        using var child = ImRaii.Child("##next");
        if (!child)
            return;

        DrawNearlyThere();

        Parts.Heading("Best chance of something new");
        if (rows.Count == 0)
            ImGui.TextColored(Theme.Muted, "Nothing left to suggest here.");
        foreach (var row in rows.Take(MaxRows))
            DrawRow(row);
        if (locked > 0)
            ImGui.TextColored(Theme.Muted, $"{locked} more {(locked == 1 ? "duty is" : "duties are")} hidden because you have not unlocked {(locked == 1 ? "it" : "them")}.");
    }

    private void Refresh(CharacterLog log)
    {
        seenRevision = catalog.Revision;
        nextRefresh = DateTime.UtcNow.AddSeconds(10);
        var missing = catalog.All
            .Where(quarry => catalog.IsWanted(quarry) && (!config.PlanMountsOnly || quarry.Kind == DropKind.Mount))
            .SelectMany(quarry => quarry.Sources);
        var ranked = Planner.Rank(missing, config.PlanAlone, catalog.Rate, id => log.Duties.GetValueOrDefault(id));
        rows = ranked.Where(row => Catalog.IsDutyUnlocked(row.Duty)).ToList();
        locked = ranked.Count - rows.Count;
    }

    private void DrawNearlyThere()
    {
        var close = catalog.All
            .Where(quarry => quarry.Price is { Amount: > 0 } && catalog.IsWanted(quarry))
            .Select(quarry => (Quarry: quarry, Held: catalog.Bags.Recent(quarry.Price!.Currency), Price: quarry.Price!))
            .Where(entry => (double)entry.Held / entry.Price.Amount >= NearlyThere)
            .OrderByDescending(entry => (double)entry.Held / entry.Price.Amount)
            .ToList();
        if (close.Count == 0)
            return;

        Parts.Heading("Nearly paid for");
        foreach (var (quarry, held, price) in close)
        {
            using var id = ImRaii.PushId((int)quarry.Id);
            Parts.Icon(quarry.Icon, 28 * ImGuiHelpers.GlobalScale);
            if (ImGui.IsItemClicked())
                openHunt(quarry.Id);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.Text(quarry.Name);
            ImGui.SameLine();
            ImGui.TextColored(
                Theme.Gold,
                $"{held}/{price.Amount} {price.CurrencyName}{(held >= price.Amount ? ". Go and buy it!" : string.Empty)}");
        }
    }

    private void DrawRow(PlanRow row)
    {
        using var id = ImRaii.PushId((int)row.Duty);
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.Text(Catalog.DutyName(row.Duty));
        ImGui.SameLine();
        ImGui.TextColored(Theme.Accent, $"{Voice.Percent(row.Chance)} a clear");
        if (row.PerHour is { } perHour && row.AverageClear is { } average)
        {
            ImGui.SameLine();
            ImGui.TextColored(Theme.Muted, $"about {perHour:0.0#} new things an hour at your {Parts.Span(average)} a clear");
        }

        foreach (var item in row.Items)
        {
            if (catalog.Find(item.Item) is not { } quarry)
                continue;

            using var itemId = ImRaii.PushId((int)item.Item);
            Parts.Icon(quarry.Icon, 32 * scale);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{quarry.Name}\n{(item.Chance > 0 ? $"{Voice.Percent(item.Chance)} a clear" : "Unknown chance")}");
            if (ImGui.IsItemClicked())
                openHunt(quarry.Id);
            ImGui.SameLine();
        }

        ImGui.NewLine();
        ImGui.Dummy(new Vector2(0, 2) * scale);
    }
}
