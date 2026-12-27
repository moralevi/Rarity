using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Rarity.Core;
using Rarity.Services;

namespace Rarity;

/// <summary>Something the user added. The item and where it drops are shared by all characters; counts are not.</summary>
[Serializable]
public sealed class CustomDrop
{
    public uint Item { get; set; }

    /// <summary>ContentFinderCondition row, or 0 to count by hand.</summary>
    public uint Duty { get; set; }

    /// <summary>0 when the user does not know it.</summary>
    public double Rate { get; set; }
    public int Party { get; set; } = 8;
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Keyed by content id.</summary>
    public Dictionary<ulong, CharacterLog> Characters { get; set; } = [];

    public List<CustomDrop> CustomDrops { get; set; } = [];

    /// <summary>Rates the user corrected, keyed by "duty:item".</summary>
    public Dictionary<string, double> RateOverrides { get; set; } = [];

    public HashSet<DropKind> IgnoredKinds { get; set; } = [];
    public bool AskBefore { get; set; } = true;
    public bool Dramatic { get; set; } = true;

    public bool BarEnabled { get; set; } = true;
    public bool BarLocked { get; set; }
    public bool BarClickThrough { get; set; }
    public bool BarHideInCombat { get; set; } = true;
    public bool BarHideInCutscenes { get; set; } = true;
    public bool BarHideInUselessDuties { get; set; } = true;
    public int BarWidth { get; set; } = 360;
    public int BarRows { get; set; } = 3;
    public float BarOpacity { get; set; } = 0.85f;

    public bool PopupOnFound { get; set; } = true;

    /// <summary>One of the game's sixteen chat sounds, or 0 for silence.</summary>
    public int SoundOnFound { get; set; } = 7;
    public bool ChatOnFound { get; set; } = true;
    public bool ChatOnLost { get; set; }

    public bool PlanAlone { get; set; }
    public bool PlanMountsOnly { get; set; } = true;

    /// <summary>The log for the character being played, or null when nobody is logged in.</summary>
    public CharacterLog? Current()
    {
        var player = Service.PlayerState;
        if (!player.IsLoaded || player.ContentId == 0)
            return null;

        if (!Characters.TryGetValue(player.ContentId, out var log))
            Characters[player.ContentId] = log = new CharacterLog();
        return log;
    }

    public void Save() => Service.PluginInterface.SavePluginConfig(this);
}
