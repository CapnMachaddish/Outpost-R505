# GhostEvents

What is worth watching now, for the ghost menu's live events ("Happening Now"): ship fights, sites with people at them,
anomalies, boardings and the rest of the table below. `WGLiveEventSystem` is the registry; the `Ghost` module lists what
it gives.

## Reporting an event

Any system calls `WGLiveEventSystem.Report(key, event, lasts)` and calls it again while the event goes on. The key is the
kind, a colon and the rest (`ship-fight:4`). Renewing changes the target, title, line and urgency, and keeps the start. An
event ends when nobody renews it, when its target is gone, at `End(key)` and at a round restart. `Active(isAdmin)` gives the
list: the most urgent first, then the newest, at most `wg.ghost.events_per_kind` of a kind and `wg.ghost.events_max` in all.

A source that has to look around subscribes to `WGLiveEventSampleEvent` instead of keeping a timer. `WGLivePeopleSystem`
raises it every `wg.ghost.events_sample_seconds` after noting where each living player is, and `People`, `Aboard` and
`PlaceOf` answer from that. Report through `WGLivePeopleSystem.Report` when the event is aboard a grid: it applies the
rules below.

## What an event may tell

Ghosts can come back to life, so an event tells only what a ghost would see by orbiting there.

- No usernames, roles, factions or antagonists. A name is the one others see (`Identity.Name`), and a fight names nobody.
- A cloaked ship (`IFFFlags.Hide`) is never a target, and neither it nor whoever is aboard it is counted. Where a line
  needs another ship it is "an unidentified ship", as is one that hides its label.
- A stealthed body is not counted, named or offered as a target.
- An event at a point of interest whose warp is for admins (`hideWarp`), or one that names it, is `AdminOnly`. So is one
  with a ship of an encounter that is still hidden (`WGEncounterComponent.Hidden`), until it is revealed.
- What is hidden never takes a place on the list from what isn't. A source that reports only the first few picks them with
  `WGLivePeopleSystem.Shortlist`, which skips the hidden and counts admins' stations apart.

`WGLivePeopleSystem.Hidden` is the check for all of it. `Active` applies it again to the target and to whatever else the
line names (`WGLiveEvent.Other`), before the caps, so something that hides between two looks is off the list at once.
A count in a line is as of the last look.

## Events

Seen by every ghost, except at a place whose warp is for admins. "Look" is one sample, every 5 s.

| Event | Starts | Ends | Urgency | Cost |
|---|---|---|---|---|
| Ship Fight, Ship Under Fire (only one side is hit), Stronghold Assault (a Reaver stronghold, an ADS node or the dreadnought is hit) | 3 ship weapon hits on hulls or shields; ships that share a fight are one row | 60 s after the last hit | Urgent with a player aboard any of them, else Notable | A few lookups a hit |
| Active Site | 1 living player inside a planetary site's bounds | Nobody there | Quiet | Each player on a world against its sites, each look |
| Busy Station | 3 living players aboard a station or outpost | Fewer | Quiet | A count, each look |
| Gathering | 8 living players within 8 m of one of them; replaces the place's own row | Fewer | Quiet | Each player against each other, each look |
| Close Combat | 6 hits on players by somebody within 40 m, a player attacker being in combat mode; hits within 20 m are one fight | 30 s after the last hit | Notable; Urgent with a player in it critical | A few lookups each time a player is hurt |
| Boarding Action | An NPC crew raises the alarm over a player aboard its ship, an encounter's raiders dock with their prey, or a hacking cable latches | The boarders leave or die or the alarm ends; the raider surrenders, or has cast off with none of its party alive aboard; the cable ends | Urgent | Running encounters and hacked ships, each look |
| Last One Alive | One living player aboard a ship where 2 others died in the last 10 min and still lie; a living body whose player is disconnected counts as alive | Another player boards, or nobody is left | Urgent | Player deaths of the last 10 min, each look; the round's minds for a ship with 2 of them |
| On the Operating Table | A surgical step or an autodoc at work on a critical or dead player | 30 s after the last step, or the patient recovers | Notable | Running do-afters and autodoc patients, each look |
| Anomaly | It exists; the line says how far it is to supercritical | It is gone | Quiet; Notable from 50%, Urgent from 90% | Anomalies, each look |
| Reactor Overheating, Reactor Meltdown | The core passes its overheat temperature; it melts while watched | It cools; 5 min after the meltdown | Notable; Urgent once it burns or melts | Fission reactors, each look |
| Losing Air | A room of 8 tiles or more vents into space with a player aboard, and the ship is in no listed fight | 30 s after the venting | Notable | Rooms the `AtmosBreach` module already tracks, each look |
| Sand Maw Attack | A maw has hold of a player | It has let go | Urgent | Tentacle grips, each look |
| Ship Crash | A ship with a player aboard collides at 15 m/s or more, outside a listed fight | 60 s after the last blow | Notable | A few lookups a collision |
| Shipbreaking | A drydock is breaking up a ship | The job ends | Quiet | Drydock jobs, each look |

