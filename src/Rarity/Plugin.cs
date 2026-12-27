using System;
using System.Linq;
using Dalamud.Game.Command;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using FFXIVClientStructs.FFXIV.Client.UI;
using Rarity.Core;
using Rarity.Services;
using Rarity.Windows;

namespace Rarity;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/rarity";
    private const string ChatTag = "Rarity";

    private readonly Configuration config;
    private readonly Catalog catalog;
    private readonly Tracker tracker;
    private readonly WindowSystem windows = new("Rarity");
    private readonly MainWindow mainWindow;
    private readonly ConfigWindow configWindow;
    private readonly AskWindow askWindow;
    private readonly FoundWindow foundWindow;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Service>();

        config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        catalog = new Catalog(config);
        tracker = new Tracker(config, catalog);

        configWindow = new ConfigWindow(config, catalog, Preview);
        mainWindow = new MainWindow(config, catalog, tracker, configWindow.Toggle);
        askWindow = new AskWindow(config, tracker);
        foundWindow = new FoundWindow(config);
        windows.AddWindow(mainWindow);
        windows.AddWindow(configWindow);
        windows.AddWindow(askWindow);
        windows.AddWindow(foundWindow);
        windows.AddWindow(new BarWindow(config, catalog, tracker, mainWindow.OpenHunt, configWindow.Toggle));

        tracker.Found += OnFound;
        tracker.Lost += OnLost;
        tracker.AskAbout += askWindow.Ask;

        Service.Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open Rarity. Use \"/rarity bar\" to show or hide the bar, or \"/rarity config\" for settings.",
        });

        pluginInterface.UiBuilder.Draw += windows.Draw;
        pluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        pluginInterface.UiBuilder.OpenConfigUi += configWindow.Toggle;
    }

    private void OnCommand(string command, string arguments)
    {
        switch (arguments.Trim().ToLowerInvariant())
        {
            case "bar":
                config.BarEnabled = !config.BarEnabled;
                config.Save();
                break;
            case "config" or "settings":
                configWindow.Toggle();
                break;
            default:
                mainWindow.Toggle();
                break;
        }
    }

    private void OnFound(Quarry quarry, ItemStats stats)
    {
        var certain = !config.AskBefore || tracker.IsCountComplete(quarry);
        if (config.PopupOnFound)
            foundWindow.Show(quarry, stats, certain);
        PlaySound();
        if (config.ChatOnFound)
            Say(Voice.FoundChat(config.Dramatic, stats, certain), quarry);
    }

    private void OnLost(Quarry quarry, ItemStats stats)
    {
        if (config.ChatOnLost)
            Say(Voice.Lost(config.Dramatic, stats.Attempts), quarry);
    }

    /// <summary>Shows what a drop looks like, using a made-up count.</summary>
    private void Preview()
    {
        if (catalog.All.Where(quarry => quarry.Kind == DropKind.Mount).MinBy(_ => Random.Shared.Next()) is not { } quarry)
            return;

        var attempts = Random.Shared.Next(1, 120);
        var stats = new ItemStats(attempts, attempts, 1 - Math.Pow(0.975, attempts), null);
        foundWindow.Show(quarry, stats, true);
        PlaySound();
    }

    private void PlaySound()
    {
        if (config.SoundOnFound is < 1 or > 16)
            return;

        try
        {
            UIGlobals.PlayChatSoundEffect((uint)config.SoundOnFound);
        }
        catch (Exception ex)
        {
            Service.Log.Warning(ex, "Could not play the sound");
        }
    }

    private static void Say(string line, Quarry quarry)
    {
        var parts = line.Split("{0}", 2);
        var message = new SeStringBuilder()
            .AddText(parts[0])
            .Append(SeString.CreateItemLink(quarry.Id, false))
            .AddText(parts.Length > 1 ? parts[1] : string.Empty)
            .Build();
        Service.Chat.Print(message, ChatTag);
    }

    public void Dispose()
    {
        var ui = Service.PluginInterface.UiBuilder;
        ui.Draw -= windows.Draw;
        ui.OpenMainUi -= mainWindow.Toggle;
        ui.OpenConfigUi -= configWindow.Toggle;
        Service.Commands.RemoveHandler(Command);
        windows.RemoveAllWindows();

        tracker.Found -= OnFound;
        tracker.Lost -= OnLost;
        tracker.AskAbout -= askWindow.Ask;
        tracker.Dispose();
        catalog.Dispose();
    }
}
