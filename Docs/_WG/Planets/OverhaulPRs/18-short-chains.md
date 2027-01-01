# 18: Short on-planet chains

**Module:** Contracts (prototypes and Fluent). **Depends on:** 15 and 16. Read `README.md` in this folder first.

## Goal

Two short chains, 30–45 minutes in total, that keep a small crew on one world: a lighter option than the outpost
chain, which takes about two hours.

- **Frontier recon** (3 links): road sweep (brief 16), then clear a den near where the sweep ended, then recover a
  black box from that site.
- **Deep survey** (2 links): survey an anomaly on a site, then recover a core from the cavern beneath it (brief 15).

## What exists

- Chains: a template's `followUp` names the next link. Links after the first have `weight: 0` (posted only as
  follow-ups). `PostFollowUp` (`WGContractSystem.Operations.cs:892-906`) posts the next link reserved for the crew,
  and `HoldSite` keeps it on the same site. Brief 01 makes this reliable. The outpost chain in
  `Resources/Prototypes/_WG/Contracts/Contracts/caelestinus.yml` (around lines 769-900) is the model.
- A sweep has no single site and a cavern link has an underground site. Check how briefs 15 and 16 store their sites,
  and make the handoff carry the right one: the last sweep point's area for the den, the surface site above for the
  cavern. Add only the handoff code those two need.

## Design

- Short time limits per link, so the whole chain fits in 30–45 minutes.
- Pay per link at tier 2–3, written into the templates. The chain as a whole should pay about what the same crew
  would earn running separate contracts for the same time, not more.
- Each chain's first link is the only one with `weight > 0`.

## Tests

In `ContractPlanetTest`: each chain posts its next link on the same world and site after the previous one completes.
The new templates pass `ContractRewardCeilingTest`. Run the YAML linter once at the end.