One place or fight gets one row: a close combat replaces the gathering or the count of people there, and a boarding
replaces the combat aboard. The thresholds are cvars (`WGLiveEventCVars`), and `wg.ghost.events` switches the whole thing off.

Warheads, nukes, drop beacons, rifts, singularities, Scions and flesh ships are still listed by the `Ghost` module from
their components.

Entry points: `WGLiveEventSystem`, `WGLivePeopleSystem` and the systems in `Sources`. `AtmosphereSystem.GhostEvents.cs`
reads the venting rooms.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/GhostEvents/AtmosphereSystem.GhostEvents.cs`](AtmosphereSystem.GhostEvents.cs)
- [`Content.Server/_WG/GhostEvents/Sources/WGBoardingEventSystem.cs`](Sources/WGBoardingEventSystem.cs)
- [`Content.Server/_WG/GhostEvents/Sources/WGCasualtyEventSystem.cs`](Sources/WGCasualtyEventSystem.cs)
- [`Content.Server/_WG/GhostEvents/Sources/WGCloseCombatEventSystem.cs`](Sources/WGCloseCombatEventSystem.cs)
- [`Content.Server/_WG/GhostEvents/Sources/WGHazardEventSystem.cs`](Sources/WGHazardEventSystem.cs)
- [`Content.Server/_WG/GhostEvents/Sources/WGPlaceEventSystem.cs`](Sources/WGPlaceEventSystem.cs)
- [`Content.Server/_WG/GhostEvents/Sources/WGShipFightEventSystem.cs`](Sources/WGShipFightEventSystem.cs)
- [`Content.Server/_WG/GhostEvents/Sources/WGShipMishapEventSystem.cs`](Sources/WGShipMishapEventSystem.cs)
- [`Content.Server/_WG/GhostEvents/WGLiveEventCVars.cs`](WGLiveEventCVars.cs)
- [`Content.Server/_WG/GhostEvents/WGLiveEventSystem.cs`](WGLiveEventSystem.cs)
- [`Content.Server/_WG/GhostEvents/WGLivePeopleSystem.cs`](WGLivePeopleSystem.cs)
- [`Content.Server/_WG/GhostEvents/WGLivePeopleSystem.Places.cs`](WGLivePeopleSystem.Places.cs)

### Shared

- [`Content.Shared/_WG/GhostEvents/WGLiveEventUrgency.cs`](../../../Content.Shared/_WG/GhostEvents/WGLiveEventUrgency.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/GhostEvents/WGLiveEventRegistryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/GhostEvents/WGLiveEventRegistryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/GhostEvents/WGLiveEventSourcesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/GhostEvents/WGLiveEventSourcesTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/GhostEvents/ghost-events.ftl`](../../../Resources/Locale/en-US/_WG/GhostEvents/ghost-events.ftl)

## Non-modular edits

None.

<!-- WOLFGATE-GENERATED END -->
