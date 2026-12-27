# Rarity

A Dalamud plugin for FFXIV that counts every attempt at the drops you are missing, like the World of Warcraft addon of the same name. It is also very dramatic about it.

It only reads information: it never rolls, moves your character or automates anything. Square Enix does not permit third-party tools, so using any Dalamud plugin is at your own risk.

## What it does

- Counts clears for 434 drops from 223 trials, raids and dungeons: mounts, minions, orchestrion rolls, Triple Triad cards and a few hairstyles.
- Shows how lucky you are, using drop rates logged by players and the number of people sharing the chest.
- Keeps your own drop rate, lost rolls, totems, wipes and time spent.
- Suggests which duty to farm next, and what you can nearly buy with totems.
- Lets you add any other item, from any duty or counted by hand.
- Keeps separate counts for each character.
- Lets you clear your list without losing any counts.

## Commands

| Command | What it does |
|---|---|
| `/rarity` | Open or close the main window |
| `/rarity bar` | Show or hide the bar |
| `/rarity config` | Open settings |

## Try the ready-made build

1. In game, open `/xlsettings`, go to Experimental, and add the full path to `Rarity.dll` under Dev Plugin Locations. Save.
2. Open `/xlplugins`, go to Dev Tools, then Installed Dev Plugins, and enable Rarity.
3. Work through [docs/TESTING.md](docs/TESTING.md).

## Build it yourself

You need the .NET 10 SDK, and to have run the game through XIVLauncher once.

```
dotnet run --project tests/Rarity.Tests
dotnet build src/Rarity/Rarity.csproj -c Release
```

## Share it with friends

1. Push this folder to a public GitHub repository at `moralevi/Rarity`. If you use another name, change `RepoUrl` in `Rarity.csproj` and `REPO` in `scripts/make_repo.py`.
2. On GitHub, open Releases, then Draft a new release. Type a new tag such as `v0.1.0`, and publish. The workflow builds the plugin and adds the files a minute or two later. Pushing a tag with git works too.
3. Friends open `/xlsettings`, go to Experimental, and add this under Custom Plugin Repositories:

```
https://github.com/moralevi/Rarity/releases/latest/download/repo.json
```

For each update, raise `Version` in `Rarity.csproj` before you publish the next release, or friends will not be offered it.

## Update the drop rates

```
git clone --depth 1 https://github.com/Infiziert90/FFXIVGachaSpreadsheet
git clone --depth 1 https://github.com/xivapi/ffxiv-datamining
python scripts/build_drops.py FFXIVGachaSpreadsheet ffxiv-datamining
```

New duties appear in the plugin once players have logged them there. Until then, add the item under My items.

## Licence

MIT, see [LICENSE](LICENSE). Credits for the drop data are in [THIRD_PARTY.md](THIRD_PARTY.md).
