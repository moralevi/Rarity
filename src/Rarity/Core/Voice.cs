using System;

namespace Rarity.Core;

/// <summary>
/// Everything the plugin says out loud. The dramatic lines are a nod to a certain fashion pony, written for this
/// plugin. The plain lines say the same thing for people who are here for the numbers.
/// </summary>
public static class Voice
{
    private static readonly string[] FoundTitles =
    [
        "Fabulous, darling!",
        "It is simply divine!",
        "At last, a worthy accessory!",
        "Stand back, everypony, I'm glowing!",
    ];

    private static readonly string[] LuckyTitles =
    [
        "Effortless. As always.",
        "Some of us are simply born with it!",
    ];

    private static readonly string[] UnluckyTitles =
    [
        "Beauty takes suffering. So much suffering.",
        "Finally! I had started writing my memoirs!",
    ];

    private static readonly string[] LostLines =
    [
        "{0} dropped, and somebody else is wearing it. The audacity!",
        "{0} went to another. I shall be on my fainting couch.",
        "{0} was right there! Fetch the smelling salts!",
    ];

    private static readonly string[] EarlyLines =
    [
        "Patience, darling. Couture is never rushed.",
        "Barely a stitch in. Chin up.",
        "We have hardly unrolled the fabric.",
    ];

    private static readonly string[] MiddleLines =
    [
        "Any clear now. I have already cleared a space for it.",
        "The suspense is ruining my complexion.",
        "I am not pacing. I am modelling the carpet.",
    ];

    private static readonly string[] LateLines =
    [
        "Most would have it by now. I am choosing to be gracious about it.",
        "This is no longer a hunt, it is a tragedy in several acts.",
        "The fainting couch has a me-shaped dent in it.",
    ];

    public static string FoundTitle(bool dramatic, ItemStats stats, bool certain = true)
    {
        if (!dramatic)
            return "You got it!";

        var lines = (certain ? stats.ChanceByNow : null) switch
        {
            < 0.15 => LuckyTitles,
            > 0.85 => UnluckyTitles,
            _ => FoundTitles,
        };
        return Pick(lines, stats.Attempts);
    }

    /// <param name="certain">False when the user has not said how many clears came before the plugin.</param>
    public static string FoundDetail(ItemStats stats, bool certain = true)
    {
        if (!certain)
            return stats.Attempts == 1 ? "On the first clear I counted" : $"After {stats.Attempts} clears that I counted";

        var text = $"Attempt {stats.Attempts}";
        return stats.ChanceByNow is { } chance ? $"{text}, luckier than {Percent(1 - chance)} of players" : text;
    }

    /// <summary>The chat line. The item name goes where {0} is, so it can be a clickable link.</summary>
    public static string FoundChat(bool dramatic, ItemStats stats, bool certain = true)
    {
        var attempts = $"{stats.Attempts}{(certain ? string.Empty : " counted")} {(stats.Attempts == 1 ? "attempt" : "attempts")}";
        return dramatic
            ? stats.Attempts == 1 && certain ? "{0}, on the very first attempt! Do try to look humble." : $"{{0}} is mine after {attempts}! Do hold your applause. Actually, don't."
            : $"{{0}} obtained after {attempts}.";
    }

    public static string Lost(bool dramatic, int attempts) =>
        dramatic ? Pick(LostLines, attempts) : "{0} dropped, but someone else won it.";

    /// <summary>A line for the bar's tooltip, or null when plain text is on.</summary>
    public static string? Mood(bool dramatic, ItemStats stats)
    {
        if (!dramatic || stats.Attempts == 0)
            return null;

        var lines = stats.ChanceByNow switch
        {
            null or < 0.35 => EarlyLines,
            < 0.75 => MiddleLines,
            _ => LateLines,
        };
        return Pick(lines, stats.Attempts);
    }

    public static string EmptyBar(bool dramatic) =>
        dramatic ? "Nothing on the rack yet, darling" : "Nothing hunted yet";

    public static string Cleared(bool dramatic, int count)
    {
        var hunts = count == 1 ? "1 hunt" : $"{count} hunts";
        return dramatic
            ? $"A spotless rack! {hunts} folded away, with every count pinned in place."
            : $"{hunts} cleared. The counts are saved.";
    }

    public static string AskTitle(bool dramatic) => dramatic ? "A moment, darling" : "Earlier clears";

    public static string Percent(double value) => value switch
    {
        <= 0 => "0%",
        < 0.001 => "under 0.1%",
        < 0.2 => $"{Tenths(value * 100)}%",
        > 0.99 and < 1 => "over 99%",
        _ => $"{Math.Round(value * 100)}%",
    };

    /// <summary>One line per attempt count, so it does not flicker between frames.</summary>
    private static string Pick(string[] lines, int attempts) => lines[Math.Abs(attempts) % lines.Length];

    private static double Tenths(double value) => Math.Round(value * 10) / 10;
}
