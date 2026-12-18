# Numob PR completion checklist

Local review of `add/numob-tree` against `085816fa98`, including Wolfgate main through `2ff3ea2bcd`.
Checks below refer to the local branch. GitHub PR #1084 still points at the review baseline.
The owner requested a local PR draft and no publication.

**Performance decision, 2026-12-12.** The PR owner approved a documented exception to the 2 ms target for
this PR. Keep the final measurements and remaining costs here. Track further optimization separately, with the
same workloads and the same contact, wakefulness and completed-work checks.

**Finish line.** A new worker can share survival, commands, movement, reservations and work with existing families.
Giving it a trait and a job requires no edit to the shared root. An interrupted worker either resumes valid work or
releases it for someone else. Ship roles retain their own policies and specialist actions. The three demos in
section 5 show that an animal, a multi-phase boss and a service bot can use the same framework.

## 1. Fix behavior and resource ownership first

- [x] **01 · Preserve task order.** The [HTN planner](../../../Content.Server/NPC/HTN/HTNPlanJob.cs) appends
  child tasks to a queue. Put subtrees last or flatten the sequence in the two seated branches in
  [civilian needs](../../../Resources/Prototypes/_WG/Numob/civilians.yml), the two station branches in
  [crew duties](../../../Resources/Prototypes/_WG/NpcCrew/htn.yml) and the footwork branch in
  [melee](../../../Resources/Prototypes/_WG/Numob/numob.yml). Verify the real plan seats the worker before
  eating or waiting, readies crew before movement or waiting, and enables footwork during melee. Keep upstream
  planner semantics intact. Flag non-final compounds in Wolfgate's editor and tree tests.

- [x] **02 · Make crew air errands reachable.** Route `MobEva` through `WGCrewCompound`. Exercise `SafeAir`,
  `Spare` and `Refill` from the actual crew root. Urgent air needs interrupt work, routine refills respect duty
  vetoes, and a medic can still prioritize a patient. Verify a worker reaches the source, completes the errand and
  returns to duty. Test a removed source and a failed path. A temporarily blocked goal must not become an in-place
  action just because `Goal` returned false.

- [x] **03 · Close every crew work assignment.** Route successful unload, repair and engineer exits through the same
  revision-aware cleanup as [EndJob](../../../Content.Server/_WG/NpcCrew/Systems/WGCrewWorkSystem.cs).
  Check claim acquisition before publishing work. Release claims and progress exactly once without dropping an
  already delivered item. Repair the same wall twice with different workers and reassign delivered cargo.

- [x] **04 · Invalidate walks on cancellation.** Track assignment identity and stage on every walk. Invalidate the
  active-job cache when work changes. Ending a visit or air errand with no replacement must stop its walk. A late
  path result, retry delay or shutdown from the old assignment must leave the new one alone. Test replacement,
  cancellation, a blocked target and a new emergency using the same shared job node.

- [x] **05 · Finish meals safely.** Select the exact wrapper or empty container for disposal. Remove the unrestricted
  `anyHeld` fallback from the bin path. Test a worker holding a tool in the other hand, a missing or full bin and
  an interrupted meal. The worker keeps the tool, leaves the seat and resumes useful work without a retry loop.

- [x] **06 · Share escape behavior.** Provide a common way to get free when movement is required and the game allows
  it. Test a pulled, buckled or contained NPC during flight, danger and ranged combat. Preserve voluntary seating,
  patient transport, surrender and legitimate restraint. An impossible escape must back off.

- [x] **07 · Test lifecycle cleanup.** Audit retained state in jobs, posts, item use, comms and steering. Clear
  round-owned state on restart and release live assignments on death, player takeover, trait removal and deletion.
  Exercise sleep, waking, revival and two rounds in one server. Check stale claims, delayed callbacks and timers.

## 2. Make the shared extension model work

- [x] **08 · Isolate trait slots.** Gate injected branches on active trait ownership. If two traits contribute the
  same subtree, either must enable it and it must run only once. Test two otherwise identical mobs, trait removal,
  family change and prototype reload. Reject invalid slots and cycles. Keep ordering deterministic.

