using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Rarity.Core;
using Rarity.Services;

namespace Rarity.Windows;

/// <summary>Asks once per duty how often it was cleared before the plugin was installed.</summary>
internal sealed class AskWindow : Window
{
    private readonly Configuration config;
    private readonly Tracker tracker;
    private uint duty;
    private ulong character;
    private int clears;

    public AskWindow(Configuration config, Tracker tracker)
        : base("Rarity###RarityAsk", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing)
    {
        this.config = config;
        this.tracker = tracker;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        AllowPinning = false;
        AllowClickthrough = false;
        Position = new Vector2(60, 230);
        PositionCondition = ImGuiCond.FirstUseEver;
    }

    public void Ask(uint about)
    {
        duty = about;
        character = Service.PlayerState.ContentId;
        clears = 0;
        WindowName = $"{Voice.AskTitle(config.Dramatic)}###RarityAsk";
        IsOpen = true;
    }

    public override bool DrawConditions() =>
        Service.PlayerState.ContentId == character
        && !Service.Condition.Any(
            ConditionFlag.InCombat,
            ConditionFlag.BetweenAreas,
            ConditionFlag.BetweenAreas51,
            ConditionFlag.WatchingCutscene,
            ConditionFlag.OccupiedInCutSceneEvent);

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

    public override void Draw()
    {
        ImGui.Text($"How many times had you cleared {Catalog.DutyName(duty)} before you installed this plugin?");
        ImGui.TextColored(Theme.Muted, "A guess is fine. You can change it later in the hunt's details.");

        ImGui.SetNextItemWidth(140 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt("##clears", ref clears, 1, 10))
            clears = Math.Clamp(clears, 0, 9999);

        ImGui.SameLine();
        if (ImGui.Button("Save"))
            Answer(clears);
        ImGui.SameLine();
        if (ImGui.Button("Start from zero"))
            Answer(0);
        ImGui.SameLine();
        if (ImGui.Button("Ask me next time"))
            IsOpen = false;
    }

    private void Answer(int value)
    {
        tracker.SetEarlierClears(duty, value);
        IsOpen = false;
    }
}
