# ShipTactics

NPC warships that fight the same vessel fight it together, each crew by its own doctrine. Nothing is set up by hand:
any NPC-flown, armed ship whose pilot is circling a vessel to attack it, by order or in answer to an attack, is picked
up by `WGShipTacticsSystem` once a second. A ship with a player aboard, one with no powered guns and one that runs
from attackers are left to themselves.

## Doctrine is a numob trait

How a crew fights its ship is a `WGShipDoctrine` component, put on every crewman by a numob trait
(`Resources/Prototypes/_WG/ShipTactics/numob.yml`) and read from the pilot. A crew profile names its faction's under
`traits`, and an encounter ship may name more under its own `traits`, merged after the profile's. A crew with none
fights by the component's defaults: rings, runs and falling back.

| Trait | Who | How it fights |
|---|---|---|
| `WGShipDoctrineWolfpack` | Reavers, every pirate crew | Gathers first, then surrounds, splits into two wings, baits or slashes. Picks on the worst hurt, shoots for engines, heads off a runner. Mostly bold, a few reckless. |
| `WGShipDoctrineBattleLine` | TSF, PDV, Union | Big ships cross the bow or hold one side while small ones strike the other. Strongest ship first, guns before engines. Screens a transport, gives ground in order. |
| `WGShipDoctrineMachine` | ADS | Every unit alike: no runs, no temper, no giving ground. Waits for full strength, encloses the nearest threat, shoots only to stop it, lets nothing leave. |
| `WGShipDoctrineMercenary` | Mercenaries | Every play, weakest ship first, guns shot out. Pulls back by halves sooner than most. |
| `WGShipDoctrineSkirmisher` | Armed fugitives, claim jumpers, wreckers | Long range and quick passes. Falls back early, mostly cautious. |
| `WGShipDoctrineAce` | The ace, the bounty hunter | Fast passes at short intervals, guns on the helm. |
| `WGShipDoctrineEscort` | Favour escort wings, convoy escorts | Two ships keep between the threat and what they guard. Never chases. |
| `WGShipDoctrineBastion` | Reaver hubs, the citadel and their gun batteries | Added after the crew's doctrine. A battery shifts round its hub into an attacker's line of fire; the hub's defenders go for the big ships that hurt it most. |

`WGShipTemperSteady`, `WGShipTemperCautious`, `WGShipTemperAggressive` and `WGShipTemperReckless` pin one ship's temper when listed after its doctrine.

## What a pack does

