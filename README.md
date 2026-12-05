# Dressed for the Occasion

A Dalamud plugin that changes your character's outfit on its own, using your Glamourer designs.

Set rules like:

- Wear **Swimsuit** when **swimming** or **diving**
- Wear **Winter Coat** when the weather is **Snow** or **Blizzards**
- Wear **Pajamas** at **any of my own homes** at **Night**

- Wear **Swimsuit** when in the drawn area **Costa del Sol beach** (drawn on the map, so the jungle doesn't count)

- Wear **Summer Outfit** when in **Eastern La Noscea**, except when in the drawn area **Costa del Sol beach**

- Wear **Swimsuit** when **Swimming**, or when at the landmark **Bokaisen Hot Springs** (one rule, two separate ways to fit)

Rules are checked from the top; the first one that fits wins.

## The change

When an outfit changes, your character shows it. They spin with `/twirl`, the new outfit goes on half-way round, and they finish by looking themselves over with `/examineself`. If you haven't learned `/twirl` yet (Ballroom Etiquette - Fashion Forward, from the Occult Crescent), they point to themselves with `/me` instead and the new outfit goes on during it.

Optionally, a short `/em` line can be posted as the change starts, for example *Thancred changes into something new.*

Changes right after a loading screen, in combat, while mounted and so on happen quietly. You can turn the whole scene off, or make single rules change quietly.

## Quick bar

A small bar, like Glamourer's quick design bar. Pick a design and press play to change into it now. On the Quick bar page you choose which designs it offers (one by one or whole folders), so the list only holds what you actually switch to. It's worn whenever no rule fits until you press the bar's refresh button, which hands things back to your "When no rule fits" setting.

## Requirements

- [Glamourer](https://github.com/Ottermandias/Glamourer)

## Install

Add this URL under Dalamud Settings > Experimental > Custom Plugin Repositories:

```
https://raw.githubusercontent.com/Historian-90/DressedForTheOccasion/main/repo.json
```

Then install **Dressed for the Occasion** from the plugin installer. Open it with `/occasion`.

## Commands

- `/occasion` opens the window
- `/occasion on` / `/occasion off` turns the rules on or off
- `/occasion recheck` puts on whatever the rules want right now
- `/occasion bar` shows or hides the quick bar