- [x] **09 · Ship one real slot behavior.** Promote crew cowering and shelter into a shared trait and subtree. Use
  the shared wary precondition and teach validation about optional traits. Give the trait to civilians and eligible
  crew. A threatened clerk abandons rounds, flees or cowers, then returns. An unaffected coworker can take the post.
  Keep ship alarm policy in NpcCrew. Verify trader panic and return to trading through the existing
  `WGCowardice → TraderFleeSystem.Spook → MobWary` route before removing any overlap.

- [x] **10 · Define priority once.** Extract shared survival and fight compounds where the ordering matches. Record
  precedence for hazards, surrender, non-fighting moves, attack, fear, station orders, emergency jobs, duty, needs
  and idle. Test the conflicts, including crew continuing peaceful work under stand-down. Keep category order in the
  tree and job priority within a category. Verify debug output distinguishes the selected job from pending work.

- [x] **11 · Simplify crew job selection.** Use the shared routine job path for eligible chefs and bartenders.
  Reuse common steps for Grab and redressing wherever their stage, range and cleanup requirements permit. Replace
  per-system break checks with shared busy state while preserving queued orders, role cover, pest hunts and ship
  readiness. Test simultaneous jobs and a forced return to stations. Keep shuttle console, gunnery and mission decisions local.

- [x] **12 · Unify interruption and recovery.** Share plan cancellation and progress tracking across commands, jobs
  and medic walks. Preserve deferred cancellation during operator execution, moving goals and legitimate waiting.
  Define which assignments resume, restart or release on interruption. Revalidate target, tools and claims on
  return. Test an interrupted repair, a reassigned patient and a suspended order expiring during an override.

- [x] **13 · Consolidate reservations.** Extend the existing priority and bumping rules to support capacity.
  Replace the work board's parallel assignment index where possible. Specify whether a shared post produces one
  result per visit or per worker. Test capacity two with three workers, two mobs seeking one loose item, a pilot
  reclaiming a seat, and a bumped worker releasing only its old claim.

- [x] **14 · Give each walk one path owner.** Reuse the path from `MobPickJobGoalOperator` in `MoveToOperator`.
  Count path requests for a fresh same-grid walk and a replan. Share dock routing across eligible goals and keep
  the final destination distinct from the current waypoint. Check existing medic, work and Grab waypoint callers
  before adapting them. Test commands, errands, pursuit, return home and NpcIntents on a rotating docked ship,
  then undock mid-walk. Never act at an intermediate waypoint.

## 3. Remove conflicting sources of truth

- [x] **15 · Consolidate perception and incident reports.** Expose opt-in neutral sightings and group contact loss.
  Let crew security and alerts consume those results. Share report cooldowns and deduplication where equivalent.
  Keep authorization, ship incidents, headset checks and radio delivery in crew code. Verify an authorized visitor,
  an intruder leaving sight and a ship incident received once. Preserve global stealth reveal behavior.

- [x] **16 · Separate recent danger from attacker history.** Share the damage attribution check and define the
  difference between current threat, provocation, timed grudge and historical credit. Migrate or explicitly retain
  all three `Struck` readers in AdsIncursion, Encounters and bartender orders. Audit NpcIntents expiry and
  non-Numob behavior before merging records. Test multiple attackers, forgiveness, reward credit and expiry.

- [x] **17 · Share safety checks and tune by trait.** Apply crew pursuit vetoes for unsafe air and pending blast
  areas to eligible non-crew mobs. Preserve immunity and intentional family exceptions. Consolidate equivalent
  unseen-time, rally-hold and equipment checks. Move shared healing and grenade thresholds into component data.
  Test two families with different settings and verify existing crew friendly-fire and difficulty behavior.