- **Packs.** Ships of one formation (an encounter's side, an escort, a target and the friends it called in) are a pack
  whatever each is attacking. Ships of one faction attacking the same vessel are a pack too, so two Reaver groups that
  meet over one player ship work as one. The pack's leader is a line ship if it has one, else its first ship, and the
  leader's doctrine picks the target and the play.
- **Roles.** Hulls under `WGPackGeometry.LineTiles` filled tiles are wolves; larger hulls are line ships.
- **One target** (`focus`): the vessel most of its ships are on, or the worst hurt, the one with most guns, or the
  nearest. Each pilot's `FocusTarget` and each gunner's `Focus` are set to it; the captain and the guns take it up only
  where their own rules already let them fight it.
- **Plays** (`plays`, by weight). The pack flies one for 40 to 70 s (`rethinkMin`, `rethinkMax`), then picks another it
  has the ships for. It picks again at once when it gains or loses a ship.
  - *Encircle*: wolves circle at their attack range. Up to two share a ring; from three they fly an inner and an outer
    ring that turn against each other, and ships of a ring pace themselves to even gaps. Line ships stand off at 500 to
    800 m and circle slowly the other way.
  - *Shadow* (`shadowAllies`, `shadowTime`): a pack that gathers holds every ship 2.2 rings out from a new target until
    enough packmates are in place or the time is up, then all go in together. This is the wolfpack's contact keeper.
  - *Pincer*: the wolves take stations as two wings, each 100 degrees round from the pack's own side, later pairs
    further behind the target. Line ships hold the pack's side abreast.
  - *HammerAnvil*: line ships hold the pack's side abreast as the anvil; wolves fan out on the far side and strike.
  - *CrossT*: against a target under way, line ships take stations abreast across its bow, broadsides on; wolves take
    its stern.
  - *Slash*: wolves wait at 1.8 rings and take turns at fast passes to half a ring, twice as often as usual.
  - *Bait*: with three wolves or more, the wolf nearest the target's bow holds off it at 1.7 rings; the others take stations on its stern.
  - *Kite*: every ship circles at `kiteShare` of its guns' reach and none runs in.
  - *Wheel* (`wheelAt`): with that share of its ships hurt, a pack of three wolves or more closes into one ring turning
    one way, each ship covering the next one's tail. Nobody runs in or falls back alone.
  - *Leapfrog* (`retreatBelow`, `recoverAbove`): a pack whose strength (its ships' hulls, less for a shield down,
    against the most ships it has had) drops under the mark gives ground for up to a minute: half fall back to 2.4
    rings while the other half cover, changing places every `swapTime`.
- **Giving up a play** (`abandonLoss`). A pack that has lost that much strength in one play, 8 s into it or later,
  drops it at once for another and leaves it alone for two minutes, or until the target changes.
- **Runs.** After a gap drawn between the leader's `runGapMin` and `runGapMax` seconds (half that in a Slash), one
  wolf, each in its turn, cuts in to 0.6 of its place for 9 s; a run still on holds the next one back until it ends.
  On a station it closes along its own bearing. Between its own runs a wolf rests for two of the pack's gaps, so a lone
  ship runs in no more often than each of three would. No ship but a reckless one runs in hurt or with its shield down,
  and one that loses 0.15 of its fitness on the way breaks the run off.
- **Falling back** (`withdrawHull`, `withdrawOnShield`). A hurt ship goes out to 2.4 rings for 20 s, at most every 75 s,
  while at least one other stays in.
- **Small packs.** One or two ships have nobody to cover them, so they fight more warily:
  - each falls back when it is hurt whether or not another stays in, for up to 45 s while its shield is down, and rests
    30 s in the fight before it may again;
  - against a target with `standOffAt` times their own working guns they fly the Kite play and make no runs, until the
    odds ease (not under a reckless leader);
  - unless they were ordered onto their target, they turn on any vessel firing on them from 1.5 times nearer;
  - the last ship of a broken pack gives ground on its own (`retreatBelow`) for as long as a pack would.
- **Longer guns.** A ship hit by its target from more than 1.1 times its own guns' reach goes for it at its hull's best
  speed. After `closeTrial` seconds (25; 0 for the ADS) in which it hasn't covered 0.15 of the way, it breaks off to
  1.15 times the attacker's reach for `breakTime` seconds, then fights on for 90 s before it may again. Reckless ships
  don't break off. A pack hit this way doesn't wait in Shadow, and none flies Kite against guns that carry further than
  its own. Any ship well outside its place closes at full attack speed, line ships too.
- **Hunting** (`hunters`). While the pack fights one vessel, a wolf is sent after another that hits it from past its
  guns' reach and up to 5 km from the pack: the nearest that is fit, one to an attacker, two from a pack of five or
  more. No more than `hunters` are out at once, and never more than half the pack. The hunter comes back when its quarry stops firing,
  is out of the fight or gets away, when it is hurt, or after 150 s. One that got away is left alone for 90 s.
- **Heading off** (`blockShare`). When the target makes off at 6 m/s or more, that share of the wolves, those already
  furthest ahead, take station ahead of it. One wolf always stays on it.
- **Screening** (`screeners`). While a ship of the pack's formation is out of the fight because it runs from attackers,
  has no guns or is a player's, that many wolves hold 250 m in front of it on the line to the target.
- **Aim** (`wolfAim`, `lineAim`). Gunners of Regular skill and up lay their guns on the target's main engines, the gun
  nearest their own ship, its helm, or the hull as a whole. Once it has no engines the rings close to 0.8.
- **No ring lies past 0.7 of the guns' reach**; short guns draw both rings in together.

## Temper

Each ship rolls a temper from its doctrine's `tempers` the first time it fights and keeps it.

- *Steady* fights by the doctrine's numbers.
- *Cautious* keeps 1.35 times the distance, makes no runs and falls back with 0.15 more hull left.
- *Aggressive* fights at 0.75 of the distance, runs in deeper and waits for 0.6 of the hull share before falling back.
- *Reckless* fights at 0.65 and never falls back. Under `ramHull` (0.45) of its hull it rams: straight at the target
  at full speed, its best armed side to it, braking for nothing, until one of them is out of the fight. It does not
  ram a hull more than `ramSize` (3) times its own, or a ship berthed at a station.

## Armour and damage control

A line ship picks the side it shows its target (`usesArmour`, `WGShipTacticsSystem.Armour.cs`). For each of 16 sides
it weighs the guns that bear (`facingGuns`), how much hull lies between that side and its helm, main engines and
shield (`facingArmour`), and the hits already taken there (`facingWear`); a side is kept unless another is clearly
better. Hits come from NpcCrew's `WGCrewHullHitEvent` and are put down to the side that faced the firing ship. They
fade by half in about two minutes, as the crew's standing repairs mend the hull. So a ship keeps its bow and stern
away, and when one broadside is shot up it turns the other and fights on. A wolf does the same only while it falls
back, and then guns count for a quarter.

## Defending a hull

`WGShipTacticsSystem.Defence.cs`. A hull that stays put and is defended, such as a stronghold's hub, is a charge
(`Protect`, `WGShipChargeComponent`), and a ship that defends it is its guard (`SetGuard`, `WGShipGuardComponent`); the
campaign that owns them says which is which.

- **Threat.** The charge keeps a tally of the ship weapon damage each vessel has done to it and to its guards, on hull
  or shield (the hit events of NpcCrew and ShipShields carry the damage; a hit with none counts 20). The tally fades by
  half in about 45 s. A vessel's threat is its tally times 1 plus `threatSize` for each `LineTiles` of its hull, up to
  three: of two ships doing the same damage the bigger is the greater threat. `threatSize` is read from the charge's
  own pilot. Stray fire from the charge's guards and from NPC ships of its faction is not counted.
- **Whom to go for.** `TopThreat` picks among the vessels a campaign may send ships at, and keeps the one they are on
  unless another is 1.3 times the threat. The Reaver campaign sends a hub's reinforcements, sortie packs and recalled
  patrols at it, and the ADS a node's sentinels. With no damage on record both fall back on their own count of hits.
- **Standing in the line of fire** (`guardArc`, `guardSpeed`). A guard that holds station (a gun platform) takes the
  greatest threat within `guardArc` degrees of its own post, either way round the charge, and flies at `guardSpeed`
  to the point on the line from the charge to that vessel at its post's distance, its best armed side out; a vessel
  nearer than that is met 0.6 of the way. Guards on one vessel stand abreast across the line, a hull's length apart.
  Shots at the charge from that side hit the guard's hull and shield first. An attacker on the far side of the
  charge is left to the guards posted there.
- **Relief** (`withdrawHull`, `withdrawOnShield`). A guard whose hull is under its doctrine's share, or whose shield
  is down, goes back to its post and stays there until 45 s after it has recovered.
- A guard goes back to its post when no vessel in its arc has harmed the charge lately. One that is attacking, docked
  or has nobody at the helm is left to its own orders.

## Radio

`WGShipTacticsSystem.Talk.cs`, lines in `Resources/Locale/en-US/_WG/ShipTactics`: each play as it begins, a line
ship's station, a run, falling back and the ship covering it, coming back in, a change of target, the call for
engines, a target that can no longer move, heading a runner off, screening, turning a shot-up side away, ramming and
a packmate lost. A guard says when it moves into a line of fire and when it is relieved, once a minute at most. Lines are `{voice}-tactic-{key}` in the speaker's faction voice (NpcDialogue), else
`wg-npc-voice-tactic-{key}`, heard around the speaker and the target. A pack says one line every 5 s at most.

## How it connects

The system flies nobody itself. It sets the pilot's attack through NpcCrew's hooks: `SetAttackPlan` (orbit radius,
speed, direction), `SetAttackStation` (a station held in place of the orbit), `SetAttackFacing` (the side shown) and
`SetAttackRam`, with the pilot's focus and the gunners' focus and aim point. A guard's station is moved with
`SetHoldStation`. The pilot, captain and gunner code does
the rest, and gets its own flying back when the ship leaves the fight. Each play, temper, run, fall back, turn and
ram is written to the pilot's numob decision log (`ShipPlayPincer`, `ShipTemperReckless`, `ShipRam`, `ShipGuard`), so
`numob <pilot uid>` shows them. `WGPackGeometry` holds the arithmetic and is tested alone
(`Content.Tests/_WG/ShipTactics`).

Admins use `wg_tactics` to list the ships fighting as packs, each guard with the vessel it stands against and each
charge's threats, `wg_tactics play <grid> <play|auto>` to hold a pack to
one play and `wg_tactics temper <grid> <temper>` to give a ship a temper. `numobcrew fight` and `numobcrew brawl`
stage fights between crew profiles to watch.

Not built: a pack calling in ships that are not yet in the fight.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/ShipTactics/WGPackGeometry.cs`](WGPackGeometry.cs)
- [`Content.Server/_WG/ShipTactics/WGShipChargeComponent.cs`](WGShipChargeComponent.cs)
- [`Content.Server/_WG/ShipTactics/WGShipDoctrineComponent.cs`](WGShipDoctrineComponent.cs)
- [`Content.Server/_WG/ShipTactics/WGShipGuardComponent.cs`](WGShipGuardComponent.cs)
- [`Content.Server/_WG/ShipTactics/WGShipTacticsCommand.cs`](WGShipTacticsCommand.cs)
- [`Content.Server/_WG/ShipTactics/WGShipTacticsSystem.Armour.cs`](WGShipTacticsSystem.Armour.cs)
- [`Content.Server/_WG/ShipTactics/WGShipTacticsSystem.cs`](WGShipTacticsSystem.cs)
- [`Content.Server/_WG/ShipTactics/WGShipTacticsSystem.Defence.cs`](WGShipTacticsSystem.Defence.cs)
- [`Content.Server/_WG/ShipTactics/WGShipTacticsSystem.Plays.cs`](WGShipTacticsSystem.Plays.cs)
- [`Content.Server/_WG/ShipTactics/WGShipTacticsSystem.Range.cs`](WGShipTacticsSystem.Range.cs)
- [`Content.Server/_WG/ShipTactics/WGShipTacticsSystem.Talk.cs`](WGShipTacticsSystem.Talk.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.Defence.cs`](../../../Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.Defence.cs)
- [`Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.Doctrine.cs`](../../../Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.Doctrine.cs)
- [`Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.Pack.cs`](../../../Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.Pack.cs)
- [`Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.Range.cs`](../../../Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.Range.cs)
- [`Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.SmallPack.cs`](../../../Content.IntegrationTests/Tests/_WG/ShipTactics/WGEncounterTest.SmallPack.cs)

### Unit tests

- [`Content.Tests/_WG/ShipTactics/WGPackGeometryTest.cs`](../../../Content.Tests/_WG/ShipTactics/WGPackGeometryTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/ShipTactics/numob.yml`](../../../Resources/Prototypes/_WG/ShipTactics/numob.yml)

### Localization

- [`Resources/Locale/en-US/_WG/ShipTactics/commands.ftl`](../../../Resources/Locale/en-US/_WG/ShipTactics/commands.ftl)
- [`Resources/Locale/en-US/_WG/ShipTactics/tactics.ftl`](../../../Resources/Locale/en-US/_WG/ShipTactics/tactics.ftl)

## Non-modular edits

None.

<!-- WOLFGATE-GENERATED END -->
