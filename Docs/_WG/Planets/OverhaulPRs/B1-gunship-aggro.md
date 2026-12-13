# B1: Gunship aggro outside its warning zone

**Module:** Encounters (or Contracts, wherever the cause is). **Depends on:** none. Not planet work; ships alone.
Read `README.md` in this folder first.

## Report #1842 (Major): "Reaver Gunship contracts aggro outside visible warning zone"

Reaver gunships spawned for contracts attack ships that are outside the warning zone players can see.

## Where to look

- The contract target: `WGContractTargetGunship` (`Resources/Prototypes/_WG/Contracts/targets.yml:205`). Templates
  using it: `WGContractMarshalGunship` (`Contracts/caelestinus.yml:243`), `WGContractUSSPFactionGunship`
  (`Contracts/factions.yml:640`) and `WGContractTSFGunship` (`Contracts/halcyon.yml:137`).
- The zones: `WGEncounterZoneSystem` (`Content.Server/_WG/Encounters/Systems/WGEncounterZoneSystem.cs`; the summary at
  L27-28 describes the warning and attack zones). Zone radii are on `WGEncounterComponent`
  (`Content.Server/_WG/Encounters/Components/WGEncounterComponent.cs`).
- What players see: find where the client draws the warning zone and which radius it uses.
- What actually opens fire: the NPC crew's targeting and weapon range (`Content.Server/_WG/NpcCrew`, including
  `WGCrewAlertSystem.cs`), which may not check the zone at all.

## Investigate first

Find which of these is true, and say so in the PR:

- The gunship's weapons or AI pick targets by their own range, which reaches past the zone.
- The drawn zone uses a different radius than the zone the server checks.
- Something else, such as returning fire at a ship that hit it first, which the zone code allows (L60).

## Fix

A ship outside the drawn warning zone is never fired on first by a contract gunship. Make the zone the server
enforces, the zone players see, and the range the gunship engages at agree. Change the smallest number of these
needed. Returning fire stays as it is.

## Tests

An integration test with a contract gunship and a player ship just outside the warning radius: the gunship doesn't
target it. Then move the ship inside the attack zone: it does.
