using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Rarity.Core;
using Rarity.Services;

namespace Rarity.Windows;

/// <summary>The achievement-style banner. It takes no clicks and leaves by itself.</summary>
internal sealed class FoundWindow : Window
{
    private const float Duration = 8f;
    private const float FadeIn = 0.45f;
    private const float FadeOut = 0.8f;

    private readonly Queue<(Quarry Quarry, string Title, string Detail)> queue = [];
    private readonly Configuration config;
    private DateTime started;

    public FoundWindow(Configuration config)
        : base(
            "###RarityFound",
            ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove)
    {
        this.config = config;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        DisableFadeInFadeOut = true;
        ShowCloseButton = false;
        AllowPinning = false;
        AllowClickthrough = false;
        ForceMainWindow = true;
    }

    public void Show(Quarry quarry, ItemStats stats, bool certain)
    {
        queue.Enqueue((quarry, Voice.FoundTitle(config.Dramatic, stats, certain), Voice.FoundDetail(stats, certain)));
        if (IsOpen)
            return;

        started = DateTime.UtcNow;
        IsOpen = true;
    }

    private static Vector2 Box => new Vector2(480, 96) * ImGuiHelpers.GlobalScale;

    public override void PreDraw()
    {
        var viewport = ImGuiHelpers.MainViewport;
        ImGui.SetNextWindowSize(Box);
        ImGui.SetNextWindowPos(new Vector2(viewport.Pos.X + ((viewport.Size.X - Box.X) / 2), viewport.Pos.Y + (viewport.Size.Y * 0.16f)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
    }

    public override void PostDraw() => ImGui.PopStyleVar();

    public override void Draw()
    {
        var age = (float)(DateTime.UtcNow - started).TotalSeconds;
        if (age >= Duration)
        {
            queue.Dequeue();
            started = DateTime.UtcNow;
            age = 0;
        }

        if (!queue.TryPeek(out var current))
        {
            IsOpen = false;
            return;
        }

        var scale = ImGuiHelpers.GlobalScale;
        var alpha = Math.Clamp(Math.Min(age / FadeIn, (Duration - age) / FadeOut), 0, 1);
        var slide = (1 - EaseOut(Math.Clamp(age / FadeIn, 0, 1))) * -24 * scale;
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetWindowPos() + new Vector2(0, slide);
        var end = start + Box;
        var rounding = 10 * scale;

        draw.AddRectFilled(start, end, Theme.Pack(Theme.Background, 0.96f * alpha), rounding);
        draw.AddRect(start, end, Theme.Pack(Theme.Accent, 0.9f * alpha), rounding, ImDrawFlags.None, 2 * scale);

        var icon = 64 * scale;
        var iconAt = start + new Vector2(16 * scale, (Box.Y - icon) / 2);
        Parts.IconAt(draw, current.Quarry.Icon, iconAt, icon, 8 * scale, alpha);

        // A few gems drift up beside the banner's edge while it is on screen.
        for (var i = 0; i < 5; i++)
        {
            var phase = ((age * 0.35f) + (i * 0.2f)) % 1f;
            var at = new Vector2(end.X - ((18 + (i * 17)) * scale), end.Y - (phase * Box.Y));
            Parts.Gem(draw, at, (9 + (i % 3 * 3)) * scale, alpha * MathF.Sin(phase * MathF.PI) * 0.8f);
        }

        var textX = iconAt.X + icon + (16 * scale);
        var line = ImGui.GetTextLineHeight() + (5 * scale);
        var textY = start.Y + ((Box.Y - (line * 3)) / 2);
        draw.PushClipRect(start, new Vector2(end.X - (12 * scale), end.Y), true);
        Parts.Shadowed(draw, new Vector2(textX, textY), Theme.Accent with { W = alpha }, current.Title);
        Parts.Shadowed(draw, new Vector2(textX, textY + line), Theme.Text with { W = alpha }, current.Quarry.Name);
        Parts.Shadowed(draw, new Vector2(textX, textY + (line * 2)), Theme.Muted with { W = alpha }, current.Detail);
        draw.PopClipRect();
    }

    private static float EaseOut(float t) => 1 - MathF.Pow(1 - t, 3);
}
