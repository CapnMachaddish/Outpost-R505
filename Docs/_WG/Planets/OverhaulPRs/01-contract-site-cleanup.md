# 01: Contract site cleanup

**Module:** Contracts (`Content.Server/_WG/Contracts`). **Depends on:** none. Read `README.md` in this folder first.

Planetside contracts spawn too many bosses, leave their spawns on the site forever, show a wrong count before they're
accepted, and can drop a chain link. Four fixes, all in `WGContractSystem`.

## 1. Bosses spawn on every download wave

`SpawnNatives` (`WGContractSystem.Planets.cs:174-189`) adds one boss whenever the tier is 4 or higher. It runs:

- once when a site is claimed (`ClaimSite`, `Planets.cs:123`);
- on every wave of a planetside download (`WGContractSystem.Operations.cs:527`).

`WGContractOutpostHold` and `WGContractUSSPOutpostHold` are tier 4 downloads that run 300 s with a wave every 45 s
(`Resources/Prototypes/_WG/Contracts/Contracts/caelestinus.yml` near line 857, `factions.yml`). That is about 7
bosses plus 1 at claim. `WGContractOutpostFab` (a tier 4 construct) also gets a boss from its claim, only to set
down kits.

**Fix:** give `SpawnNatives` a `bool boss` parameter. Waves pass `false`. A construct claim passes `false` (`ClaimSite`
is reached from `LoadWreck`, `Objectives.cs:481`, so pass the choice through, or check the objective type there).
Every other claim keeps its boss.

## 2. Spawns stay on the site for good

`ReleaseSite` (`Planets.cs:217-244`) deletes `Spawned`, `Targets` and `Anomalies` only when no player is within
`SiteKeepRange` (64 m) of the site. It then clears all three lists either way. When a crew finishes on the site,
someone is always within 64 m, so the terminal, the natives, the boss and any anomalies stay on the POI forever.
The next contract or expedition on that site spawns on top of them. `PlayerNearPoint` (`Planets.cs:293-303`) also
counts ghosts and aghosts.

**Fix:**

- `PlayerNearPoint` ignores ghosts (`GhostComponent`) and dead bodies. `PlayerNear(MapCoordinates, range, ghosts)`
  (`WGContractSystem.Objectives.cs:909`) already leaves ghosts out; reuse it rather than keep two helpers.
- When `ReleaseSite` doesn't delete because someone is near, move the uids into the site's `Leftovers`
  (`WGPlanetPoiSite.Leftovers`, `Content.Server/_WG/PlanetPois/WGPlanetPoiComponent.cs:134`) instead of dropping
  them. Expeditions already use that list for their survivors.
- `ClaimSite` deletes the site's living `Leftovers` (and any non-mob leftovers such as terminals and anomalies)
  before it spawns anything. Keep dead mobs; they're corpses players may still want. Copy the expedition's rule in
  `SalvageSystem.WGPlanetExpeditions.cs:84-94`.
- Brief 02 clears `Leftovers` when an expedition claims a site. Don't edit expedition code here.

## 3. Clear contracts show 0/1 before they're accepted

`TryRollOperation` (`Operations.cs:117-118`) only picks a site for `WGContractClear`, so `contract.Count` stays 0 until
`TryStartOperation` (`Operations.cs:220-240`) rolls the count and spawns the targets. The board shows a wrong count
(`wg-contract-objective-clear`, `({$done}/{$count})`) for the whole time the offer is posted.

**Fix:** roll `contract.Count` from `clear.Targets.Count` in `TryRollOperation`, after the site roll succeeds. In
`TryStartOperation`, spawn that many targets. Keep `contract.Count = contract.Targets.Count` afterwards, for a site
that has room for fewer. This applies to wreck clears in space too, which is fine.

## 4. A chain can drop its next link

The plan calls this a race. It isn't one. `Complete` (`WGContractSystem.cs:364-399`) calls `End`, which releases the
site, then `PostFollowUp` (`Operations.cs:892-906`) holds it again with `HoldSite`, all in one call. The offer is
`ReservedFor` the crew. Nobody can take the site in between.

The real flaw: `PostFollowUp` calls `Build(template, ...)` first, and for a planetside template `Build` rolls a random
world (`RollPlanet`, through `TryRollOperation` or `RollWreck`). If that roll fails, for example when every other
site the template allows is taken, `Build` returns null and the chain ends silently. If it succeeds, the roll is
thrown away because `HoldSite` overwrites it.

**Fix:** when the finished link held a site and the next template is planetside, the roll uses that site's world
and doesn't fail for lack of other free sites. One way is to set `PlanetGround`, `PlanetWorld` and `PreferredSite` on
the contract before the objective roll, and have `RollPlanet` keep a ground already set when its held site is
valid. Log a warning when a follow-up still can't be built, so a broken chain shows up in the server log.

## Tests

Extend `Content.IntegrationTests/Tests/_WG/Contracts/ContractPlanetTest.cs`:

- A tier 4 planetside download spawns exactly one boss over its whole run.
- A construct claim spawns no boss.
- A contract completed with a player standing on the site leaves its spawns in `site.Leftovers`, and the next claim
  of that site removes the living ones.
- A posted Clear offer has `Count > 0` before acceptance.
- Finishing a chain link posts the next link on the same site, even when no other site on that world is free.

Run `ContractPlanetTest` and `ContractRewardCeilingTest`.

## Out of scope

Expedition code (brief 02), markers (07), kits (05), and any change to pay.
