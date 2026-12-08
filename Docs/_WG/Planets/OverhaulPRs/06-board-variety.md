# 06: Contract board variety

**Module:** Contracts (prototypes, with C# only if the den needs it). **Depends on:** none. Read `README.md` in this folder first.

## 1. Colonial Development fills its board with one contract

`WGContractorColonialDevelopment` (`Resources/Prototypes/_WG/Contracts/contractors.yml:148-156`) posts up to
`offers: 6`. Its only template with `weight > 0` is `WGContractOutpostClaim` (`Contracts/caelestinus.yml` near line
769); the other five are chain links with weight 0. `RollOffer` (`WGContractSystem.cs:564-586`) repeats a template only
when nothing else fits, so the board fills with copies of the same offer.

**Fix:** lower Colonial Development's `offers` to 2. Standalone Colonial Development templates are new content and
belong to the content briefs (15-18), not here. If the contractor then shows fewer offers than the owner expects,
that's their call; mention it in the PR.

## 2. The creature den spawns nothing

`WGContractCreatureDen` (`Resources/Prototypes/_WG/Contracts/entities.yml:770-808`) is the target of the planetside
clear contracts ("Destroy every den at the site"). Its description promises "Collapse it before more come out", but
nothing comes out: it is a static, destructible prop.

**Fix:** dens spawn the world's own wildlife, slowly and capped. A shared spawner of fixed prototypes would put Verda
creatures on Fervidus, so:

- Add a small server component and system in the Contracts module. The den spawns one creature from its contract
  world's `Light` fauna pool (`WGContractWorldFaunaPrototype`, `FaunaFor(world)` in `WGContractSystem.Planets.cs:48`)
  every interval while a player is near, with a cap on how many of its own are alive at once. Put the interval, the
  cap and the range in YAML fields.
- Spawned creatures join `contract.Spawned`, so brief 01's cleanup handles them. Strip ghost roles as `PlaceNative`
  does (`Planets.cs:192-202`).
- Start conservative: one creature every 60–90 s, at most 2 alive per den. Say the numbers in the PR.

If you find this needs edits outside the Contracts module, change the description instead and note why in the PR.

## Tests

The prototype change needs the YAML linter. For the den: in `ContractPlanetTest`, a den with a player near it spawns
native fauna up to its cap and no further.

## Out of scope

New contract templates.
