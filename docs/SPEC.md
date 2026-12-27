# Rarity spec

Target: Dalamud API 15, `Dalamud.NET.Sdk` 15.0.0, .NET 10.

## Goal

Answer three questions while farming: how many times have I tried, how unlucky am I, and what should I farm next.

## Decisions

| Topic | Decision |
|---|---|
| Home | Its own plugin, separate from NekoLog |
| Name | Rarity, with a pony joke in the writing. No pony art or quotes |
| First | Trials, raids and dungeons |
| Later | FATEs and field zones, treasure maps and deep dungeons, big fish, Triple Triad cards from NPCs, retainer ventures |
| Bar | Always visible. Hides in combat, in cutscenes and in duties with nothing to hunt |
| Celebration | Banner, sound and a chat line only you can see |
| Counts | Separate for each character |
| Rules | Read-only. No rolling, no automation, no network traffic |

## What counts as an attempt

- A clear, or a drop from an early chest even if the group then falls apart.
- Not a wipe. Wipes are counted on their own.
- Not a clear where the item could not drop for you. If the item is in every chest but no chest showed it, or you may only pass on it, the attempt is taken back when you leave. This covers savage loot that is already used up for the week.
- Attempts are remembered with the number of people sharing the chest, because that changes the odds.

## Taking things off the list

| Action | Counts | Comes back |
|---|---|---|
| Clear | Kept | When you farm it again, or by hand |
| Stop hunting | Kept | Only by hand |
| Reset count to 0 | Erased, after asking | With the next attempt |

## Luck

- Drop rates are counts of real chests from XIVStats. For each item, the newest patch is used, and older patches are added only while they agree with it. This matters because the drop rate of trial mounts rises as they age: Recollection (Extreme) went from about 5% to 20% between patches 7.3 and 7.4.
- Chance for you in one clear = drop rate divided by the people sharing the chest. If the chest holds several copies, each one is a separate roll.
- "82% would have it by now" = 1 minus the chance of missing on every attempt so far.
- It assumes everyone rolls the same way, and that today's rates applied to old clears. Any rate can be corrected in the details.
- Your own rate only uses clears the plugin saw.

## How it reads the game

| What | How |
|---|---|
| Clears and wipes | Dalamud's duty events |
| What dropped | The list behind the loot window, read every frame while in a duty |
| Whether you got it | Your bags and unlocks, checked four times a second in a duty and for 12 seconds after leaving |
| Totem prices | The game's own shop tables |
| What you already have | Unlocks, or the item in your bags. Retainers and the saddlebag are not checked |

## Structure

- `Core`: pure logic with no game or Dalamud types. Everything here is unit tested.
- `Game`: the only code that reads game memory.
- `Services`: the drop catalogue and the duty watcher.
- `Windows`: drawing only.

## Phases and gates

### Phase 1: trials, raids and dungeons (built, needs in-game testing)
Gate: the checklist in TESTING.md passes, including one drop won, one roll lost and one savage clear with the weekly loot used.

### Phase 2: FATEs and field zones
Eureka, Bozja, Occult Crescent and rare FATE rewards. XIVStats has rates for FATE rewards, bunny coffers and Occult Crescent treasure.
Gate: ten FATEs in a row are counted once each, with the right contribution level.

### Phase 3: treasure maps and deep dungeons
Map portals by room reached, and accursed hoard sacks. XIVStats has rates for both.
Gate: a map run that ends early counts the rooms reached, not the whole dungeon.

### Phase 4: big fish and Triple Triad NPCs
Gate: a cast counts only while the fish's conditions are met. A match counts only if you win.

### Phase 5: retainer ventures
Gate: each venture is counted once when collected, and never when only viewed.

### Phase 6: friends release (prepared, workflow not yet run)
Gate: a friend installs from the repository link and receives one update.

## Risks

- **Patch 8.0 (23 February 2027)** needs Dalamud API 16, so the plugin will stop loading until it is updated and rebuilt.
- **Other patches** can move the loot list in memory. If the list cannot be found, the plugin says so, keeps counting clears and never takes any back. If it is found but misread, drops simply stop being seen, so check "dropped X of Y" after each patch.
