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

/// <summary>Every hunt in a searchable list, with the numbers for the selected one beside it.</summary>
internal sealed class HuntsTab(Configuration config, Catalog catalog, Tracker tracker)
{
    private enum Show
    {
        OnMyList,
        Missing,
        Cleared,
        Stopped,
        Found,
        Everything,
    }

    private static readonly TimeSpan NoteTime = TimeSpan.FromSeconds(8);

    private List<Quarry> filtered = [];
    private string search = string.Empty;
    private Show show = Show.Missing;
    private DropKind? kind = DropKind.Mount;
    private uint selected;
    private int seenRevision = -1;
    private ulong seenCharacter;
    private bool dirty = true;
    private bool confirmRestart;
    private string note = string.Empty;
    private DateTime noteUntil;

    public void Select(uint item)
    {
        selected = item;
        confirmRestart = false;
    }

    public void Draw()
    {
        if (!catalog.IsReady || config.Current() is not { } log)
        {
            ImGui.TextColored(Theme.Muted, "Log in to a character to see your hunts.");
            return;
        }

        DrawFilters();
        DrawListActions(log);
        Refresh(log);

        var available = ImGui.GetContentRegionAvail();
        using (var list = ImRaii.Child("##list", new Vector2(available.X * 0.5f, 0)))
        {
            if (list)
                DrawList(log);
        }

        ImGui.SameLine();
        using (var details = ImRaii.Child("##details", Vector2.Zero, true))
        {
            if (details)
                DrawDetails(log);
        }
    }

    private void DrawFilters()
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.SetNextItemWidth(220 * scale);
        dirty |= ImGui.InputTextWithHint("##search", "Search items or duties", ref search, 100);

        ImGui.SameLine();
        ImGui.SetNextItemWidth(110 * scale);
        using (var combo = ImRaii.Combo("##show", Label(show)))
        {
            if (combo)
            {
                foreach (var option in Enum.GetValues<Show>())
                {
                    if (ImGui.Selectable(Label(option), option == show))
                    {
                        show = option;
                        dirty = true;
                    }
                }
            }
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(200 * scale);
        using (var combo = ImRaii.Combo("##kind", kind is { } chosen ? Parts.KindPlural(chosen) : "All kinds"))
        {
            if (combo)
            {
                if (ImGui.Selectable("All kinds", kind is null))
                {
                    kind = null;
                    dirty = true;
                }

                foreach (var option in Enum.GetValues<DropKind>())
                {
                    if (ImGui.Selectable(Parts.KindPlural(option), option == kind))
                    {
                        kind = option;
                        dirty = true;
                    }
                }
            }
        }
    }

    private static string Label(Show option) => option == Show.OnMyList ? "On my list" : option.ToString();

