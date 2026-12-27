# In-game test checklist

If something fails, note what you did and copy any red lines from `/xllog` that mention Rarity.

An old extreme trial you can clear alone with an unrestricted party is the quickest test. Pick one whose mount you are missing.

## Loading
- [ ] The plugin enables without an error, and `/rarity`, `/rarity bar` and `/rarity config` work.
- [ ] Hunts shows only mounts you are missing. Switch the filter to Found and check a few you own.
- [ ] Settings, Drops, "Try it" shows the banner and plays the sound.

## One clear
- [ ] On entering, it asks how often you cleared the duty before.
- [ ] The bar shows what drops here, then hides in combat.
- [ ] After the clear, the bar's count goes up by one. It does not go up again when you leave.
- [ ] Your totem count on the bar matches your bags.
- [ ] After leaving, the bar still shows the same hunt.

## Wipes and leaving
- [ ] A wipe raises Wipes in the details but not Attempts.
- [ ] Abandoning without a clear changes nothing but the time.

## Drops
- [ ] Winning an item shows the banner and the chat line with the right attempt number, and the item moves to Found.
- [ ] When something drops and you lose the roll, "Lost the roll" goes up after you leave.
- [ ] When you pass, "Passed on it" goes up instead.
- [ ] Any item works for this. Faded orchestrion copies drop about a third of the time.

## Clearing the list
- [ ] "Clear my list" empties the bar and the "On my list" filter. The hunts move to the "Cleared" filter with their counts.
- [ ] Going back into one of those duties puts that hunt on the bar again, and the count carries on from where it was.
- [ ] "Bring back" restores the rest.
- [ ] Counts from version 0.1.0 are still there after updating.

## Savage
- [ ] A clear with your weekly loot already used counts as a clear, but not as an attempt once you leave.

## The rest
- [ ] Next up suggests only duties you have unlocked. "I clear these alone" raises the chances.
- [ ] Add one item under My items with a duty, and one counted by hand. Both can be raised with +1.
- [ ] Counts survive a game restart, and an alt has its own.
- [ ] The bar stays away in a roulette duty where you need nothing.
