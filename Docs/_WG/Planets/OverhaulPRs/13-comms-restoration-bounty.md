# 13: Comms restoration bounty

**Modules:** PlanetComms and PlanetWarrants. **Depends on:** 12. Read `README.md` in this folder first.

## Goal

Repairing a world's broken mass transceiver pays the crew that fixed it, and reveals where that world's warrant
targets are.

## What exists

- `WGMassTransceiverComponent.Broken` (`Content.Server/_WG/PlanetComms/WGMassTransceiverComponent.cs:9`).
  `WGPlanetCommsSystem` (`Content.Server/_WG/PlanetComms/WGPlanetCommsSystem.cs`) treats a transceiver as carrying
  when it isn't broken and is powered (`Carries`, L85-88).
- Find where `Broken` is set back to false (the repair path) and how the transceiver's ground is found.
- Planetary Warrants from brief 12: `WGPlanetWarrantTargetComponent` and its warrants on `WGWarrants`.
- Signals reveal through `WGPlanetPoiSystem.Reveal` and the planet signals display (`WGPlanetSignalsSystem`).

## Changes

1. **PlanetComms** raises `WGPlanetCommsRestoredEvent(EntityUid Ground, EntityUid? Actor)` when a transceiver goes from
   broken to repaired. Raise it from the place where the repair happens, with the repairing player as `Actor` when
   there is one. Raise it only on the broken-to-repaired change, not when power comes back.
2. **PlanetWarrants** subscribes:
   - Pays the repairer's crew a restoration bounty, 25–45k, from a prototype field. One payout per transceiver per
     break, so it can't be farmed by breaking and repairing.
   - +2 standing with `WGContractorColonialDevelopment`.
   - Reveals the exact position of every active planetary warrant target on that world: on the planet signals
     display, and with a radio note to the crew. Pick the smallest way to show targets as signals and say which in
     the PR.

## Tests

In `PlanetWarrantTest`:

- Repairing a broken transceiver pays its crew once and reveals that world's warrant targets.
- Breaking and repairing it again inside the cooldown pays nothing.
