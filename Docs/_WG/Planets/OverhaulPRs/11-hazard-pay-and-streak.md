# 11: World hazard pay and same-world streak

**Modules:** Contracts and PlanetExpeditions. **Depends on:** the owner's decision below. **Don't start until the
owner has answered it.** Read `README.md` in this folder first.

## What the plan asks for

- A per-world pay multiplier on planetside contracts: Asclepiu (Verda) 1.0×, Merak 1.15×, Fervidus and Thrascias
  1.4×, Aerumna 1.65×, Carcinoma 2.0× (Carcinoma only for warrants and expeditions; contracts stay off it through
  `ExcludedWorlds`, `WGContractSystem.Planets.cs:20`).
- A same-world streak: +10% per planetside contract or expedition finished in a row on the same world, up to +30%,
  shown in the completion message.
- Expedition pay raised from briefcases to world-scaled cash: Asclepiu 35k, Merak 45k, Fervidus and Thrascias 75k,
  Aerumna 115k, Carcinoma 160k, plus standing.

## Why it waits

1. **Planetside contracts already pay well.** Tier 2 planet templates pay 65–75k (`WGContractAsfPlanetFieldData`,
   `WGContractColonyPlanetDens`), and tier 4 pays 150–175k (`WGContractMarshalsPlanetPurge`, `WGContractOutpostHold`).
   With 1.65× and +30%, a tier 4 job on Aerumna pays about 375k. `ContractRewardCeilingTest`
   (`Content.IntegrationTests/Tests/_WG/Contracts/ContractRewardCeilingTest.cs:19`) caps tier 4 at 245k per crew
   member. The plan's answer is to update the test, which moves the cap to fit the change.
2. **Expedition pay already scales by world.** Each POI table has a difficulty (Moderate on Verda and Merak, Hazardous
   on Fervidus and Thrascias, Extreme on Aerumna and Carcinoma; `Resources/Prototypes/_WG/PlanetPois/tables.yml`),
   and the difficulty picks the briefcase: 20k, 40k or 70k (`Resources/Prototypes/_NF/Catalog/Fills/Items/briefcases.yml`).
   A world multiplier would stack a second scale on top.
3. **The streak is defined two ways.** The plan says it resets when you "return to space" in one place, and when you
   finish a space contract or change worlds in another. It doesn't say whether it counts per crew or per contract
   holder.
4. **Pay should follow the sector economy.** The economy is designed in `Docs/_WG/TradeGoods/DESIGN.md`. Read it before
   proposing numbers.

## The owner decides

- Whether harder worlds pay more through a multiplier, or through templates written per world (the way expeditions
  already do it through difficulty), or not at all.
- If there is a multiplier: does it replace part of today's pay or add to it, and does the tier ceiling move?
- Whether the streak exists. If it does: per crew or per holder, and what resets it.
- What expeditions should pay, and whether that pay should go to bank accounts instead of briefcases.

When you pick up this brief, give the owner a short proposal covering these questions, with example totals for one
tier 2 and one tier 4 contract on Verda and on Aerumna. Implement only what they approve.

## When approved

- Put world multipliers in data (a field on the world's fauna prototype `WGContractWorldFaunaPrototype` or on the
  planet surface prototype), not in a C# switch on prototype IDs.
- Apply them where the offer's pay is fixed (`Build`, `WGContractSystem.cs:600` onward), so the board shows the real
  pay.
- Keep `ContractRewardCeilingTest` passing at whatever ceilings the owner sets.
