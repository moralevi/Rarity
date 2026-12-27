using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Rarity.Core;
using Rarity.Services;

namespace Rarity.Windows;

/// <summary>The small bar that stays on screen. Shows what drops here, or what you hunted last.</summary>
internal sealed class BarWindow : Window
{
    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar
        | ImGuiWindowFlags.NoScrollbar
        | ImGuiWindowFlags.NoScrollWithMouse
        | ImGuiWindowFlags.NoCollapse
        | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoFocusOnAppearing
        | ImGuiWindowFlags.NoNav;

    private readonly Configuration config;
    private readonly Catalog catalog;
    private readonly Tracker tracker;
    private readonly Action<uint?> openMain;
    private readonly Action openConfig;
    private List<Quarry> shown = [];
    private int hiddenCount;

    public BarWindow(Configuration config, Catalog catalog, Tracker tracker, Action<uint?> openMain, Action openConfig)
        : base("###RarityBar", BaseFlags)
    {
        this.config = config;
        this.catalog = catalog;
        this.tracker = tracker;
        this.openMain = openMain;
        this.openConfig = openConfig;

        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
        AllowPinning = false;
        AllowClickthrough = false;
        Position = new Vector2(60, 160);
        PositionCondition = ImGuiCond.FirstUseEver;
    }

    public override bool DrawConditions()
    {
        if (!config.BarEnabled || !catalog.IsReady || config.Current() is not { } log)
            return false;

        var condition = Service.Condition;
        if (condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51))
            return false;
        if (config.BarHideInCutscenes
            && condition.Any(ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78, ConditionFlag.OccupiedInCutSceneEvent))
            return false;
        if (config.BarHideInCombat && condition[ConditionFlag.InCombat])
            return false;

        var here = tracker.CurrentDuty == 0 ? [] : Order(catalog.WantedIn(tracker.CurrentDuty)).ToList();
        if (tracker.CurrentDuty != 0 && here.Count == 0 && config.BarHideInUselessDuties)
            return false;

        var all = here.Count > 0 ? here : LastHunted(log);
        shown = all.Take(config.BarRows).ToList();
        hiddenCount = all.Count - shown.Count;
        return true;
    }

    private static IEnumerable<Quarry> Order(IEnumerable<Quarry> quarries) => quarries.OrderBy(q => q.Kind).ThenBy(q => q.Name);

    private List<Quarry> LastHunted(CharacterLog log)
    {
        var last = Order(catalog.WantedIn(log.LastDuty)).ToList();
        if (last.Count > 0)
            return last;

        // Everything from the last duty is found, so fall back to whatever was tried most recently.
        return catalog.All
            .Where(quarry => catalog.IsWanted(quarry) && log.Items.GetValueOrDefault(quarry.Id) is { } item && item.LastTryUtc != default)
            .OrderByDescending(quarry => log.Items[quarry.Id].LastTryUtc)
            .Take(1)
            .ToList();
    }

    public override void PreDraw()
    {
        Flags = BaseFlags;
        if (config.BarLocked)
            Flags |= ImGuiWindowFlags.NoMove;
        if (config.BarClickThrough)
            Flags |= ImGuiWindowFlags.NoInputs;
        BgAlpha = config.BarOpacity;
        Theme.Push();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6, 6) * ImGuiHelpers.GlobalScale);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar();
        Theme.Pop();
    }

    public override void Draw()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(config.BarWidth * scale, Math.Max(26 * scale, ImGui.GetTextLineHeight() + (8 * scale)));
        if (shown.Count == 0)
        {
            var start = ImGui.GetCursorScreenPos();
            ImGui.Dummy(size);
            var draw = ImGui.GetWindowDrawList();
            Parts.Gem(draw, start + new Vector2(size.Y / 2), size.Y * 0.7f);
            Parts.Shadowed(draw, start + new Vector2(size.Y + (6 * scale), (size.Y - ImGui.GetTextLineHeight()) / 2), Theme.Muted, Voice.EmptyBar(config.Dramatic));
        }

        foreach (var quarry in shown)
        {
            using var id = ImRaii.PushId((int)quarry.Id);
            var stats = catalog.Stats(quarry);
            Parts.HuntBar(catalog, quarry, stats, size);
            var hovered = ImGui.IsItemHovered();
            DrawMenu(quarry);
            if (!hovered)
                continue;

            DrawTooltip(quarry, stats);
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                openMain(quarry.Id);
        }

        if (hiddenCount > 0)
            ImGui.TextColored(Theme.Muted, $"+{hiddenCount} more from here");
    }

    private void DrawTooltip(Quarry quarry, ItemStats stats)
    {
        using var tooltip = ImRaii.Tooltip();
        ImGui.TextColored(Theme.Accent, quarry.Name);
        ImGui.Text($"{stats.Attempts} {(stats.Attempts == 1 ? "attempt" : "attempts")}");
        if (stats.ChanceByNow is { } chance)
            ImGui.Text($"Estimated: {Voice.Percent(chance)} of players would have it by now");
        var seen = config.Current()?.Items.GetValueOrDefault(quarry.Id)?.Seen ?? 0;
        if (stats.Tracked > 0)
            ImGui.Text($"Your runs: it dropped {seen} of {stats.Tracked} times");
        if (Voice.Mood(config.Dramatic, stats) is { } mood)
            ImGui.TextColored(Theme.Muted, mood);
        ImGui.TextColored(Theme.Muted, "Double-click for details, right-click for options");
    }

    private void DrawMenu(Quarry quarry)
    {
        using var popup = ImRaii.ContextPopupItem("##menu");
        if (!popup.Success || config.Current() is not { } log)
            return;

        if (ImGui.MenuItem("Add an attempt"))
            Adjust(log, quarry, 1);
        if (ImGui.MenuItem("Take one away"))
            Adjust(log, quarry, -1);
        ImGui.Separator();
        if (ImGui.MenuItem("Stop hunting this"))
        {
            log.Item(quarry.Id).Hidden = true;
            config.Save();
            catalog.Touch();
        }

        if (ImGui.MenuItem(config.BarLocked ? "Unlock the bar" : "Lock the bar"))
        {
            config.BarLocked = !config.BarLocked;
            config.Save();
        }

        if (ImGui.MenuItem("Settings"))
            openConfig();
    }

    private void Adjust(CharacterLog log, Quarry quarry, int by)
    {
        if (by < 0 && catalog.Stats(quarry).Attempts == 0)
            return;

        var item = log.Item(quarry.Id);
        item.Adjusted += by;
        if (by > 0)
            item.LastTryUtc = DateTime.UtcNow;
        config.Save();
        catalog.Touch();
    }
}
