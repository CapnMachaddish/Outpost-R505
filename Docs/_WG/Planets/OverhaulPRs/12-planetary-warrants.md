# 12: Planetary Warrants

**Module:** PlanetWarrants (new): `Content.Server/_WG/PlanetWarrants`, plus `Content.Shared`, `Resources/Prototypes`
and `Resources/Locale/en-US` folders as needed, and a hand-written `README.md`. **Depends on:** none. Read `README.md`
in this folder first.

## Goal

Dangerous things on the planets carry a bounty on the Warrants PDA app. Killing one pays the crew that did it.

## What exists

- The Warrants app is the `WGWarrants` collection of the Frontier bounty contracts. Post with
  `BountyContractSystem.TryPostSystemContract` and remove with `TryRemoveSystemContract`
  (`Content.Server/_WG/Encounters/Systems/BountyContractSystem.Warrants.cs:16-93`).
- Bounty payout: `WGEncounterBountySystem.Deposit(ICommonSession, int)`
  (`Content.Server/_WG/Encounters/Systems/WGEncounterBountySystem.cs:381`) pays a bank account and takes the company
  cut. Read how the encounter bounties split pay across a crew and reuse that.
- Contract standing: `WGContractSystem.AddStanding(WGContractHolder, string contractor, int points)` is private
  (`WGContractSystem.cs:197`). Add a public wrapper for other modules. Brief 14 needs it too; if it already exists
  when you start, reuse it.
- Planet POIs place the targets:
  - Camps: `WGPlanetPoiSystem.Camps.cs`; guards spawn in `SpawnCampGuard` (L408), from `WGPlanetCampPrototype`
    (`Content.Shared/_WG/PlanetPois/WGPlanetCampPrototype.cs`). Camps have no leader today.
  - Road patrols: `SpawnRoadPatrolsAsync` (`WGPlanetPoiSystem.Vehicles.cs:140`), crew `WGVehicleCrewReaverRoadPatrol`.
  - Roamers and residents: `WGPlanetPoiSystem.Roamers.cs`, tables in `Resources/Prototypes/_WG/PlanetPois/tables.yml`.

## Targets

| Kind | Source | Worlds | Bounty |
|---|---|---|---|
| Camp leader | Reaver, ADS and Crazies camps (`WGCampReavers`, `WGCampAds`, `WGCampCrazies`) | the 5 standard worlds | 25–40k |
| Reaver road patrol | `WGVehicleCrewReaverRoadPatrol` | Asclepiu, Merak | 35–50k |
| Apex creature | `WGMerakSandMaw`, `WGAerumnaLeviathan`, `WGMobVerdaRatKing`, `VGMobWendigoAlpha`, `WGMobHellspawnFervidus` | where each lives | 45–75k |
| Carcinoma target | Carcinoma's toughest native threats (choose from its prototypes and name them in the PR) | Carcinoma | 100–180k |

Put bounty ranges, worlds and targets in prototypes, not C#. These are base figures; no world multiplier until brief
11 decides one.

Camps have no leader. Add an optional leader entry to `WGPlanetCampPrototype` (a tougher guard spawned at the camp's
heart), or mark one guard as the leader at spawn. Pick the smaller change.

## Mechanics

- `WGPlanetWarrantTargetComponent` on each target: warrant id, world, bounty, the contractor whose standing it gives
  (default `WGContractorCaelMarshals`), and the players who damaged it.
- **Posting:** when a world's POIs finish placing (find the event; `WGPlanetNetworkBuiltEvent` or the POI system's
  own), tag eligible targets and post warrants up to a cap: 2–3 per standard world, 1–2 on Carcinoma. Repost as targets
  die, after a delay. The warrant names the target, the world and a rough area, never exact coordinates (brief 13
  reveals those).
- **Damage tracking:** subscribe `DamageChangedEvent` on the new component only (one subscriber per component and
  event pair; see `AGENTS.md`), and record the player behind each hit.
- **Payout:** on death (`MobStateChangedEvent` to Dead) or, for a patrol, when its vehicle is destroyed:
  - Pay the players who damaged it, and the members of their crews who are in the round. **Not** everyone within
    64 m; the plan's 64 m rule would pay bystanders from other crews.
  - Split the bounty evenly. Pay each share through `Deposit`.
  - +1 standing with the target's contractor (+2 for apex and Carcinoma targets), through the public wrapper.
  - Remove the warrant.
- A target that despawns or unloads unkilled loses its warrant quietly.
- Round end: check whether system warrants persist across rounds, and make planetary ones not persist.

## Tests

Add `Content.IntegrationTests/Tests/_WG/PlanetWarrants/PlanetWarrantTest.cs`:

- A world posts no more warrants than its cap.
- Killing a tagged target pays the damaging player, and their crew, once, and removes the warrant.
- A player who only stood near the kill gets nothing.

Run the YAML linter once at the end.

## Out of scope

Comms restoration (brief 13). Expedition pings (brief 14).
