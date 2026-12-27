using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Lumina.Excel.Sheets;
using Rarity.Core;
using Rarity.Services;

namespace Rarity.Windows;

/// <summary>Lets the user hunt anything else: any item, from any duty or counted by hand.</summary>
internal sealed class MineTab(Configuration config, Catalog catalog)
{
    private const int MaxResults = 30;

    private readonly List<(uint Id, string Name)> duties = Service.Data.GetExcelSheet<ContentFinderCondition>()
        .Where(row => row.RowId != 0 && !row.Name.IsEmpty)
        .Select(row => (row.RowId, Catalog.DutyName(row.RowId)))
        .OrderBy(entry => entry.Item2)
        .ToList();

    private string itemSearch = string.Empty;
    private string dutySearch = string.Empty;
    private List<(uint Id, string Name)> itemResults = [];
    private (uint Id, string Name)? item;
    private uint duty = Drop.ByHand;
    private double percent;
    private int party = 8;

    public void Draw()
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.TextWrapped("Hunt anything else in the game. Pick a duty and clears are counted for you, or count by hand for FATEs, fish and the rest until those are built in.");

        Parts.Heading("Add an item");
        DrawItemPicker(scale);
        DrawDutyPicker(scale);

        ImGui.SetNextItemWidth(120 * scale);
        if (ImGui.InputDouble("Drop rate in %, or 0 if you don't know", ref percent, 0, 0, "%.2f"))
            percent = Math.Clamp(percent, 0, 100);
        ImGui.SetNextItemWidth(120 * scale);
        if (ImGui.SliderInt("People rolling for it", ref party, 1, 8))
            party = Math.Clamp(party, 1, 8);

        var known = item is { } picked && catalog.Find(picked.Id)?.Sources.Any(source => source.Duty == duty) == true;
        using (ImRaii.Disabled(item is null || known))
        {
            if (ImGui.Button("Start hunting it") && item is { } chosen)
            {
                config.CustomDrops.Add(new CustomDrop { Item = chosen.Id, Duty = duty, Rate = percent / 100, Party = duty == Drop.ByHand ? 1 : party });
                config.Save();
                catalog.Rebuild();
                item = null;
                itemSearch = string.Empty;
                itemResults = [];
                percent = 0;
            }
        }

        if (known)
        {
            ImGui.SameLine();
            ImGui.TextColored(Theme.Gold, "Already on the list");
        }

        Parts.Heading("Your own items");
        if (config.CustomDrops.Count == 0)
            ImGui.TextColored(Theme.Muted, "None yet.");

        using var child = ImRaii.Child("##mine");
        if (!child)
            return;

        // Copied, because removing one changes the list.
        foreach (var entry in config.CustomDrops.ToList())
        {
            using var id = ImRaii.PushId($"{entry.Duty}:{entry.Item}");
            var quarry = catalog.Find(entry.Item);
            Parts.Icon(quarry?.Icon ?? 0, 28 * scale);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.Text(quarry?.Name ?? $"Item {entry.Item}");
            ImGui.SameLine();
            ImGui.TextColored(Theme.Muted, Catalog.DutyName(entry.Duty));
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove"))
            {
                config.CustomDrops.Remove(entry);
                config.Save();
                catalog.Rebuild();
            }

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Your count is kept, in case you add it again");
        }
    }

    private void DrawItemPicker(float scale)
    {
        ImGui.SetNextItemWidth(320 * scale);
        using var combo = ImRaii.Combo("Item", item?.Name ?? "Choose an item");
        if (!combo)
            return;

        if (catalog.ItemNames is not { } names)
        {
            ImGui.TextColored(Theme.Muted, "Reading item names...");
            return;
        }

        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##itemsearch", "At least 3 letters, or an item number", ref itemSearch, 100))
        {
            var text = itemSearch.Trim();
            itemResults = uint.TryParse(text, out var number)
                ? names.Where(entry => entry.Id == number).ToList()
                : text.Length < 3
                    ? []
                    : names.Where(entry => entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(entry => !entry.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                        .ThenBy(entry => entry.Name.Length)
                        .Take(MaxResults)
                        .ToList();
        }

        foreach (var entry in itemResults)
        {
            if (ImGui.Selectable($"{entry.Name}##{entry.Id}", item?.Id == entry.Id))
                item = entry;
        }
    }

    private void DrawDutyPicker(float scale)
    {
        ImGui.SetNextItemWidth(320 * scale);
        using var combo = ImRaii.Combo("Where", Catalog.DutyName(duty));
        if (!combo)
            return;

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##dutysearch", "Search duties", ref dutySearch, 100);
        if (ImGui.Selectable(Catalog.DutyName(Drop.ByHand), duty == Drop.ByHand))
            duty = Drop.ByHand;

        var text = dutySearch.Trim();
        foreach (var entry in duties.Where(entry => entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(MaxResults))
        {
            if (ImGui.Selectable($"{entry.Name}##{entry.Id}", duty == entry.Id))
                duty = entry.Id;
        }
    }
}
