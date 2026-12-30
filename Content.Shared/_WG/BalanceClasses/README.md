# BalanceClasses

Measures how strong each weapon is and sorts it into classes 1 to 5, so people can talk about "a class 3 weapon" and need no
numbers. Nothing in the game reads the results yet: this is the measuring part.

A full run is something a person or the workflow starts on purpose. It never runs with the test suite, and nobody needs one to
change a weapon: measure that item alone, as shown below.

**Run it** from the repository's root in PowerShell. It measures what changed since the last results and writes them:

```
$env:WG_BALANCE='write'; Tools/_WG/Testing/test.ps1 -Test WGBalanceArenaTest -Integration
```

`$env:WG_BALANCE_ITEMS='Crowbar,FireAxe'` measures only those items, changed or not. `$env:WG_BALANCE_ALL='1'` measures
everything again. `WG_BALANCE='list'` fights nothing and prints what would be measured and which components nobody has looked at.
Without `WG_BALANCE` it measures and prints. The output is in the XML in `test_results/integration`. A full run takes about a quarter of
an hour.

| File in `Resources/Prototypes/_WG/BalanceClasses` | What it holds | Written by |
|---|---|---|
| `groups.yml` | what is compared with what, the reference times and the class bands (`wgBalanceGroup`) | people |
| `situations.yml` | the fights (`wgBalanceSituation`) | people |
| `classes.yml` | a given class, Not a Weapon, Leave Alone, labels and a note, for items or for all children of a parent (`wgBalanceEntry`) | people |
| `arena.yml` | the fighters, targets, test armor and wall | people |
| `results.yml` | one row per different item (`wgBalanceResult`) | the arena |
| `results.csv` | the same as a table, one line per item. A time in brackets was worked out, as the target never fell. | the arena |

## How an item is measured

`WGBalanceArena` stages fights on a headless server, a hundred at a time, each on its own strip of floor. The fighter plays
plainly. It takes the weapon in both hands if it can, switches it on, aims at the torso, swings or fires as fast as the rules
allow, and reloads in a player's time (2 s for a magazine, the gun's own time per round for a tube). The target stands still in
combat mode and doesn't hit back. A person is down when Wolfmed says they are no longer up, or when their stamina runs out;
a small foe when it dies; a wall when it breaks.

- **The screening situations come first** (`screen`). An item far below the floor in all of them is spared the rest.
- **Every way to use a weapon is tried once**, each attack mode with and without heavy blows. The quickest is then fought five
  times, and the median counts.
- **Half a second** is part of every time, for seeing the target and acting. Without it one deadly shot would be endlessly strong.
- A fight ends at the situation's time limit. The time is then worked out from how far the target was from falling.
- The test armor also softens stamina damage, as real suits do.
- **Two times are kept**: down in any way, and by injury alone (`injurySeconds`, only where a knockout by stamina came first). The fight goes
  on after a knockout to find out. `knockoutsCount` in the group says which one the class goes by; changing it needs no new fights.
- An Oni swings what only an Oni can swing (`fighters` in the group).

## From seconds to a class

- Each situation has a reference time in the group. Strength there is the reference divided by the time.
- An item's strength is the mean of its **two best situations**, and the best of them is what it is "best at".
- The bands are fixed. An item leaves its last class only when it is 10% past the edge (`hysteresis`).
- Below the group's `floor` it is **Not a Weapon** (class 0).
- **Not a Weapon by hand** (`notAWeapon` in `classes.yml`) is for toolboxes, mops, instruments and the like, which no floor can tell from a
  knife. Such an item moves to `notWeapons` in its row and keeps its numbers, so taking it off the list needs no new fights either. The
  item's own entry comes before its parent's, a nearer parent before a farther one, and `notAWeapon: false` makes an exception.
- **Stuns** marks an item that is best in a situation it wins by knockout.
- **Outclassed**: another item of the same class is quicker in every situation. Items on Leave Alone outclass nobody.
- Labels and traits (`labels`, `traits`) may move an item by half a class at most. Only their data exists so far; nothing uses it.
- `byHand` rows were not measured, and say why (`WGBalanceByHand`).

## What counts as the same item

`WGBalanceCatalogue` takes the YAML of an item's components, and of the magazine, cartridge and projectile they name. It leaves
out the components and fields the group ignores (looks, sounds, prices). Items with the same text share a row. The hash also covers
the situations, the arena's bodies and the melee rules, so a change to those measures everything again. It does not cover C#: after
a change to combat code run with `WG_BALANCE_ALL`. A component in neither list counts as a difference, and the run names it. `relevantWith`
makes one count only beside another: what is in a dart matters because it injects.

## What it doesn't show

Skill, teamwork, surprise, moving targets, guarding and parrying, throwing, and how easily an item is hidden or had.

A new or changed weapon fails no test. It has no fresh row until the arena runs again. Nothing here is saved between rounds.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Shared

- [`Content.Shared/_WG/BalanceClasses/WGBalanceMath.cs`](WGBalanceMath.cs)
- [`Content.Shared/_WG/BalanceClasses/WGBalancePrototypes.cs`](WGBalancePrototypes.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceArena.cs`](../../../Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceArena.cs)
- [`Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceArenaTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceArenaTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceCatalogue.cs`](../../../Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceCatalogue.cs)
- [`Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceClassesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceClassesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceReport.cs`](../../../Content.IntegrationTests/Tests/_WG/BalanceClasses/WGBalanceReport.cs)

### Unit tests

- [`Content.Tests/_WG/BalanceClasses/WGBalanceMathTest.cs`](../../../Content.Tests/_WG/BalanceClasses/WGBalanceMathTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/BalanceClasses/arena.yml`](../../../Resources/Prototypes/_WG/BalanceClasses/arena.yml)
- [`Resources/Prototypes/_WG/BalanceClasses/classes.yml`](../../../Resources/Prototypes/_WG/BalanceClasses/classes.yml)
- [`Resources/Prototypes/_WG/BalanceClasses/groups.yml`](../../../Resources/Prototypes/_WG/BalanceClasses/groups.yml)
- [`Resources/Prototypes/_WG/BalanceClasses/results.csv`](../../../Resources/Prototypes/_WG/BalanceClasses/results.csv)
- [`Resources/Prototypes/_WG/BalanceClasses/results.yml`](../../../Resources/Prototypes/_WG/BalanceClasses/results.yml)
- [`Resources/Prototypes/_WG/BalanceClasses/situations.yml`](../../../Resources/Prototypes/_WG/BalanceClasses/situations.yml)

### Localization

- [`Resources/Locale/en-US/_WG/BalanceClasses/balance-classes.ftl`](../../../Resources/Locale/en-US/_WG/BalanceClasses/balance-classes.ftl)

## Non-modular edits

None.

<!-- WOLFGATE-GENERATED END -->
