# Planetary overhaul: pull request briefs

`PLANETARY_OVERHAUL_PLAN.md` split into pull requests that each build, test and ship on their own. Give one brief to one
agent. A brief plus this page is all the agent needs; where a brief corrects the plan, follow the brief.

Line numbers were taken at commit `0782823fd9`. Find the code by the name given if it has moved since.

## Rules for every brief

- Read `AGENTS.md` first. It covers modularity, markers, Fluent, sandbox traps, the one-subscriber rule and licensing.
- Leave the work staged. Don't commit, push or open the pull request; the owner does that. Put the suggested pull
  request title, the description and the `:cl:` changelog in your final message.
- Before any build or test, check that no dev server or client is running from `bin/` (it locks the build): use
  `Get-CimInstance Win32_Process` and match the command line, not `Get-Process`. If one is running, work in a git
  worktree.
- Iterate without building after every change. Build the affected projects once at the end, then run the targeted
  test fixtures with `Tools/_WG/Testing/test.ps1 -Test <Fixture>`. Run the full suite and the YAML linter at most
  once, at the end, and only when the brief changes prototypes. After the Release linter, rebuild DebugOpt with
  restore before running any test with `--no-build`.
- Never trust a `dotnet` exit code read through a pipe. Check that the new tests ran.
- Don't change reward ceilings (`ContractRewardCeilingTest`) or add pay multipliers. Brief 11 is the only one that
  touches the pay model, and it waits on the owner's decision.
- Run `python Tools/_WG/Ci/modules.py --write` after adding, moving or removing a `_WG` file or a marker, then
  `--check`.
- When a brief says to investigate, find the cause before you edit, and state the cause in the PR description.
  If the cause isn't what the brief expects, fix the real cause or stop and report it.

## The briefs

Group A has no design questions, and none of its briefs blocks another.

| # | Brief | Module | Depends on |
|---|---|---|---|
| 01 | [Contract site cleanup](01-contract-site-cleanup.md) | Contracts | none |
| 02 | [Expeditions hold their site](02-expedition-site-hold.md) | PlanetExpeditions | none (pairs with 01) |
| 03 | [PDA accepts drop at the right board](03-pda-board-choice.md) | Contracts | none |
| 04 | [Field-data terminal and ground marker](04-field-data-terminal.md) | Contracts | none |
| 05 | [Construction kit fixes](05-construction-kits.md) | Contracts | none |
| 06 | [Contract board variety](06-board-variety.md) | Contracts | none |
| 07 | [Contract sites on planet signals, waypoints across maps](07-signals-and-waypoints.md) | Contracts, PlanetSignals | none |
| 08 | [Mechanic shop air](08-mechanic-shop-air.md) | PlanetPois | none |

Group B is stay-on-planet logistics.

| # | Brief | Module | Depends on |
|---|---|---|---|
| 09 | [Planetside boards and turn-in pads](09-planetside-boards.md) | Contracts, PlanetCargoHubs | 03 |
| 10 | [Supply drop pods and extraction beacons](10-drop-pods-and-beacons.md) | Contracts | 05, 09 |
| 11 | [World hazard pay and same-world streak](11-hazard-pay-and-streak.md) | Contracts, PlanetExpeditions | **owner decision** |

Group C is Planetary Warrants and expeditions.

| # | Brief | Module | Depends on |
|---|---|---|---|
| 12 | [Planetary Warrants](12-planetary-warrants.md) | PlanetWarrants (new) | none |
| 13 | [Comms restoration bounty](13-comms-restoration-bounty.md) | PlanetWarrants, PlanetComms | 12 |
| 14 | [Expeditions join the world's flow](14-expedition-flow.md) | PlanetExpeditions | 02; 12 for one optional part |

Group D is new planet content.

| # | Brief | Module | Depends on |
|---|---|---|---|
| 15 | [Cavern contracts](15-cavern-contracts.md) | Contracts | 01 |
| 16 | [Road sweep contracts](16-road-sweep-contracts.md) | Contracts | 01 |
| 17 | [Ecology supply contracts](17-ecology-supply.md) | Contracts | 09 |
| 18 | [Short on-planet chains](18-short-chains.md) | Contracts | 15, 16 |

Player reports with nothing to do with planets. Each one ships alone.

| # | Brief | Report |
|---|---|---|
| B1 | [Gunship aggro outside its warning zone](B1-gunship-aggro.md) | #1842 |
| B2 | [Slimes latch onto slimes](B2-slime-latch.md) | #1924 |
| B3 | [Chimera duplicates medical-bounty patients](B3-chimera-medical-bounty.md) | #1921 |
| B4 | [Liftoff stuck on "needs more kW"](B4-liftoff-power.md) | #1843 |

The player report file the plan cites (`wolfgate-feedback-2026-12-08-13-37-31.json`) isn't in the repo. Each brief
quotes the report as the plan gives it.

## Where a brief corrects the plan

- Plan bug 1.1.7, the follow-up "race", isn't a race. `Complete` releases the site and `PostFollowUp` holds it again
  in one call, and the offer is already reserved for the crew. Brief 01 fixes the real, smaller flaw.
- Planetary Warrants pay the players who damaged the target, and their crews. They don't pay everyone within 64 m.
- Expedition pay already scales by world, through the POI table's difficulty. No brief adds a second scale; brief
  11 decides the pay model.
