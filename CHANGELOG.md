# Changelog

## 0.1.11
- Clearer names for the three kinds of place condition. "In" is now **In zone** (a whole map: a field, a city, an inn room, a dungeon). "In sub-area" is now **At landmark** (places the game itself names on its map, like Costa del Sol or Bokaisen Hot Springs; nothing to draw). "In area" is now **Drawn area** (shapes you draw yourself). The "+ condition" menus show a short hint beside each, and the Areas page is now called Drawn areas. Your rules don't change.

## 0.1.10
- New "+ or" button on each rule: add another, separate way for the rule to fit, on its own blue "or when" row. The rule fits when its first row fits OR any "or when" row fits, so one swimsuit rule can cover two hot springs and swimming instead of needing three copies. Each "or when" row can have several conditions of its own (all of them must fit), and an "except when" row still skips the whole rule. Remove every chip on an "or when" row to remove the row.

## 0.1.9
- New "Hold in combat" setting at the top of the window, on by default: once combat starts, whatever you're wearing stays on until the fight is over, in either direction. A mob won't knock you out of your swimsuit, and a fight won't put you into one. The rules check again once combat ends. The "In combat" condition only works with this turned off.
- The settings along the top of the window move onto a second line when the window is narrow, instead of running off the edge.

## 0.1.8
- New "+ except" button on each rule: add conditions where the rule should NOT apply. They show on their own "except when" row in red, and if any one of them fits, the rule is skipped. Handy for "everywhere in this zone except this area".
- Condition pickers now open right under their chip instead of wherever the mouse was.
- Fixed big gaps in the condition lists: long place names no longer squash the region names next to them into a narrow column. Same fix for other notes that sit beside text.

## 0.1.7
- New Areas page: draw part of a zone on its map, like just the beach and docks of Costa del Sol, and use it in rules with the new "In area" condition. Click to add corners, drag to move them, right-click to remove one, mouse wheel to zoom, right-drag to move the map. Your character shows as a live dot, and the map coordinates under the mouse match the game's map.
- New "In sub-area" condition: the game's own named places inside a zone (the ones at the top of the map, like Bloodshore or Costa del Sol). Go there and add it with one button.
- The rules now check once a second instead of twice (adjustable under The change > Timing). Area checks are only done for areas in your current zone and are skipped while you stand still. Nothing is written to the log while checking.
- Right now shows your sub-area, map position and any drawn areas you're inside.

## 0.1.6
- New Quick bar page (bolt icon): choose which designs the quick bar offers. Pick "Offer only the designs I pick", then tick designs one by one or whole Glamourer folders at once. Search, "Pick all shown" and "Unpick all shown" help with big lists.
- "Add Glamourer's picks" ticks every design you've marked "show in quick design bar" in Glamourer, as a starting point.
- Picked designs you've since deleted in Glamourer are pointed out, with a button to forget them.

## 0.1.5
- "Any of my own homes" no longer includes your Free Company's house, since that's shared with your whole FC. It still covers your house, apartment, private chamber and shared houses.
- New home choice "My Free Company's house" for rules that should fit anywhere in the FC house (main rooms, workshop and private chambers).
- Private chambers now count as their own place, not the same as the house around them. Being in the FC house's main hall no longer counts as being in your room.

## 0.1.4
- New "Pause in duties" setting at the top of the window, on by default: inside dungeons, trials, raids and other duties no rule changes your outfit, so running through a puddle mid-fight won't put you in swimwear. Your outfit is sorted out again when you leave. The "In a duty" condition only works with this turned off.

## 0.1.3
- Changing back now plays the change too (for example walking out of the water). If you're moving when an outfit should change, it waits until you stand still and then plays the full change. Still moving after 15 seconds, or a loading screen, and it just swaps.
- The rest time between shown changes is now off by default, so every change plays. You can still set one on The change page.
- New quick bar, like Glamourer's quick design bar: pick a design and press play to change into it now, with the full change. It's then worn whenever no rule fits, in place of "When no rule fits", until you press the bar's refresh button. Rules like swimming still take over while they fit. Turn it on or off at the top of the window or with /occasion bar; right-click the bar to lock or hide it.

## 0.1.2
- New "Doing" choices, matching Dynamic Bridge: Wading in water, Floating (still on the water), Riding underwater, and Knocked out.
- "Flying" now means on a mount in the air only; riding a mount under water is its own choice. Rules that used Flying get Riding underwater added so they keep working the same.
- The Doing list is grouped (water, mounts, combat, crafting and gathering), and the water and mount choices explain themselves when you hover them.

## 0.1.1
- Without /twirl, your character now points to themselves with /me and the new outfit goes on during it, then /examineself plays.
- The /em chat line is now an optional extra (off by default) that can go with either emote. Turn it on under The change > Chat line.
- Fixed "+ condition": picking a condition from the menu now opens its editor instead of doing nothing.

## 0.1.0
- First version.
- Rules: "Wear [design] when [conditions]". Conditions: what you're doing (swimming, diving, mounted, flying, combat, weapon drawn, crafting, gathering, fishing, duties, playing an instrument), place, home, weather, Eorzea time of day and job. Rules are checked top to bottom; the first one that fits wins.
- When no rule fits: leave the outfit as it is, hand back to Glamourer, or wear an everyday design.
- The change: your character twirls with /twirl and the new outfit goes on half-way round, then they look themselves over with /examineself. Without /twirl, a short /em line plays instead.
- Homes page to save houses and apartments for rules; "Right now" page shows what the plugin sees.
