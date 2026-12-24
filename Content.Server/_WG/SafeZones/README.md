# SafeZones

A station with a `WGSafeZone` component acts on ships that fire in its safe zone. It has no guns. It warns the ship, and
if the ship goes on firing it takes it in a tractor beam and carries it out past the edge.

Caelestinus Central has the component, set in its game map (`gridComponents` in `_Mono/Outpost/caelestinus.yml`). Medical
Dispatch or any other station gets it the same way, or from `addComponents` on its point of interest.

## What happens

- **An offence** is a ship gun fired inside the zone, or a hit from anywhere on the station, on a ship in the zone or on a
  ship under tow. The zone is a circle of `radius` (256 m, the safe zone rule's distance) round the middle of the station.
  Hits under 5 damage don't count.
- **Warning.** The first offence gets the ship a hail over its PA, and a popup at each powered helm and gunnery console. It
  says what the ship did and what comes next. Every radar shows the ship as `WARNED` until 120 s after its last offence.
- **Beam.** An offence 10 s or more after the warning has the ship taken, from up to 1000 m out. A hit on a ship under tow
  gets no such grace. The ship's guns fall silent, and those of everything docked to it. Its free docking ports lock, the
  helms show the capture warning and radars show it as `UNDER TOW`. The beam stops the ship and its spin, then carries it
  out at 6 m/s until its whole hull is 8 m past the edge. A ship taken from outside the zone goes 100 m further off. It is
  left at rest with its guns and ports as they were.
- **Gun lock.** A ship the beam can't take has its guns locked for 60 s where it is: one docked to the station or to anything
  else fixed, anchored in place, jumping or more than 1000 m out. The first offence after that locks them again.
- **Rest.** A ship carried all the way out isn't taken again for 60 s. One that got loose sooner, by a jump for example, has
  only the 10 s. After that the next offence has it taken with no new warning while it is still marked.
- **No engine beats the beam.** Each physics step it cancels the engines' force on the ship and on everything docked to it,
  then sets their speed.
- **The way out** is straight away from the station. Once a second the beam looks 20 m ahead along it, with a tile to spare
  to each side, and turns up to 135 degrees off to pass other hulls. If every way is blocked it holds the ship still and
  looks again. After 150 s it lets go wherever the ship is.

## Fights carried in

The safe zone rule lets a fight that moves into the zone go on, so the station leaves it alone, pair by pair.

- Two ships are fighting once each has hit the other with both outside the zone, no more than 30 s apart
  (`wg.safe_zone.fight_lapse`). Inside they may go on shooting each other, with no warning.
- It ends for both when either hasn't shot for 30 s. A hit on the other counts as shooting, and so does a ship gun fired in
  the zone. Fire at an incoming missile doesn't count, nor does fire in self defence against someone else.
- It also ends when either jumps, when one that was in the zone goes more than 50 m out of it again, and when either is
  lost. A fight has to be flown in: a jump into the zone leaves it behind.
- It covers those two ships, each with what was docked to it when the fight began and still is. A craft that docks on later
  isn't in it. A hit on any other ship is an offence as usual. Shots that stray onto the station pass six times a fight.
- A ship hit outside that never hit back may still answer inside, for 30 s after that hit. Its answer doesn't make it a
  fight, so the ship that shot at it gets nothing from it.
- If the station tows one of the two or locks its guns, for what it did to someone else, the fight is over. The other is
  told so and has 10 s to stop.

## Shooting back

A ship hit by one that offended first may shoot back. For 10 s after each such hit it is warned but not towed, and its guns
aren't locked. This covers its fire, its hits on that attacker and stray hits on the station. A hit on any other ship is an
offence of its own. Ships docked together count as one here, but not ships that only share a station.

- Who offended first goes by the first time each did anything but shoot back. A ship that only shoots back is to blame for
  nothing, so an aggressor hit by it earns no defence.
- An NPC ship is never judged. It counts as the attacker if its victim had done nothing yet, so answering it is self defence.
- A ship that chases its attacker loses the defence 10 s after the last hit it took. Its next shot in the zone has it towed.
- A ship that answers a miss before anything has hit it is warned like anyone else, and is covered once a hit lands if the
  other fired in the zone first.

## Who is left alone

- Ships staff protect: a `WGShipCommand` vessel such as the Lupercal, and any ship with grid godmode, blast protection or
  unrestricted FTL.
- NPC ships: hostile drones, encounter ships that boarders haven't seized, and ships an NPC crew flies with no player aboard
  and no owner.
- The judges' and station command's own ships: a hull sold only on `Caelestinus` or `CaelestinusCommand` access that flies
  the station's flag or none. The station's own guns never count.
- Mining lasers, flares and anything with `WGSafeZoneTool`, such as the shotgun trap. Towing harpoons aren't ship guns to
  this module.
- Point defence. A ship's fire doesn't count while another ship's missile is in flight within 300 m of it. A hit on the
  station or on a ship still does.

The station stands aside for everyone, and lets go of any ship it has, once the Lattice is unstrung, after the round ends,
and for 60 s after an enemy of the judges (`WGJudges` in the standings: the Reavers, the ADS, the corsairs) or a hostile
drone attacks in the zone.

## So nobody can use it as a weapon

- **Having another ship carried off by firing its guns.** A second's burst only gets the ship a warning, which its whole crew
  hears. To have it taken, someone has to hold its gunnery for ten seconds more. The admin log names whoever has a
  gunnery console open at each warning and capture.
- **Shooting at someone so they get towed for answering.** The one who shot first is warned first, and the other isn't towed
  for shooting back.
- **Buying a fight with one shot from outside.** A fight takes hits both ways, both outside. An answer given inside never
  counts, whether it comes from the right to answer or from self defence.
- **Following a ship that wants out.** It has to stop shooting at its hunter, and can still shoot down missiles. Its hunter
  may go on for 30 s after its last shot; the next hit is an offence. Shooting back after that is self defence and doesn't
  open the fight again.
- **Staging a fight.** Two friends who shoot each other up outside may go on doing that inside, and nothing more: a hit on
  anyone else is an offence, and shelling the station is one after six strays. A friend who docks on later gets no part in it.
- **Joining in.** A third ship has no fight with either of them. Its first shot is an offence, and either may shoot back.
- **Shooting a ship under tow.** It can't shoot back, so the first hit on it, wherever it is by then, has the shooter towed
  or its guns locked.
- **Getting away from a chase.** The beam is slower than any ship and leads away from the station, not from the enemy. Its
  hunter is only taken if it fires in the zone itself or hits the towed ship.
- **Holding a ship to board it.** Its free ports are locked while the beam has it, and only its own crew can unlock them.
  Ships already docked can cast off at any time, and are let go with their guns free when they do. The hold ends after
  150 s at the most.
- **Sheltering behind a dock.** A ship docked to the shooter goes with it. Docking to the station keeps a ship from being
  towed, but its guns are locked.

## Admins

`wg.safe_zone.enabled` switches it off, which frees any ship held at once. Each warning, capture, gun lock and release is in
the admin log under `Action`. The numbers above are fields of `WGSafeZone` and can be changed in VV.

## Cost

`ShipShieldsSystem` calls `WGSafeZoneSystem.GunFired` for each ship gun shot, which compares the gun's distance to each
zone and stops there for a ship outside. The old signal-fired guns report their shots themselves. Hits come from events
that exist already. One between two ships outside is noted at most once a second for each pair, and forgotten after 30 s. A
ship in a zone is judged at most once a second for firing and once for hits on any one grid. Fights are looked over once a
second. With no fight, attack, warned ship or held ship to look after, nothing runs per tick.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/SafeZones/WGSafeZoneComponent.cs`](WGSafeZoneComponent.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneMath.cs`](WGSafeZoneMath.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneSystem.Beam.cs`](WGSafeZoneSystem.Beam.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneSystem.cs`](WGSafeZoneSystem.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneSystem.Fights.cs`](WGSafeZoneSystem.Fights.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneSystem.Rules.cs`](WGSafeZoneSystem.Rules.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneToolComponent.cs`](WGSafeZoneToolComponent.cs)

### Shared

- [`Content.Shared/_WG/SafeZones/SafeZoneCVars.cs`](../../../Content.Shared/_WG/SafeZones/SafeZoneCVars.cs)
- [`Content.Shared/_WG/SafeZones/WGSafeZoneWarnedComponent.cs`](../../../Content.Shared/_WG/SafeZones/WGSafeZoneWarnedComponent.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/SafeZones/WGSafeZoneTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafeZones/WGSafeZoneTest.cs)

### Unit tests

- [`Content.Tests/_WG/SafeZones/WGSafeZoneMathTest.cs`](../../../Content.Tests/_WG/SafeZones/WGSafeZoneMathTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/SafeZones/safe-zones.ftl`](../../../Resources/Locale/en-US/_WG/SafeZones/safe-zones.ftl)

## Non-modular edits

- [`Content.Shared/Shuttles/Systems/SharedShuttleSystem.IFF.cs`](../../../Content.Shared/Shuttles/Systems/SharedShuttleSystem.IFF.cs): a ship a station has warned or is carrying out of its safe zone says so on the scanner
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/traps.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/traps.yml): a trap going off aboard is no ship gun fired in a safe zone
- [`Resources/Prototypes/_Mono/Outpost/caelestinus.yml`](../../../Resources/Prototypes/_Mono/Outpost/caelestinus.yml): warns ships that fire in the safe zone and carries out those that go on

<!-- WOLFGATE-GENERATED END -->
