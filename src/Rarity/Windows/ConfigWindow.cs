using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Rarity.Core;
using Rarity.Services;

namespace Rarity.Windows;

internal sealed class ConfigWindow : Window
{
    private readonly Configuration config;
    private readonly Catalog catalog;
    private readonly Action preview;

    public ConfigWindow(Configuration config, Catalog catalog, Action preview)
        : base("Rarity settings###RarityConfig")
    {
        this.config = config;
        this.catalog = catalog;
        this.preview = preview;
        Size = new Vector2(460, 480);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

    public override void Draw()
    {
        using var tabs = ImRaii.TabBar("##tabs");
        if (!tabs)
            return;

        using (var tab = ImRaii.TabItem("Bar"))
        {
            if (tab)
                DrawBar();
        }

        using (var tab = ImRaii.TabItem("Drops"))
        {
            if (tab)
                DrawFound();
        }

        using (var tab = ImRaii.TabItem("Hunting"))
        {
            if (tab)
                DrawHunting();
        }

        using (var tab = ImRaii.TabItem("About"))
        {
            if (tab)
                DrawAbout();
        }
    }

    private void DrawBar()
    {
        Toggle("Show the bar", config.BarEnabled, v => config.BarEnabled = v);
        Toggle("Lock position", config.BarLocked, v => config.BarLocked = v);
        Toggle("Click through it", config.BarClickThrough, v => config.BarClickThrough = v);
        ImGui.Separator();
        Toggle("Hide in combat", config.BarHideInCombat, v => config.BarHideInCombat = v);
        Toggle("Hide in cutscenes", config.BarHideInCutscenes, v => config.BarHideInCutscenes = v);
        Toggle("Hide in duties with nothing I need", config.BarHideInUselessDuties, v => config.BarHideInUselessDuties = v);
        ImGui.Separator();
        Slide("Width", config.BarWidth, 220, 700, v => config.BarWidth = v);
        Slide("Rows", config.BarRows, 1, 8, v => config.BarRows = v);
        Slide("Background, %", (int)MathF.Round(config.BarOpacity * 100), 0, 100, v => config.BarOpacity = v / 100f);
    }

    private void DrawFound()
    {
        Toggle("Show the banner", config.PopupOnFound, v => config.PopupOnFound = v);
        Toggle("Say it in chat", config.ChatOnFound, v => config.ChatOnFound = v);
        Slide("Sound, 0 for none", config.SoundOnFound, 0, 16, v => config.SoundOnFound = v);
        if (ImGui.Button("Try it"))
            preview();
        ImGui.Separator();
        Toggle("Say in chat when I lose a roll", config.ChatOnLost, v => config.ChatOnLost = v);
        ImGui.TextColored(Theme.Muted, "Only you can see these messages.");
        ImGui.Separator();
        Toggle("Dramatic messages", config.Dramatic, v => config.Dramatic = v);
    }

    private void DrawHunting()
    {
        ImGui.TextColored(Theme.Accent, "What to hunt");
        foreach (var kind in Enum.GetValues<DropKind>())
        {
            Toggle(Parts.KindPlural(kind), !config.IgnoredKinds.Contains(kind), wanted =>
            {
                if (wanted)
                    config.IgnoredKinds.Remove(kind);
                else
                    config.IgnoredKinds.Add(kind);
                catalog.Touch();
            });
        }

        ImGui.Separator();
        Toggle("Ask about earlier clears", config.AskBefore, v => config.AskBefore = v);
        using (ImRaii.PushColor(ImGuiCol.Text, Theme.Muted))
            ImGui.TextWrapped("Asks once per duty: straight away for mounts, and on the second visit for everything else.");
    }

    private void DrawAbout()
    {
        ImGui.TextWrapped("Rarity counts clears and drops by reading what the game shows you. It never rolls, clicks or sends anything, and your counts stay on this PC.");
        ImGui.Dummy(new Vector2(0, 4) * ImGuiHelpers.GlobalScale);
        ImGui.TextWrapped($"Square Enix does not publish drop rates. The estimates are counts of real chests logged by players through Tracky and shared by XIVStats (xivstats.com), as of {catalog.DataDate}. Luck assumes everyone rolls the same way, and that today's rates also applied to your older clears.");
        ImGui.Dummy(new Vector2(0, 4) * ImGuiHelpers.GlobalScale);
        ImGui.TextWrapped("Inspired by the World of Warcraft addon Rarity. The dramatics are a fond nod to a certain fashion designer. This plugin is not connected to either of them.");
    }

    private void Toggle(string label, bool current, Action<bool> apply)
    {
        if (!ImGui.Checkbox(label, ref current))
            return;

        apply(current);
        config.Save();
    }

    private void Slide(string label, int current, int min, int max, Action<int> apply)
    {
        ImGui.SetNextItemWidth(180 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt(label, ref current, min, max))
            apply(Math.Clamp(current, min, max));
        if (ImGui.IsItemDeactivatedAfterEdit())
            config.Save();
    }
}