    private void DrawListActions(CharacterLog log)
    {
        var showing = catalog.Showing(tracker.CurrentDuty).Select(quarry => quarry.Id).ToList();
        var listed = log.Listed(showing).Count;
        using (ImRaii.Disabled(listed == 0))
        {
            if (ImGui.Button("Clear my list"))
            {
                note = Voice.Cleared(config.Dramatic, log.ClearList(showing));
                noteUntil = DateTime.UtcNow + NoteTime;
                Saved();
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Takes everything off your list and the bar.\nYour counts are kept, and a hunt comes back when you farm it again.");

        var cleared = log.Items.Values.Count(item => item.Cleared);
        if (cleared > 0)
        {
            ImGui.SameLine();
            if (ImGui.Button($"Bring back {cleared} cleared"))
            {
                log.BringBack();
                noteUntil = default;
                Saved();
            }
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, DateTime.UtcNow < noteUntil ? note : $"{listed} on your list");
    }

    private void Refresh(CharacterLog log)
    {
        var character = Service.PlayerState.ContentId;
        if (!dirty && seenRevision == catalog.Revision && seenCharacter == character)
            return;

        dirty = false;
        seenRevision = catalog.Revision;
        seenCharacter = character;
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        filtered = catalog.All
            .Where(quarry => kind is null || quarry.Kind == kind)
            .Where(quarry => Matches(quarry, log))
            .Where(quarry => words.All(word =>
                quarry.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
                || quarry.Sources.Any(drop => Catalog.DutyName(drop.Duty).Contains(word, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(quarry => log.Items.GetValueOrDefault(quarry.Id) is { } item && (!item.Cleared || show == Show.Cleared) ? item.LastTryUtc : default)
            .ThenBy(quarry => quarry.Kind)
            .ThenBy(quarry => quarry.Sources[0].Duty)
            .ToList();
    }

    private bool Matches(Quarry quarry, CharacterLog log)
    {
        var item = log.Items.GetValueOrDefault(quarry.Id);
        return show switch
        {
            Show.OnMyList => catalog.IsWanted(quarry) && item is { OnList: true },
            Show.Cleared => item is { Cleared: true },
            Show.Missing => catalog.IsWanted(quarry),
            Show.Found => quarry.Owned || item?.FoundUtc is not null,
            Show.Stopped => item is { Hidden: true },
            _ => true,
        };
    }

    private void DrawList(CharacterLog log)
    {
        if (filtered.Count == 0)
        {
            ImGui.TextColored(Theme.Muted, "Nothing matches these filters.");
            return;
        }

        var icon = 36 * ImGuiHelpers.GlobalScale;
        var rowHeight = icon + ImGui.GetStyle().ItemSpacing.Y;
        var first = Math.Clamp((int)(ImGui.GetScrollY() / rowHeight), 0, filtered.Count);
        var last = Math.Clamp(first + (int)(ImGui.GetWindowHeight() / rowHeight) + 2, 0, filtered.Count);

        // Only rows on screen are drawn. Blank space stands in for the rest so the scrollbar stays right.
        var top = ImGui.GetCursorPosY();
        for (var i = first; i < last; i++)
        {
            ImGui.SetCursorPosY(top + (i * rowHeight));
            DrawRow(filtered[i], log, icon);
        }

        ImGui.SetCursorPosY(top + (filtered.Count * rowHeight));
        ImGui.Dummy(Vector2.Zero);
    }

    private void DrawRow(Quarry quarry, CharacterLog log, float icon)
    {
        using var id = ImRaii.PushId((int)quarry.Id);
        var start = ImGui.GetCursorPos();
        if (ImGui.Selectable("##row", selected == quarry.Id, ImGuiSelectableFlags.None, new Vector2(0, icon)))
            Select(quarry.Id);

        var done = quarry.Owned || log.Items.GetValueOrDefault(quarry.Id)?.FoundUtc is not null;
        ImGui.SetCursorPos(start);
        Parts.Icon(quarry.Icon, icon, done && show == Show.Everything ? 0.5f : 1);

        var textX = start.X + icon + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetCursorPos(new Vector2(textX, start.Y));
        ImGui.TextColored(Theme.Text, quarry.Name);

        ImGui.SetCursorPos(new Vector2(textX, start.Y + (icon / 2)));
        var stats = catalog.Stats(quarry);
        var where = Catalog.DutyName(quarry.Sources[0].Duty) + (quarry.Sources.Count > 1 ? $" +{quarry.Sources.Count - 1}" : string.Empty);
        ImGui.TextColored(Theme.Muted, stats.Attempts > 0 ? $"{Parts.Tries(stats.Attempts)}{(catalog.IsCleared(quarry) ? " saved" : string.Empty)}, {where}" : where);
    }

    private void DrawDetails(CharacterLog log)
    {
        if (catalog.Find(selected) is not { } quarry)
        {
            ImGui.TextColored(Theme.Muted, "Pick a hunt to see how it is going.");
            return;
        }

        var item = log.Items.GetValueOrDefault(quarry.Id);
        var stats = catalog.Stats(quarry);
        var scale = ImGuiHelpers.GlobalScale;
        Parts.Icon(quarry.Icon, 56 * scale);
        ImGui.SameLine();
        using (ImRaii.Group())
        {
            ImGui.TextWrapped(quarry.Name);
            ImGui.TextColored(Theme.Muted, Parts.KindName(quarry.Kind) + (quarry.Tradeable ? ", sold on the market board" : string.Empty));
            DrawStatus(quarry, item);
        }

        if (stats.Attempts > 0 || quarry.Price is not null)
        {
            ImGui.Dummy(new Vector2(0, 2) * scale);
            Parts.HuntBar(catalog, quarry, stats, new Vector2(ImGui.GetContentRegionAvail().X, 26 * scale));
        }

        if (Voice.Mood(config.Dramatic, stats) is { } mood && item?.FoundUtc is null)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, Theme.Muted))
                ImGui.TextWrapped(mood);
        }

        DrawNumbers(quarry, item, stats);
        foreach (var source in quarry.Sources)
            DrawSource(source, log, quarry);
        DrawActions(quarry, log);
    }

    private static void DrawStatus(Quarry quarry, ItemLog? item)
    {
        if (item?.FoundUtc is { } found)
        {
            var how = item.FoundElsewhere ? "got another way" : "found";
            ImGui.TextColored(Theme.Good, $"{char.ToUpperInvariant(how[0])}{how[1..]} on {found.ToLocalTime():d MMM yyyy}, attempt {item.FoundOnTry}");
        }
        else if (quarry.Owned)
        {
            ImGui.TextColored(Theme.Good, "You already have it");
        }
        else if (item is { Hidden: true })
        {
            ImGui.TextColored(Theme.Gold, "Not being hunted");
        }
        else if (item is { Cleared: true })
        {
            ImGui.TextColored(Theme.Gold, "Off your list, count saved");
        }
        else
        {
            ImGui.TextColored(Theme.Gold, "Missing");
        }
    }

    private void DrawNumbers(Quarry quarry, ItemLog? item, ItemStats stats)
    {
        Parts.Heading("How it is going");
        Parts.Line("Attempts", stats.Attempts.ToString());
        if (stats.ChanceByNow is { } chance)
            Parts.Line("Estimated luck", $"{Voice.Percent(chance)} would have it by now");
        if (stats.OwnRate is { } own)
            Parts.Line("Your own rate", $"dropped {item!.Seen} of {stats.Tracked} ({Voice.Percent(own)})");
        if (item is { LostRolls: > 0 })
            Parts.Line("Lost the roll", item.LostRolls.ToString());
        if (item is { Passed: > 0 })
            Parts.Line("Passed on it", item.Passed.ToString());
        if (quarry.Price is { } price)
        {
            var held = catalog.Bags.Recent(price.Currency);
            Parts.Line(price.CurrencyName, held >= price.Amount ? $"{held} of {price.Amount}, enough to buy it" : $"{held} of {price.Amount}, {price.Amount - held} to go", Theme.Gold);
        }
    }

    private void DrawSource(Drop source, CharacterLog log, Quarry quarry)
    {
        using var id = ImRaii.PushId(source.Key);
        Parts.Heading(Catalog.DutyName(source.Duty));
        var duty = log.Duties.GetValueOrDefault(source.Duty);
        var scale = ImGuiHelpers.GlobalScale;

        if (source.Duty != Drop.ByHand)
        {
            Parts.Line("Clears counted", (duty?.Clears ?? 0).ToString());
            if (duty is { Wipes: > 0 })
                Parts.Line("Wipes", duty.Wipes.ToString());
            if (duty?.AverageClear is { } average)
                Parts.Line("Time spent", $"{Parts.Span(TimeSpan.FromSeconds(duty.Seconds))}, about {Parts.Span(average)} a clear");

            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, "Clears before this");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Clears from before you installed the plugin. Shared by everything that drops here.");
            ImGui.SameLine(150 * scale);
            ImGui.SetNextItemWidth(110 * scale);
            var before = duty?.Before ?? 0;
            if (ImGui.InputInt("##before", ref before, 1, 10))
                tracker.SetEarlierClears(source.Duty, Math.Clamp(before, 0, 9999));
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, "Drop rate, %");
        ImGui.SameLine(150 * scale);
        ImGui.SetNextItemWidth(110 * scale);
        var percent = catalog.Rate(source) * 100;
        var overridden = config.RateOverrides.ContainsKey(source.Key);
        ImGui.InputDouble("##rate", ref percent, 0, 0, "%.2f");
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            config.RateOverrides[source.Key] = Math.Clamp(percent, 0, 400) / 100;
            config.Save();
            catalog.Touch();
        }

        if (overridden)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Reset"))
            {
                config.RateOverrides.Remove(source.Key);
                config.Save();
                catalog.Touch();
            }
        }

        using (ImRaii.PushColor(ImGuiCol.Text, Theme.Muted))
        {
            ImGui.TextWrapped((overridden, source.Clears) switch
            {
                (true, _) => "This is your own number.",
                (_, 0) => "Not known. Type one in to see your luck.",
                _ => $"Estimate from {source.Clears:N0} chests logged by players since patch {source.Since}.",
            });
        }

        if (catalog.Rate(source) > 0 && source.Duty != Drop.ByHand)
        {
            Parts.Line("Chance for you", $"{Voice.Percent(Luck.PerClear(catalog.Rate(source), source.Party))} a clear in a group of {source.Party}");
            Parts.Line("Alone", $"{Voice.Percent(Luck.PerClear(catalog.Rate(source), 1))} a clear");
        }
    }