- [x] **18 · Reduce tree and module coupling.** Move Crew, CrewBody, Traders and CavernRaiders definitions to their
  owning modules without changing IDs. Audit the generic HTN failure backoff under Traders. Consolidate equivalent
  heal, rearm, wait and find branches, preserving fallback paths, search ranges and carried-item behavior. Use
  `MobAlertLevelPrecondition` in a real branch or retire it and correct the guide. Keep specialist roots where they
  express different policy.

## 4. Validate the complete PR

Run the final checks on a build that includes tasks 24–27 and the three demos below.

- [x] **19 · Validate the authoring workflow.** Extend `MobJobTest` and `NumobRequirementsSystem` to validate list
  filters, stage names, category coverage and expected jobs reachable from each root. Add negative fixtures for
  an unreachable crew air job and an unrelated trait acquiring a slot. Check server-only prototype registration,
  editor summaries, schema freshness and explicit blackboard reads and writes. Round-trip a new worker in the editor.

- [x] **20 · Make decisions inspectable.** Replace concrete operator scans for combat target ownership, breaks and
  seating with explicit plan metadata or lifecycle hooks. Centralize shared blackboard keys. For watched NPCs,
  record the actual rejected condition, selected branch, claim owner and interruption reason. Inspecting a decision
  must not reroll chance, change reservations or overwrite a chore's target.

