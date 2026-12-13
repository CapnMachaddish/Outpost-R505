# 10: Supply drop pods and extraction beacons

**Module:** Contracts (`Content.Server/_WG/Contracts/WGContractSystem.DropPods.cs`, new). **Depends on:** 05 (kit
fixes) and 09 (planetside boards and turn-in). Read `README.md` in this folder first.

## Goal

Two ways to skip the trip to a board or a hub for a remote site:

1. **Supply drop pod.** Kits for a construct contract come down from orbit near the site.
2. **Extraction beacon.** A recovered item can be lifted off the site for a smaller payout.

## 1. Supply drop pods

When a construct contract (`WGContractConstruct`) starts, or any planetside contract whose start hands out kits, and
either is true:

- it is a chain follow-up (`ReservedFor` set by `PostFollowUp`), or
- the player accepted it on the same world and no planetside board (brief 09) is closer to them than the site,

then the kits don't spawn at a board. A drop pod (`WGContractDropPod`, new entity) lands on a clear tile 6–14 tiles from
the site, with a radio message to the crew, a light or flare so it's visible, and the kits inside.

- Look for an existing drop-pod or supply-pod entity and landing effect in the repo (Frontier, Monolith, `_Mono`,
  `_NF`, `_Goobstation` and others) and reuse it before making a new one.
- Kits keep their `WGContractItemComponent` and track as they do now (`Track`, `WGContractSystem.Objectives.cs:467`).
- The tile choice uses the same clear-tile rules brief 05 adds for unfolding.
- Today the kits spawn in `TryStartOperation`'s construct case (`WGContractSystem.Operations.cs:194-216`) at
  `BoardDrop(board)`. Branch there.

## 2. Extraction beacons

A planetside `WGContractRecovery` item can be sent up from the site instead of being carried to a hub or station.

- The crew gets the beacon the way they get other contract gear. Pick the simplest form (an item handed out with the
  contract, or one on sale at planetside boards) and say which in the PR.
- Using the beacon with the recovered item next to it, on the item's world, takes the item and completes the
  contract at 85% of its pay. The deposit comes back in full.
- The cut applies to the contract's own pay before the crew split (`CrewPool` in `Complete`,
  `WGContractSystem.cs:364-399`). Add it as a completion modifier; don't change the template's pay.

## Tests

In `ContractPlanetTest`:

- A follow-up construct link spawns a drop pod with its kits within 6–14 tiles of the site.
- A recovery item extracted by beacon completes the contract at 85% of its pay.

Start a real client if you add any Client or Shared code.

## Out of scope

Pay multipliers (brief 11).
