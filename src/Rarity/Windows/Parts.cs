using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Rarity.Core;
using Rarity.Services;

namespace Rarity.Windows;

/// <summary>Pieces shared by several windows.</summary>
internal static class Parts
{
    public static string KindName(DropKind kind) => kind switch
    {
        DropKind.Mount => "Mount",
        DropKind.Minion => "Minion",
        DropKind.Card => "Triple Triad card",
        DropKind.Roll => "Orchestrion roll",
        _ => "Other",
    };

    public static string KindPlural(DropKind kind) => kind switch
    {
        DropKind.Mount => "Mounts",
        DropKind.Minion => "Minions",
        DropKind.Card => "Triple Triad cards",
        DropKind.Roll => "Orchestrion rolls",
        _ => "Hairstyles, glasses and other",
    };

    public static void Icon(uint iconId, float size, float alpha = 1)
    {
        var dimensions = new Vector2(size);
        if (Service.Textures.TryGetFromGameIcon(new GameIconLookup(iconId), out var texture)
            && texture.GetWrapOrDefault() is { } wrap)
            ImGui.Image(wrap.Handle, dimensions, Vector2.Zero, Vector2.One, new Vector4(1, 1, 1, alpha));
        else
            ImGui.Dummy(dimensions);
    }

    public static void IconAt(ImDrawListPtr draw, uint iconId, Vector2 at, float size, float rounding, float alpha = 1)
    {
        if (Service.Textures.TryGetFromGameIcon(new GameIconLookup(iconId), out var texture)
            && texture.GetWrapOrDefault() is { } wrap)
            draw.AddImageRounded(wrap.Handle, at, at + new Vector2(size), Vector2.Zero, Vector2.One, Theme.Pack(Vector4.One, alpha), rounding);
    }

    /// <summary>A small cut gem, drawn from a few flat facets.</summary>
    public static void Gem(ImDrawListPtr draw, Vector2 centre, float size, float alpha = 1)
    {
        Vector2 At(float x, float y) => centre + (new Vector2(x, y) * size);
        uint Shade(float light) => Theme.Pack(Vector4.Lerp(new Vector4(0.36f, 0.22f, 0.66f, 1), new Vector4(0.95f, 0.90f, 1f, 1), light), alpha);

        Vector2 topLeft = At(-0.28f, -0.38f), topRight = At(0.28f, -0.38f);
        Vector2 left = At(-0.5f, -0.1f), innerLeft = At(-0.2f, -0.1f), innerRight = At(0.2f, -0.1f), right = At(0.5f, -0.1f);
        var point = At(0, 0.45f);
        draw.AddTriangleFilled(topLeft, innerLeft, left, Shade(0.62f));
        draw.AddQuadFilled(topLeft, topRight, innerRight, innerLeft, Shade(0.95f));
        draw.AddTriangleFilled(topRight, right, innerRight, Shade(0.45f));
        draw.AddTriangleFilled(left, innerLeft, point, Shade(0.35f));
        draw.AddTriangleFilled(innerLeft, innerRight, point, Shade(0.66f));
        draw.AddTriangleFilled(innerRight, right, point, Shade(0.12f));
    }

    /// <summary>One hunt on one line: icon, name, attempts, luck and totems, filled by luck so far.</summary>
    public static void HuntBar(Catalog catalog, Quarry quarry, ItemStats stats, Vector2 size)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var start = ImGui.GetCursorScreenPos();
        var end = start + size;
        var draw = ImGui.GetWindowDrawList();
        var rounding = 4 * scale;
        ImGui.Dummy(size);

        draw.AddRectFilled(start, end, Theme.Pack(Theme.Surface, 0.9f), rounding);
        var barStart = start + new Vector2(size.Y, 0);
        if (stats.ChanceByNow is { } chance)
        {
            var width = (end.X - barStart.X) * (float)Math.Clamp(chance, 0, 1);
            var colour = Theme.LuckColour(chance);
            draw.AddRectFilledMultiColor(
                barStart,
                new Vector2(barStart.X + width, end.Y),
                Theme.Pack(colour, 0.55f),
                Theme.Pack(colour, 0.95f),
                Theme.Pack(colour, 0.95f),
                Theme.Pack(colour, 0.55f));
        }

        var held = quarry.Price is { } price ? catalog.Bags.Recent(price.Currency) : 0;
        if (quarry.Price is { Amount: > 0 } goal && held > 0)
        {
            var width = (end.X - barStart.X) * Math.Clamp((float)held / goal.Amount, 0, 1);
            draw.AddRectFilled(new Vector2(barStart.X, end.Y - (2 * scale)), new Vector2(barStart.X + width, end.Y), Theme.Pack(Theme.Gold));
        }

        IconAt(draw, quarry.Icon, start, size.Y, rounding);

        var pieces = new List<(string Text, Vector4 Colour)>
        {
            (Tries(stats.Attempts), Theme.Text),
        };
        if (stats.ChanceByNow is { } luck)
            pieces.Add((Voice.Percent(luck), Theme.Text));
        else if (stats.OwnRate is { } own)
            pieces.Add(($"{Voice.Percent(own)} seen", Theme.Text));
        if (quarry.Price is { } cost)
            pieces.Add(($"{held}/{cost.Amount}", Theme.Gold));

        var gap = 10 * scale;
        var textY = start.Y + ((size.Y - ImGui.GetTextLineHeight()) / 2);
        var x = end.X - (8 * scale);
        foreach (var (text, colour) in Enumerable.Reverse(pieces))
        {
            x -= ImGui.CalcTextSize(text).X;
            Shadowed(draw, new Vector2(x, textY), colour, text);
            x -= gap;
        }

        // The name gives way to the numbers when the bar is narrow.
        var nameStart = barStart.X + (6 * scale);
        draw.PushClipRect(new Vector2(nameStart, start.Y), new Vector2(Math.Max(nameStart, x), end.Y), true);
        Shadowed(draw, new Vector2(nameStart, textY), Theme.Text, quarry.Name);
        draw.PopClipRect();
    }

    public static void Shadowed(ImDrawListPtr draw, Vector2 at, Vector4 colour, string text)
    {
        draw.AddText(at + new Vector2(1, 1), Theme.Pack(new Vector4(0, 0, 0, 0.75f), colour.W), text);
        draw.AddText(at, Theme.Pack(colour), text);
    }

    public static string Tries(int count) => count == 1 ? "1 try" : $"{count} tries";

    public static string Span(TimeSpan time) => time.TotalHours >= 1
        ? $"{(int)time.TotalHours}h {time.Minutes}m"
        : time.TotalMinutes >= 1 ? $"{time.Minutes}m {time.Seconds}s" : $"{time.Seconds}s";

    public static void Line(string label, string value, Vector4? colour = null)
    {
        ImGui.TextColored(Theme.Muted, label);
        ImGui.SameLine(150 * ImGuiHelpers.GlobalScale);
        ImGui.TextColored(colour ?? Theme.Text, value);
    }

    public static void Heading(string text)
    {
        ImGui.Dummy(new Vector2(0, 2) * ImGuiHelpers.GlobalScale);
        ImGui.TextColored(Theme.Accent, text);
        ImGui.Separator();
    }
}