- [x] **21 · Measure cost before and after.** Run the explicit `NumobLoadProfileTest` scenarios on the same machine
  and build configuration. Include 100 idle mobs, 100 in combat, 100 civilians, and six crew with six boarders
  on a moving ship. Record AI and whole-tick time, planning delay, awake/contact counts and completed visits.
  Compare with the [existing measurements](README.md#cost). Target 2 ms of AI per tick for 100 awake mobs.
  If still over, record the remaining cost and obtain an explicit budget decision before calling performance done.

  Profile duplicate path requests first. Then measure sense and cover lookups, hearing range, sleeping EVA updates,
  global morale events, squad scans and per-job stage queries. Preserve visibility, hearing and off-screen duties.
  Retain optimizations that improve measured cost without reducing useful work.

- [x] **22 · Run end-to-end regressions.** Use `Tools/_WG/Testing/test.ps1` for focused fixtures and the full suite.
  Exercise the real planner through movement, interruption and recovery. Include civilian, crew, trader, raider,
  fauna and legacy-root scenarios, player possession, faction changes and both conversion switches. Keep the
  single-brain test current. Record failures with output and distinguish local results from PR checks.

- [x] **23 · Verify packaging and handoff.** Build affected projects, start a headless server and check for
  `[ERRO]` and `[FATL]`, run `dotnet run --project Content.YAMLLinter -c Release`, and start a real client to check
  for `Sandbox violation` and prototype errors. Update the guide, examples, generated node schema and module docs.
  Run `python Tools/_WG/Ci/modules.py --write`, `--check` and `--pr-check origin/main`. Complete the PR template,
  changelog, port credits, test instructions and media. Verify checks on the Wolfgate PR.

## 5. Support behavior patterns, boss phases and bot routes

- [x] **24 · Add reusable behavior patterns.** Let authors define ordered sequences, loops and weighted choices
  in YAML. Track progress per mob across replans. Test two mobs running the same pattern independently and
  interrupt one mid-sequence. Verify it resumes at the intended step or restarts safely if its target is gone.

- [x] **25 · Add behavioral phases.** Let health thresholds, elapsed time, environmental conditions, Director
  state or external events trigger a change of pattern. Define how competing triggers resolve and whether a
  phase can repeat. Test crossing multiple thresholds at once, healing and interrupting a phase transition.
  Keep Director-specific decisions in the owning module.

- [x] **26 · Expose Fauna abilities to HTN.** Let a pattern select an existing Fauna action and wait for its
  wind-up and recovery. Preserve cooldowns, range checks and telegraphs. Verify that automatic ability selection
  cannot double-fire a scripted action and that losing a target mid-wind-up leaves the mob able to act again.

- [x] **27 · Make patrol routes configurable.** Extend `MobPatrol` with ordered, random, looping and ping-pong
  routes, per-waypoint waits and resumable progress. Preserve module-supplied patrol points. Test a blocked
  waypoint and a service call that interrupts a route on a moving grid.

### Demonstrate all three cases

Include spawn instructions and verify each example with the real planner. Record the observed behavior in the PR.

- [x] **Simple animal.** Configure an animal entirely with existing traits. Show it idling, responding to danger
  and returning to its routine without a custom root or species-specific code.
- [x] **Multi-phase boss.** Show a recognizable, telegraphed sequence with a recovery window. Trigger a phase
  change and verify the new pattern replaces the old one without overlapping actions.
- [x] **Service bot.** Show a cleaning bot following a route, leaving it to clean a spill and resuming at the
  expected waypoint without repeating completed work.

## Verification notes

| Items | Evidence and scope |
|---|---|
| 01–02 | `StationReadinessAndFootworkPrecedeTheirActions` and `AirAndBreakPlansFromCrewRoot` run HTNPlanJob. `DeckhandWalksForAirAndReturnsToRepair` uses a real deck, reachable spare and unfinished repair. |
| 03–05 | `CrewRepairsWithRealTool`, `CrewCarriesSuppliesHome`, `CrewSkipsFailedWorkTarget`, `CancellationAndLateShutdownRespectWalkIdentity`, `SharedPostsAndMealCleanup` and `DisposalPreservesToolsWhenBinRefusesOrDisappears`. A disposal blacklist simulates refusal since the stock unit has no capacity limit. |
| 06–07 | `EscapeRespectsTreatment`, `EscapeFollowsStorageRules`, `NumobLifecycleTest`, `RemovingBartenderCancelsPendingPour` and both variants of `ChefCooksMissingDishFromStores`. The round test uses the real lobby ticker twice on one server. |
| 08–09 | `NumobTraitSlotTest` changes the assigned traits and family and refills the slot. The editor tests cover an unrelated owner, an unknown slot and a cycle through another slot. `FlightAndRecovery`, `WorkersSharePostsAndRespectSkills` and `CowardiceTest` cover flight, handoff and trading. |
| 10–12 | `NumobArbitrationTest`, `GeneralQuartersSendsCrewToStations`, `WGCrewBartenderTest`, `APatientWhoWalksOffIsLetGo`, `SuspendedOrderExpiresDuringOverride` and the repair interruption scenario. |
| 13–14 | Capacity two with three claimants, competing loose-item pickups, pilot seat priority, a replan reusing steering, a rotated dock and undocking during a crossing. See `NumobErrandTest`, `MobJobGoalTest`, `NumobReachTest` and `PilotTakesSharedChairFromGunner`. |
| 15–17 | `CrewBoardingRules`, `CrewIncidentReportsRequireRadio`, `CrewAlertScopeAndDecay`, `NumobGrudgeTest`, `EndingOneGrudgeKeepsOtherThreatsAndHistoricalCredit`, `NumobEvaBreathTest` and `NumobGrenadeTest`. Encounter reward credit continues to read the historical record. |
| 18–20 | The owning modules keep their family IDs. Picking up a found item, rearming, combat and standard pauses are shared. Calm treatment keeps its carried-only search and fallback. `MobJobTest`, `NumobSchemaTest`, `NumobTreeTest` and `NumobLiveEditTest` check the authoring path. The editor saved and reparsed a new five-branch worker root and family assignment in memory, retaining the original tree. Repeated `Explain` calls leave watched plans unchanged. |
| 24–27 | `NumobPatternTest` exercises independent cursors, changing targets during wind-up, health and signal transitions, healing, the four patrol modes, service interruption, rotation and a blocked waypoint. |

### Recorded demonstrations

Spawn instructions are in [Trying the examples](README.md#trying-the-examples).
The test sets a known threat so the reaction is deterministic. It shortens the dragon's configured hold
to verify the telegraph still imposes its own minimum, and extends the cleaner's wait to observe the stop.

- `WGTimidGoat` went from wander to bolt and back to wander. The clerk followed the same path after holstering.
- `WGPatternDragon` scheduled breath for 211.17 s on the server clock. The target disappeared during wind-up.
  The recovery deadline held to 213.17 s and phase one began a charge at 213.23 s against a replacement.
- `WGRouteCleaner` waited at waypoint 1, removed a spill after grid rotation and resumed waypoint 1.
  It set out for waypoint 2, then reversed toward 1 on a no-path result.

### Local regression results

`Tools/_WG/Testing/test.ps1 -Workers 6` rebuilt the projects and passed on `87fc4e764f`.
The standard runner excludes ShipyardTest. Explicit load profiles ran separately.

| Test group | Passed | Skipped | Failed |
|---|---:|---:|---:|
| Unit | 2,834 | 1 | 0 |
| Entity | 3 | 2 | 0 |
| Main integration | 8,466 | 22 | 0 |
| **Total** | **11,303** | **25** | **0** |

The main XML includes 103 Numob, 300 crew, 9 vehicle crew, 26 trader, 12 intent, 12 cavern,
201 Remade, 150 encounter, 5 dialogue and 5 cowardice cases. All 823 passed. The focused run
passed 93 cases. A separate nine-case run covered the restart, lobby sizes and earlier failures.

The first full run reported two failures. `GunnerShootsAHostileAndHoldsFireOnFriends` reported
`Expected: less than 5 / But was: 5`. The neutral carp could choose to leave the crew alone.
The fixture now assigns a hostile faction and retains the friendly check. The 800×600 lobby test
reported `ReadyButton / Expected: True / But was: False`. The new round-restart fixture now
requests pool cleanup. Both cases passed in isolation and in the full rerun.

### Packaging and review

- The final DebugOpt build targets `Content.IntegrationTests` and its server, client, shared and unit-test dependencies.
  The headless server reached Ready and a real sandboxed client reached InGame over loopback. Logs had no
  `[ERRO]`, `[FATL]`, prototype failures or sandbox violations. The client logged warnings for numeric localization IDs.
- `dotnet run --project Content.YAMLLinter -c Release` reported `No errors found`. The builds include compiler
  and package warnings. The editor passed `node Tools/_WG/Numob/editor/validate.mjs` and all three
  `node --test Tools/_WG/Numob/editor/model.test.mjs` cases.
- Module generation, `--check`, `--pr-check origin/main` and `--pr-check vanguard/main` passed. The second base
  is the actual Wolfgate merge base. The local merge retains the newer hearth cooking path.
- The owner requested a local handoff on 2026-12-12. The draft includes the original Numob credit to
  TheSlapper (#1072), migration notes, changelog, the recorded planner diagram and instructions. This pass
  added no outside ports. The author confirms the two personal review statements before posting.
- Reading [PR #1084](https://github.com/VanguardControl/Wolfgate/pull/1084) at `085816fa98` showed Diff, Label,
  labeler, prtitlecase and size-label passing. CodeRabbit skipped. GitHub has no results for these unpublished changes.

### Local performance evidence, 2026-12-12

Both runs used this workstation, DebugOpt, one worker and the same four explicit tests. Each scenario
sampled 300 ticks at 30 Hz after warm-up. Left is `085816fa98` and right is the integrated branch.
Times are milliseconds per tick. The last three columns are shares of sampled actors. Waiting means an
outstanding planning job, not an elapsed duration. The planning and active-plan counts can overlap.

| Scenario | AI | Whole tick | Waiting | Awake | Has a hostile |
|---|---:|---:|---:|---:|---:|
| 100 idle | 3.681 → 2.734 | 7.818 → 6.503 | 7.5 → 11.5% | 100 → 99% | 0 → 0% |
| 100 fighting | 13.595 → 13.295 | 28.030 → 27.811 | 34.6 → 49.2% | 92 → 94% | 100 → 99.5% |
| 100 civilians | 2.501 → 2.479 | 6.986 → 6.640 | 10.7 → 11.5% | 100 → 100% | 0 → 0% |
| 6 crew and 6 boarders on a moving ship | 1.286 → 1.218 | 4.221 → 4.015 | 12.5 → 15% | 100 → 100% | 100 → 100% |

All actors survived. Workers completed visits at 38 of 40 desks in each run. The share working rose from
15% to 19%. The combat run held plans on 86% of samples both times. These individual measurements vary
with path demand and random choices. The [older guide runs](README.md#cost) counted a narrower set of systems.
The same-machine combat baseline was already above those earlier figures.

```powershell
Tools/_WG/Testing/test.ps1 -Workers 1 -Integration -Where "test =~ 'NumobLoadProfileTest.Profile(Mobs[(]100,|CrewOnMovingShip|Civilians)'"
```

**Optimization follow-up.** The 2 ms budget remains open for all three 100-actor cases. The owner accepted
the exception for this PR. Investigate the increase in waiting first. Combat spent 5.359 ms in NPC execution,
5.094 ms in senses and 0.741 ms in pathfinding. Idle pathfinding fell from 1.737 to 0.853 ms.
`SharedWalkRequestsOnePathThenReusesSteering` checks the fresh request and replan separately.

A separate instrumented pass measured 4.589 ms per tick for combat sense passes, 1.878 ms for 87,272
cover rays over the sample, 0.191 ms for cover avoidance, 0.070 ms for hearing and 0.034 ms for squad
updates. Timings are inclusive and overlap. The civilian workload made 14,540 job queries but evaluated
each provider only 1,811 times, taking 0.038 ms per tick for the combined lookup. The ship run made 117
awake EVA checks at 0.007 ms per tick. No sleeping EVA check or global morale state change ran in these
samples. Add a sleeping population and casualty workload before drawing conclusions about those paths.
The diagnostic probes were removed for the comparison above. Keep contact rates, visits and off-screen
duties visible alongside any future timings.

### Crew and encounter follow-up

Local DebugOpt run after the crew and encounter changes, using the command above. Each row covers 300 ticks.
An NPC can retain a running plan during replanning. The last column counts samples that still had the same
planning request as the previous sample 30 ticks earlier.

| Scenario | AI ms/tick | Wall ms/tick | Waiting | Waiting with no plan | Repeated request |
|---|---:|---:|---:|---:|---:|
| 100 idle | 3.226 | 6.251 | 9.7% | 19/1000 | 0 |
| 100 fighting | 11.666 | 26.681 | 29.2% | 62/1000 | 25 |
| 100 civilians | 2.980 | 7.882 | 14.5% | 25/1000 | 0 |
| 6 crew and 6 boarders on a moving ship | 1.194 | 3.771 | 10.0% | 1/120 | 0 |

All actors survived. Combat had 91% awake and 99.9% hostile contact. The ship had 100% of both. The
civilians visited 38 of 40 desks. Before the final sensing changes, the fight measured 14.934 ms of AI
per tick with 50 repeated requests. The final pass reuses the faction index, stops scoring once a candidate
cannot be beaten and lets an active combat task switch comparable targets without an immediate extra replan.
These are single runs with variable path demand. Large fights still have planning delays and all three
100-actor cases still exceed the 2 ms budget.

## Follow-ups that can ship separately

| Area | Next useful increment |
|---|---|
| Work distribution | Dynamic maintenance, medical and logistics requests, capability matching, tool retrieval and stowing, cooperative jobs and handoffs. |
| Civilian life | Schedules, sleeping, social behavior, personalities, non-combat memory and utility scoring for optional activities. |
| Coordination | Generalized muster geometry, distinct squad orders and roles, shared pack and lurk transitions, an area director and incident-aware barks. |
| Content migration | Port remaining Fauna trees only after parity tests. Trial family relations, warnings and mercy with one family first. |
| Remade migration | Keep the Director in charge of encounter pacing and objectives. Adopt shared patterns for individual creatures in a separate PR. |
| Further consolidation | Evaluate shared seat and facing operators, post versus leash ownership, damage scaling and friendly-fire policies with a second consumer. |
| Operations | Live work-board inspection, larger mixed-population profiles and simulation frequency changes guided by the measurements. |