    private void DrawActions(Quarry quarry, CharacterLog log)
    {
        Parts.Heading("Change");
        var item = log.Items.GetValueOrDefault(quarry.Id);
        if (ImGui.Button("+1 attempt"))
        {
            var changed = log.Item(quarry.Id);
            changed.Adjusted++;
            changed.LastTryUtc = DateTime.UtcNow;
            changed.Cleared = false;
            Saved();
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(catalog.Stats(quarry).Attempts == 0))
        {
            if (ImGui.Button("-1 attempt"))
            {
                log.Item(quarry.Id).Adjusted--;
                Saved();
            }
        }

        if (item is { Cleared: true })
        {
            if (ImGui.Button("Put back on my list"))
            {
                item.Cleared = false;
                Saved();
            }
        }
        else if (item is { OnList: true } && ImGui.Button("Clear from my list"))
        {
            item.Cleared = true;
            Saved();
        }

        var hidden = item is { Hidden: true };
        if (item is { Cleared: true } or { OnList: true })
            ImGui.SameLine();
        if (ImGui.Button(hidden ? "Hunt this again" : "Stop hunting this"))
        {
            log.Item(quarry.Id).Hidden = !hidden;
            Saved();
        }

        if (item?.FoundUtc is null && (quarry.Sources.Any(source => source.Duty == Drop.ByHand) || Catalog.IsRepeatable(quarry)) && ImGui.Button("I got it"))
        {
            var changed = log.Item(quarry.Id);
            changed.FoundOnTry = catalog.Stats(quarry).Attempts;
            changed.FoundUtc = DateTime.UtcNow;
            Saved();
        }

        if (item is null)
            return;

        if (!confirmRestart)
        {
            if (ImGui.Button("Reset count to 0"))
                confirmRestart = true;
            return;
        }

        ImGui.TextWrapped("Reset the attempts and drops counted for this item to 0? This cannot be undone.");
        if (ImGui.Button("Yes, reset it"))
        {
            item.Restart();
            confirmRestart = false;
            Saved();
        }

        ImGui.SameLine();
        if (ImGui.Button("Keep it"))
            confirmRestart = false;
    }

    private void Saved()
    {
        config.Save();
        catalog.Touch();
    }
}
