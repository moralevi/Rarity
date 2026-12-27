using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace Rarity.Windows;

/// <summary>One small dark palette with an amethyst accent, pushed around each window so other plugins are not affected.</summary>
internal static class Theme
{
    public static readonly Vector4 Text = Rgb(0xECE9F1);
    public static readonly Vector4 Muted = Rgb(0xA29DB0);
    public static readonly Vector4 Accent = Rgb(0xBFA2FF);
    public static readonly Vector4 Good = Rgb(0x7FD6A4);
    public static readonly Vector4 Gold = Rgb(0xF2C177);
    public static readonly Vector4 Background = Rgb(0x17151D);
    public static readonly Vector4 Surface = Rgb(0x242030);

    private static readonly Vector4 SurfaceHover = Rgb(0x322C42);
    private static readonly Vector4 SurfaceActive = Rgb(0x433A5A);

    private static readonly (ImGuiCol Slot, Vector4 Colour)[] Colours =
    [
        (ImGuiCol.Text, Text),
        (ImGuiCol.TextDisabled, Muted),
        (ImGuiCol.WindowBg, Background),
        (ImGuiCol.PopupBg, Background),
        (ImGuiCol.ChildBg, Vector4.Zero),
        (ImGuiCol.Border, SurfaceHover),
        (ImGuiCol.Separator, SurfaceHover),
        (ImGuiCol.TitleBg, Background),
        (ImGuiCol.TitleBgActive, Surface),
        (ImGuiCol.TitleBgCollapsed, Background),
        (ImGuiCol.FrameBg, Surface),
        (ImGuiCol.FrameBgHovered, SurfaceHover),
        (ImGuiCol.FrameBgActive, SurfaceActive),
        (ImGuiCol.Button, Surface),
        (ImGuiCol.ButtonHovered, SurfaceHover),
        (ImGuiCol.ButtonActive, SurfaceActive),
        (ImGuiCol.Header, Surface),
        (ImGuiCol.HeaderHovered, SurfaceHover),
        (ImGuiCol.HeaderActive, SurfaceActive),
        (ImGuiCol.Tab, Background),
        (ImGuiCol.TabHovered, SurfaceHover),
        (ImGuiCol.TabActive, SurfaceActive),
        (ImGuiCol.TabUnfocused, Background),
        (ImGuiCol.TabUnfocusedActive, Surface),
        (ImGuiCol.CheckMark, Accent),
        (ImGuiCol.SliderGrab, Accent),
        (ImGuiCol.SliderGrabActive, Accent),
        (ImGuiCol.ScrollbarBg, Vector4.Zero),
        (ImGuiCol.ScrollbarGrab, SurfaceHover),
    ];

    private const int VarCount = 6;

    public static void Push()
    {
        var scale = ImGuiHelpers.GlobalScale;
        foreach (var (slot, colour) in Colours)
            ImGui.PushStyleColor(slot, colour);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 6 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 4 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 4 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 4 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 4 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 6) * scale);
    }

    public static void Pop()
    {
        ImGui.PopStyleVar(VarCount);
        ImGui.PopStyleColor(Colours.Length);
    }

    public static uint Pack(Vector4 colour, float alpha = 1) =>
        ImGui.ColorConvertFloat4ToU32(colour with { W = colour.W * alpha });

    /// <summary>Green while you are early, violet around the average, rose once most players would have it.</summary>
    public static Vector4 LuckColour(double chance)
    {
        var early = Rgb(0x4E9C7C);
        var middle = Rgb(0x8E6FD8);
        var late = Rgb(0xC2557E);
        var t = (float)Math.Clamp(chance, 0, 1);
        return t < 0.5f ? Vector4.Lerp(early, middle, t * 2) : Vector4.Lerp(middle, late, (t - 0.5f) * 2);
    }

    private static Vector4 Rgb(uint hex) =>
        new(((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f, 1f);
}
