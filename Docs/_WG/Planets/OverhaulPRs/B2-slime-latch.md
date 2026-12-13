# B2: Slimes latch onto slimes

**Module:** Xenobiology, with WildSlimes if the fix belongs there. **Depends on:** none. Ships alone. Read `README.md`
in this folder first. This touches Shared code, so the client sandbox check in `AGENTS.md` applies.

## Report #1924 (Minor): "Planet slimes can latch onto eachother"

Wild slimes on planets latch onto other slimes.

## Where to look

- The latch: `Content.Shared/_WG/Xenobiology/Systems/SlimeLatchSystem.cs`, and the NPC operator that picks a target,
  `Content.Server/_WG/Xenobiology/NPC/SlimeLatchOperators.cs`.
- Wild slimes: `Content.Server/_WG/WildSlimes` (`WGWildSlimeComponent`, `WGWildSlimeSystem`).
- `SlimeComponent` (`Content.Shared/_WG/Xenobiology/Components/SlimeComponent.cs`).

## Fix

No slime latches onto another slime: a target with `SlimeComponent` is refused in the latch's own check (the
`CanLatch`-style check in `SlimeLatchSystem`, not only in the NPC targeting), so neither AI nor a player-controlled
slime can do it. Also keep the NPC from picking slimes as targets, so it doesn't keep trying.

Check whether lab (xenobiology) slimes are meant to latch onto each other on purpose, such as for feeding or
breeding. If they are, limit the rule to wild slimes and say why in the PR.

## Tests

In `Content.IntegrationTests/Tests/_WG` (Xenobiology or WildSlimes folder): a slime's latch attempt on another slime
fails, and on a valid target it still succeeds. Start a real client and grep for `Sandbox violation`.
