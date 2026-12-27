using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Rarity.Services;

namespace Rarity.Windows;

internal sealed class MainWindow : Window
{
    private readonly Tracker tracker;
    private readonly HuntsTab hunts;
    private readonly NextTab next;
    private readonly MineTab mine;
    private bool jumpToHunts;

    public MainWindow(Configuration config, Catalog catalog, Tracker tracker, Action openConfig)
        : base("Rarity###RarityMain")
    {
        this.tracker = tracker;
        hunts = new HuntsTab(config, catalog, tracker);
        next = new NextTab(config, catalog, OpenHunt);
        mine = new MineTab(config, catalog);

        Size = new Vector2(820, 580);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(620, 380),
            MaximumSize = new Vector2(4000, 4000),
        };
        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            IconOffset = new Vector2(2, 1),
            Click = _ => openConfig(),
            ShowTooltip = () => ImGui.SetTooltip("Settings"),
        });
    }

    public void OpenHunt(uint? item)
    {
        if (item is { } id)
        {
            hunts.Select(id);
            jumpToHunts = true;
        }

        IsOpen = true;
    }

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

    public override void Draw()
    {
        if (!tracker.IsLootReadable)
            ImGui.TextColored(Theme.Gold, "The loot window can't be read since the last game patch. Clears still count, but drops you lose do not.");

        using var tabs = ImRaii.TabBar("##tabs");
        if (!tabs)
            return;

        var flags = jumpToHunts ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        jumpToHunts = false;
        using (var tab = ImRaii.TabItem("Hunts", flags))
        {
            if (tab)
                hunts.Draw();
        }

        using (var tab = ImRaii.TabItem("Next up"))
        {
            if (tab)
                next.Draw();
        }

        using (var tab = ImRaii.TabItem("My items"))
        {
            if (tab)
                mine.Draw();
        }
    }
}
