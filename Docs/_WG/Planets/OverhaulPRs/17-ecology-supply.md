# 17: Ecology supply contracts

**Module:** Contracts (prototypes and Fluent; C# only if a needed hook is missing). **Depends on:** 09, which lets
planetside supply contracts be handed in at cargo hubs and outposts. Read `README.md` in this folder first.

## Goal

Supply contracts that ask for what a world grows: native plants from LivingWorld and wild slime extracts or cores
from WildSlimes. They can be handed in on the planet.

## What exists

- Supply contracts: `WGContractSupply` asks for goods lines, packed in a crate (`WGContractSystem.Objectives.cs`,
  `TryRoll` and the crate checks around `OnCrateClosed`).
- Each world's flora: find the LivingWorld module's plant prototypes per world. Wild slimes:
  `Content.Server/_WG/WildSlimes`, habitats in `WGWildSlimeHabitatPrototype`
  (`Content.Shared/_WG/WildSlimes/WGWildSlimeHabitatPrototype.cs`), slime products in the Xenobiology module.
- Brief 09's turn-in helper decides where a planetside delivery counts.

## Design

- Write one or two templates per standard world (not Carcinoma), each asking for things found on that world. A
  world's ask should name something only that world has, and nothing that needs a lab to make.
- Decide how a template is tied to its world. If `WGContractSupply` has no `planet` option yet, add the smallest one
  that lets brief 09's turn-in rule apply and the board name the world.
- Pick contractors that would want the goods (Anomalous Lab, Colonial Development, the Colony). Tier 1–2 pay,
  written into the templates.
- Check every requested prototype exists and can be gathered by players in a normal round.

## Tests

The new templates pass `ContractRewardCeilingTest`. Add a test that each template's goods can be resolved. Run the YAML
linter once at the end.
