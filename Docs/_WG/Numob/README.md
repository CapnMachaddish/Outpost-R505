# Numob

Numob is Wolfgate's shared NPC AI. A mob's family decides how it behaves: soldiers use cover and shoot in turns, a
pack surrounds its prey, zombies stand still until they see a hostile. Nothing is written per mob.

NPC ship crew (`Crew` family) and killable traders (`Traders` family) have `always: true`, so numob runs them
whatever the cvars say. Simple mobs of a `convert: true` family are converted as they spawn. JudgeLine, NpcDialogue,
NpcIntents and CavernEncounters command mobs. NpcCrew, NpcIntents, Traders and Remade run jobs through `IMobJob`.
Ship crews build breaks and chores from the errand nodes. The arena map has a room per family.

Modules built on numob, such as NpcCrew, keep their own names and use numob's events, commands and jobs. Numob
refers to NpcCrew only in `MobEvaGearSystem` (`WGCrewEvaSystem` for helmets, `WGCrewSystem` for the home grid),
`MobCrewHuntsPrecondition` (`WGCrewComponent`) and the `numobcrew` command (`Ship/NumobCrewCommand.cs`).

## Glossary

- **Numob** - this system. Its main system, component, cvars, commands and files are named `Numob` or `numob`.
  Other parts use the `Mob` prefix (`MobSenses`, `mobFamily`, `mob_traits.yml`).
- **Simple mob** - a mob whose original root task is in a `mobConvertRoots` list, such as `SimpleHostileCompound`.
- **Root task** - the HTN task a mob runs (`rootTask` on `HTN`). The default is `WGNumobCompound`. A family can name
  another with `root`.
- **Original root task** - the root task on the mob's prototype. A mob numob doesn't take keeps it. A mob that loses
  `Numob` goes back to it.
- **Branch** - one entry of a root task: preconditions, then the tasks to run when they all pass.
- **Subtree** - a named `htnCompound` in `numob.yml` that branches of several roots run, such as
  `WGNumobFleeCompound`.
- **Requirement** - a component an HTN node needs. A branch with a node whose requirement the mob lacks never runs.
- **Family** - a `mobFamily` prototype: which mobs it matches and which traits they get. Zombifying, or any faction
  change on a spawned mob (`NpcFactionSystem.RefreshFactions` raises `NpcFactionsChangedEvent`), picks the family
  again at the next update and swaps traits and root task. A numob mob whose new factions only reach the catch-all
  family keeps its family.
- **Trait** - a `mobTrait` prototype: a list of components with values.
- **Layer** - the slot a trait fills: Body, Doctrine, Ability or Tuning.
- **Convert** - numob adds `Numob` to a simple mob of a `convert: true` family as it spawns and swaps its root task.
  The mob stays on numob whatever the cvars are later set to.
- **Hostile** - an entity the mob knows of and is hostile to by faction.
- **Known hostiles** - one list, `MobSensesComponent.Known`. Sight, hearing, hits, allies' alerts, squad memory and
  radio reports fill it. A module outside numob adds to it only through `MobSensesSystem.Report`.
- **Target** - the one hostile the mob fights. The senses keep the best hostile under the blackboard key `WGHostile`
  (`NumobBlackboard.Hostile`) and set `Target` only while the mob runs a fight. A chore that keeps its own entity in
  `Target` is never turned onto a hostile.
- **Held hostile** - a hostile the mob tracks but never targets. A module's rule only lets it cover the hostile
  (`MobOverwatch`), enough of its squad already go after it unseen (`MobSquad.hunters`), or a wary mob only fears it.
- **Threat** - whoever last hurt the mob (`MobSensesComponent.Threat`). With `MobWary`, also what it watches or runs
  from, or only the spot that came from.
- **Ally** - a living mob of the same or a friendly faction.
- **Group** - the side a mob fights for on a grid (`MobGroupKey`): its leash home grid and lowest faction ID, unless
  its family names another (crew use crew name and post grid). `MobGroupSystem` holds every group and re-derives
  keys every second. Squads, hives, packs, herds, lurkers, leaders, grenade cooldowns and comms nets use it. Who
  counts as a mob's own is asked of the group. Ally status only decides whom a mob spares and alerts.
- **Squad** - the mobs of one group within `squadRange` of its first member. Fight roles: Line, Flank, Suppress, Rest,
  and in a retreat FallBack and Cover.
- **Squad confidence** - 0 to 1 per squad, from members alive, their health, own guns against hostile guns, a living
  leader and members fleeing.
- **Awareness** - 0 to 1, how close a mob is to noticing a hostile it can see or hear. At 1 the hostile is known.
- **Difficulty** - aim, awareness, tactics and toughness scales on the mob, grid or map. The server difficulty applies
  by default. 1 is normal.
- **Alert level** - `MobSensesComponent.AlertLevel` (Calm, Uneasy, Searching, Alerted, Engaged), worked out each sense
  pass. `MobAlertLevelPrecondition` reads it.
- **Alert** - a position the mob has not itself seen a hostile at. Contact: an ally sees a hostile there. Loud: a
  gunshot or hit came from there. Quiet: the target was lost there.
- **Asleep** - paused with no player in range (`npc.pause_when_no_players_in_range`), as every NPC. The sleep pass is
  numob's (`NPCSystem.Sleep.cs`). A module keeps an NPC awake by answering `NPCStayAwakeEvent`, as crew with work do.
- **Dormant** - standing still until it sees a hostile (`MobDormant`).
- **Home** - where the mob stood when numob started on it.
- **Home area** - a box on a grid that a group of mobs belongs to. It is the leash of a mob with `area: true` on
  `MobLeash`.
- **Built-in gun** - the gun component on the mob's body.
- **Kit** - a `mobWeaponKit` prototype: weapon, ammunition, off-hand item and sidearm that replace the built-in gun.
- **Marker item** - the worn item that names a mob's kit.
- **Decision** - one entry in a mob's log of what it chose to do.
- **Bark** - a short spoken line.

## Where everything is

- `Resources/Prototypes/_WG/Numob/mob_families.yml` - the families. Start here.
- `Resources/Prototypes/_WG/Numob/mob_traits.yml` - the traits. A module's own family and traits stay in its folder:
  `Traders/numob_family.yml` and `Traders/numob.yml`, `NpcCrew/numob_family.yml` and `NpcCrew/skills.yml` (crew
  skill), `CavernEncounters/numob_family.yml`, `ShipTactics/numob.yml` (ship doctrines and tempers),
  `ReaverCampaign/numob.yml` and `AdsIncursion/numob.yml`.
- `Resources/Prototypes/_WG/Numob/numob.yml` - the default root task `WGNumobCompound` and the shared subtrees.
  Content developers do not edit it.
- `Resources/Prototypes/_WG/Numob/family_roots.yml` - root tasks for families that run only some branches.
- `Resources/Prototypes/_WG/Numob/civilians.yml` - the WGCivilians family and its root.
- `Resources/Prototypes/_WG/Numob/patterns.yml` - the scripted-ability and slot examples.
- `Resources/Prototypes/_WG/Numob/shelter.yml` - the WGShelter trait.
- `Resources/Prototypes/_WG/Numob/mob_places.yml` - the place kinds.
- `Tools/_WG/Numob/editor/` - the behaviour editor. It reads the node schema `Tools/_WG/Numob/numob_nodes.json`.
- `Resources/Prototypes/_WG/Numob/mob_kits.yml` - the kits.
- `Resources/Prototypes/_WG/Numob/mob_hazards.yml` - the hazard sets: entities and tile effects that are hazards.
- `Resources/Prototypes/_WG/Numob/mob_difficulty.yml` - the difficulty tiers.
- `Resources/Prototypes/_WG/Numob/morale_signals.yml` - the icons for a fleeing and a surrendered mob.
- `Resources/Locale/en-US/_WG/Numob/barks/` - the bark sets, one `.ftl` per set.
- `Resources/Prototypes/_WG/Numob/mob_spawners.yml` - one spawner marker per mob, used by the arena.
- `Resources/Prototypes/_WG/Numob/mob_areas.yml` - the home area marker `WGNumobAreaMarker`.
- `Resources/Maps/_WG/Numob/numob_arena.yml` - the arena map.
- `Resources/Maps/_WG/Numob/numob_demo.yml` - the demo base.
- `Content.Server/_WG/Numob/` - the components and systems, with the preconditions and operators under `HTN/`.
- `Content.IntegrationTests/Tests/_WG/Numob/` - the tests.

## How a mob gets its behaviour

1. The mob has a `Numob` component, from its prototype or added by conversion.
2. `MobFamilySystem` matches the mob to a family by faction, parent prototype or whitelist. The highest `priority`
   wins.
3. The family lists traits. Layers apply in this order, whatever the written order:
   - **Body** - what the mob is: its senses and leash values. One per mob.
   - **Doctrine** - how it fights and groups. One per mob, or none.
   - **Ability** - one behaviour, such as opening doors, searching, talking or carrying a kit. Any number.
   - **Tuning** - changes values only, on components the mob already has. Any number.
   A module adds traits for one mob, such as a crewman's skill, by answering `MobCollectTraitsEvent`. They merge after
   the family's and before those named on the mob's `Numob`. When the answer changes, the module calls
   `NumobSystem.ReapplyTraits`. With the same components the values change in place and the mob keeps what it knows.
   Otherwise the old traits come off first.
4. A trait can list others in `includes`. An included trait merges just before the one that lists it, so the
   listing trait's values win. Humanoid includes the abilities most people have, Soldier those of a squad fighter. A
   family drops an included trait with `without`.
5. Values merge one by one, and a trait lists only what it changes. A trait with a `parent` (the `RealWeapons`
   variants) starts from its parent's components and layer. A value on the mob's own prototype beats every trait.
   Difficulty then scales the result once, each time the traits go on.
6. The root task becomes the family's `root`, or `WGNumobCompound`. Each branch needs components, so a mob only does
   what its traits gave it.
7. A trait's `slots` add subtrees to the empty slot compounds the shared layers run (`WGNumobSlotReflex`,
   `WGNumobSlotCombat`, `WGNumobSlotDuty`, `WGNumobSlotIdle`, filled by `MobTraitSlotSystem`), with no root of its
   own. A slot branch runs only for a mob with an active trait that adds it. Traits adding the same subtree share one
   branch. Slots are ordered by trait layer, then ID. Cycles, unknown slots and missing subtrees are rejected.

A dead mob keeps its traits. Death drops what it knew and its fight (`MobStandDownEvent`). A revived mob carries on
with its squad, morale and kit. Traits come off only when the family changes.

Code never checks a mob's family or body. Families differ in values or in the relation lists below. Any family can
list any Ability: an animal can patrol, search or talk, a humanoid can be a hivemind. A behaviour that needs
something the mob lacks, such as hands, does nothing.

Each sense pass picks the hostiles a mob fights: faction hostiles in sight, members of families its family is
`hostileTo`, and any its modules add (`MobSenseHostilesEvent`). Each is judged once. `alliedWith` families are
dropped, `spares` families until they hurt the mob. For a mob with `MobRules`, every system answering the broadcast
`MobJudgeHostileEvent` gives a verdict: Engage, Hold (known and watched, never the target) or Ignore. The strictest
wins. Any module can add a rule this way without owning an event on the mob. A commanded attack target is never
judged. `MobRules` comes from a module (NpcCrew on every crewman, NpcIntents on every intent NPC) or a trait
(Tameable, WGCivilianBody). Examples: crew rules (`WGCrewWeaponSystem.Assess`), a boarding party's hold-fire
(NpcIntents), sparing the Boss (ShipCommand).

A module tells a mob of a hostile only through `MobSensesSystem.Report(mob, hostile, at, seenAt, keepUntil, held,
alert)`. The hostile is placed at `at`. With no `at` it is placed where it stands, or stays where it was if already
known. It is kept at least until `keepUntil`. `alert` adds a contact alert there. The next sense pass judges it like
any other. NpcCrew's rally on a ship's tamperer and a holding squad's rally use it. A mob tracks a hidden hostile's
real position only for its `intuition` after sensing it itself, so a reported place stays put.

`numob <uid>` in the console shows a live mob's family, traits, root task, sleep, running plan path and job, state
lines and, with `wg.npc.numob_decision_log` on, a count of recent decisions. `numob <uid> why` also explains its
branch choices and records how its next plans are chosen and end, until `numob <uid> why off`.

## Families that exist

Each family in `mob_families.yml` has a short `desc`.

| Family | Body | Doctrine | Kit | Converted |
|---|---|---|---|---|
| Crew | CrewBody | Soldier | crew's own | no, NpcCrew adds `Numob` |
| Traders | WGTraderBody | WGTraderWary | no | yes, whatever the cvars |
| CavernRaiders | Humanoid | Raider + WGCavernRaiderMorale | yes | yes, whatever the cvars |
| Mercenaries | Humanoid | Soldier + SoldierMorale | yes | yes |
| MercenaryBosses | Humanoid | Soldier + SoldierMorale | yes | yes |
| MercenaryMedics | Humanoid | Soldier + SoldierMorale | yes | yes |
| Explorers | Humanoid | Soldier + SoldierMorale | yes | yes |
| ExplorerBosses | Humanoid | Soldier + SoldierMorale | yes | yes |
| Syndicate | Humanoid | Soldier + SoldierMorale | yes | yes |
| SyndicateMedics | Humanoid | Soldier + SoldierMorale | yes | yes |
| Pirates | Humanoid | Soldier + SoldierMorale | yes | yes |
| Marines | Humanoid | Soldier + SoldierMorale | yes | yes |
| Wizards | Humanoid | Soldier + SoldierMorale | no | yes |
| Punks | Humanoid | Raider | yes | yes |
| Squatters | Humanoid | Raider | no | yes |
| Outlaws | Humanoid | Raider | no | yes |
| Cultists | Humanoid | Fanatic | yes | yes |
| VoidShades | Humanoid | Fanatic | no | yes |
| Monolithic | Animal | Fanatic | no | yes |
| Zombies | Undead | none | no | yes |
| Risen | Undead | none | no | yes |
| Silicons | Construct | none | no | yes |
| Constructs | Construct | none | no | yes |
| WildXenonids | Animal | Hive | no | yes |
| Xenos | Animal | Hive | no | yes |
| Argocytes | Animal | Pack | no | yes |
| DinosaurBosses | Animal | none | no | yes |
| FaunaPacks | Animal | Pack | no | yes |
| Wildlife | Animal | Pack | no | yes |
| CavernHorrors | Animal | Predator | no | yes |
| Flesh | Animal | Predator | no | yes |
| FaunaPredators | Animal | Predator | no | yes |
| Stalkers | Animal | Predator | no | yes |
| FaunaLurkers | Animal | Predator | no | yes |
| FaunaKiters | Animal | Predator | no | yes |
| FaunaTerritorial | Animal | Territorial | no | yes |
| Livestock | Animal | Herd | no | yes |
| Vermin | Animal | Prey | no | yes |
| WGCivilians | WGCivilianBody | none | no | no, on numob whatever the cvars |
| WGTimidAnimals | Animal | Prey | no | no, on numob whatever the cvars |
| WGPatternBosses | Animal | none | no | no, on numob whatever the cvars |
| Bosses | Animal | none | no | no |
| Companions | Animal | none | no | no |
| Neutrals | Animal | none | no | no |
| AnyUndead | Undead | none | no | yes |
| AnyConstruct | Construct | none | no | yes |
| WGRemadeElites | Animal | Predator | no | yes |
| Remade | Animal | WGRemadeStalker | no | yes |
| AnyMonster | Animal | Predator | no | yes |
| AnyPrey | Animal | Prey | no | yes |
| AnyHumanoid | Humanoid | Soldier + SoldierMorale | no | yes |
| AnyAnimal | Animal | Predator | no | yes |

What each doctrine does:

- **Soldier** - holds cover, shoots in turns, flanks. Its `MobMorale` only tracks suppression and pins the mob into
  cover. The `SoldierMorale` ability adds regrouping, fleeing, surrender and the squad's rout. Every Soldier family
  but Crew lists both.
- **Raider** - Soldier with brittle morale built in. Bold in numbers, runs when allies drop, comes back.
- **Fanatic** - all come when one sees a hostile. Never takes cover or runs.
- **Hive** - a lone one ambushes. Xenos also have the Hivemind trait (see `MobHive`).
- **Pack** - surrounds the target, then all rush together.
- **Predator** - hunts alone and breaks off when badly hurt.
- **Territorial** - warns a hostile that comes near, then attacks.
- **Herd** - ignores players, runs together from predators and anyone that hurts it.
- **Prey** - freezes, then runs from anyone.

A family with no doctrine, such as Zombies, presses in and never retreats.

What each body includes:

- **Humanoid** - ReadsWeapons, PullsBack, Leashed, KnowsExplosives, SparesWindows, Aims, OpensDoors, HeavyMelee,
  UsesItems, Searches, IdleLife, Talks, Remembers.
- **Animal** - PullsBack, Leashed, AnimalNoises, AvoidsHazards.
- **Construct** - Leashed, KnowsExplosives, Dormant.
- **Undead** - Leashed, Dormant, MeleeCrowd, PressesInMelee.

Soldier and Raider include HelpsAllies, Flanks, FightsAsSquad, KeepsDistance and CirclesInMelee. Fanatic, Predator
and Territorial include CirclesInMelee. Hive adds Lurks and FlanksInMelee, Pack adds HuntsInPack. No family lunges
by default. LungesInMelee is there for a mob that should.

What each Ability and Tuning trait adds:

- **PullsBack** - `MobPullBack`. **Leashed** - `MobLeash`. **AvoidsHazards** - `MobHazard`.
- **SparesWindows** - `MobWindowCare`. **Suicidal** - turns it off, so the mob breaks hull windows too.
- **Aims** - `MobAim`, the gun aim model. **OpensDoors** - `MobDoorUse`.
- **HeavyMelee** - `MobHeavyAttack`, and the guard, parry and dodge of `WGMeleeCombatant`.
- **UsesItems** - `MobItemUse` and `MobEngageRange`.
- **Searches** - `MobSearch` for 60 to 90 seconds, and 90 seconds on guard after a fight.
- **IdleLife** - `MobHaunt`, `MobPatrol` and an idling `MobRoutine` (spots and rest). **Patrols** - `MobPatrol`
  with `wholeGrid` and a routine that patrols most of the time: the military families walk the rooms of their whole
  home grid. List it after IdleLife.
- **Remembers** - `MobMemory`. Hivemind includes it too.
- **Eva** - `MobEva` and `MobEvaGear`: internals, and fetching pressure gear. Any numob switches the magboots and
  jetpack it wears, with or without this trait.
- **Talks** - `Speech` and the spoken bark events. **AnimalNoises** - growls, screams and whimpers as barks.
- **Dormant** - `MobDormant`. **MeleeCrowd** - `MobSquad` as melee attack slots only.
- **HelpsAllies** - `MobAid`. **TakesCover** - `MobCover`. **Flanks** - `MobFlank`, with TakesCover.
- **FightsAsSquad** - `MobSquad` with orders and an elected leader. **KeepsDistance** - `MobKeepDistance`.
- **CirclesInMelee**, **LungesInMelee** - `MobMeleeFootwork` in each style.
- **Humanoid** also carries `MobStatusEffects` and `MobLights`. Its `allow` adds Flashed, Stun and KnockedDown to
  the effects the mob's prototype allows.
- **SeesInDark** - darkness and standing still don't hide a hostile from it (`darkSightRange` 100, `darkFactor` and
  `stillFactor` 1). On Remade.
- **TakesHosts** - `MobTakesHosts`: drags a downed host to the nearest grown egg and never fights a nested host. On
  Xenos and WildXenonids.
- **XenoPlay** - `MobPlayerActions`: uses its caste's own player actions in a fight (leap, lunge, spit, fortify and
  others), each with a range and a gap. On WildXenonids.
- **XenoHiveWork** - `MobHiveWork`: while calm it repairs hive structures, plants weeds within `weedRange` (12) of
  home while `wg.xeno_wild_node_limit` (0, no limit) allows, keeps up to `wallCap` (10) resin walls `wallMin` to
  `wallMax` (4 to 6) tiles out, rests on weeds when hurt and gives plasma. On WildXenonids.
- **ReadsWeapons** - `readsWeapons` on `MobSenses`. The mob tells an empty hand, a melee weapon and a gun apart and
  fights each differently. Humanoid and Hive include it. Without it every hostile counts as armed.
- **Lurks** - `MobLurk`. **HuntsInPack** - `MobPack` and `MobHerd`.
- **Ambusher** - Lurks as a group that attacks together and blocks the way out.
- **Cunning** - a smarter animal, on Xenos and WildXenonids: Searches, OpensDoors and Ambusher. It lets the first of
  several hostiles pass, and with one known and close waits `letPassWait` (4 s, on `MobLurk`) for a second. It goes
  for the most hurt or most isolated hostile (`hurtWeight`, `isolatedWeight` on `MobSenses`). With a hivemind its
  hive hunts again after an ambush (**HiveRegroups**).
- **RealWeapons**, **RealWeaponsMercenary**, **RealWeaponsSyndicate**, **RealWeaponsPunk**, **RealWeaponsNoBundle**,
  **RealWeaponsExplorer**, **RealWeaponsCult** - `MobInventory`: a kit in place of the built-in gun. They differ in
  bags, loot slots and supplies.
- **Radio**, **HiveCall** - `MobComms`: reports to allies out of earshot, by radio or silently on the grid.
- **Hivemind**, **HiveStrike** - `MobHive`, and `MobPack` with a tell for the bodies it sends.
- **Leader** - `MobLeader`: steadies allies, and its death shakes them.
- **ElectedLeader** - a weaker `MobLeader` for an elected squad leader: `range` 10 against 14, `steady` 0.1 against
  0.2, `deathPenalty` 0.3 against 0.8.
- **KnowsExplosives** - the mob gets out of reach of a primed explosive.
- **LootBodies**, **LootArea** - `MobLoot`: bodies, or the floor and home storage. A mob doing both takes both. Both
  include **LootWants**, the list of what they go for.
- **SoldierBarks**, **PunkBarks** - the bark sets, with Talks. **OwnVoice** - a voice pitch for a mob with
  `SpeechVoice`.
- **Warn** - `MobWary` that warns: the mob tells a player to leave before it attacks. Punks and Explorers have it.
- **Medic** - `MobAid` as a medic, and a defibrillator and two brute packs in the bag.
- **Merciful** - `MobMercy`: heals downed humanoid foes. **Arrests** adds cuffing and two pairs of handcuffs.
  **Disarms** adds taking their weapons. No family has them.
- **MeleeBrawler**, **MeleeTrained**, **MeleeDuelist** - `MobMeleeReact` at three skill levels. A brawler reacts late
  and mostly guards. A duelist reacts fast, parries, dodges, clashes, feints and punishes openings.

Notes on single families:

- **Silicons** - see in the dark (`SeesInDark`), so an unlit wreck doesn't hide anyone from them.
- **Zombies, Risen, Silicons, Constructs** - dormant through their body. Six zombies attack at once. Silicons and
  Constructs never pass their leash.
- **Livestock** - matched by prototype (cow, goat, pig, chicken, duck, goose), not faction. Pets fall to Companions,
  other `Passive` animals to AnyPrey. Its `roots` adds `IdleCompound`, the three birds' root task, to those it may
  replace.
- **Traders** - every HTN mob with a `Trader` component on `WGTraderCompound`. Priority 150 puts it over families
  that match a human by faction or parent. Crew who trade stay Crew (priority 200). A trader never fights and is
  wary of monsters. `TraderFleeSystem.Spook` startles it at whoever hurts or frightens it (`MobWarySystem.Startle`),
  morale's flee state runs it off, and it walks back to its stall.
- **CavernRaiders** - the tunnel raiders (`WGCavernRaider`) on `WGCavernRaiderCompound`: the intent tree for a
  hold-up, then numob's fight. `WGCavernRaiderMorale` runs a lone raider off at about half health. Allies keep it in
  longer. `RealWeapons` lets it reload and pick up guns. `WGCavernRaiderSystem` only makes its drop.
- **Stalkers** - `Xeno` faction mobs that are not hive xenos, such as spiders.
- **Bosses, Companions, Neutrals** - not converted, so they keep their original root task. Bosses and DinosaurBosses
  carry `Leader`.
- **MercenaryMedics, SyndicateMedics** - the mercenary paramedic and the Syndicate naval medics: their soldiers'
  traits plus `Medic`.
- **MercenaryBosses, ExplorerBosses** - the mercenary captain and the explorer boss: their soldiers' traits plus
  `Leader`.
- **Remade, WGRemadeElites** - in `Remade/numob_family.yml`. The common Remade take `WGRemadeStalker`, a doctrine of
  that module: Lurks, HiveCall, a `MobPack` that rushes with one ally in place, FlanksInMelee, and the module's own
  `WGRemadeStalks` (goes for a turned back, and a watched one runs for the others through a branch in the combat
  slot) and `WGRemadeTakesTurns` (`MobSquad` as three melee attack slots on one victim, with the squad's retreat,
  rout, rest, roles and shared sightings turned off). WGRemadeElites lists the big ones by prototype and keeps Predator. Both carry `WGRemadeTakesPrey`, the job
  `RemadePrey` (`WGRemadePreySystem`), as numob itself leaves the downed alone: a common Remade drags someone who is
  down to the others and feeds on them there, while an elite (`WGRemadeOnlyFeeds`) never drags and feeds where the
  body lies.
- **AnyUndead, AnyConstruct, AnyMonster, AnyPrey, AnyHumanoid, AnyAnimal** - fallbacks for a mob no other family
  matches.

## Adding a mob or a family

None of these needs code.

**A new mob in a faction that has a family.** Do nothing. It matches the faction's family.

**A new faction.** Add a `mobFamily` with `factions`, a `desc`, a `priority` (50 for a normal family),
`convert: true`, and one Body and one Doctrine from `mob_traits.yml`. `parents` is only for the base prototype a
whole family shares, never species. `whitelist` matches by components or tags. A family with none of `factions`,
`parents` and `whitelist` matches every mob. `convert` only takes mobs whose root task is in a `mobConvertRoots`
list or the family's `roots`. A mob whose prototype is or inherits one in `exclude` keeps its stock AI, such as the
rouny in Xenos.

**A family that should feel different.** Add a `mobTrait` with `layer: Doctrine` and the components it needs, and
list it on the family. Fanatic and Raider are made only from values. Copy the nearest one and change numbers.

**A family with its own barks.**

- Write the lines in a new `barks/<set>.ftl`.
- Add a `mobTrait` with `layer: Ability` that includes `Talks` and has a `MobBark` whose `sets` names the file. List
  it on the family. Only a mob with a bark trait speaks, and any mob with one does, an animal too.
- A line is `numob-bark-<set>-<event>-<n>`, numbered from 1 per event. An ally's answer is
  `numob-bark-<set>-<event>-reply-<n>`. Lines are counted at runtime, so an added line needs no other change.
- The events: `contact`, `lost`, `rushed`, `gun`, `man-down`, `last-standing`, `leader-down`, `rally`, `fall-back`,
  `flee`, `hit`, `grenade`, `flank`, `no-cover`, `reload`, `dry`, `search`, `clear`, `surrender`,
  `group-surrender`, `rout`, `last-stand`, `surrendered`, `radio`, `low-ammo`, `suspect`, `target-down`,
  `target-reloading`, `target-dry`, `target-fled`, `idle`, `missing`, `warn`. Each is a `MobBarkKind` in kebab case.
- `man-down`, `last-standing` and `missing` lines get `{ $count }`, the allies left.
- `contact`, `lost`, `rushed`, `gun` and the `target-` events get `{ $target }` (the hostile's name as a stranger
  sees it), `{ $direction }` (compass word from the mob to the hostile) and `{ $weapon }` (the gun it holds, else its
  melee weapon, else empty). `{ $direction }` gives away where a lost hostile is, so keep it out of `lost`.
- A variant has its own lines, `numob-bark-<set>-<event>-<variant>-<n>`, used before the plain ones of that set:
  `contact-again` for a hostile the mob has called out before, and `idle-spots`, `idle-patrol`, `idle-rest`,
  `idle-wander` for the routine activity.
- `PunkBarks` is the example. Punks use `punk.ftl` lines where it has them and soldier lines for the other events.

```yaml
- type: mobTrait
  id: PunkBarks
  layer: Ability
  includes:
  - Talks
  components:
  - type: MobBark
    sets:
    - punk
    - soldier
```

**A family that only does some things.** Give it a `root` in `family_roots.yml` that lists only the shared compounds
it uses, in the layer order at the top of `numob.yml`: reflex (hazards, commands that forbid the fight), survival
(dormant, wary, morale), combat, duty, work, idle.

- `WGNumobOpeningCompound` runs `WGNumobHazardCompound` (breaking free, rolling out a fire, fetching pressure gear in
  bad air, walking out of a hazard), `WGNumobStandDownCompound`, `WGNumobMoveNoFightCompound` (a move or retreat with
  `fight: false`) and `WGNumobSlotReflex`.
- `WGNumobWorkOpeningCompound` is the opening without the stand down, for a root that works on through one.
- `WGNumobDutyCompound` runs `WGNumobCommandGoalCompound` (a command's move, or its hold once there), a squad's rally
  and overwatch.
- `WGNumobHolsterCompound` puts a drawn weapon away. `WGNumobJobCompound` works the mob's current job.
- `WGNumobClosingCompound` runs aid to an ally, mercy, the duty, the holster, the job and `WGNumobQuietCompound`
  (treating its own wounds, investigate, search, return, guard, glance, idle).

`WGNumobLivestockCompound` is the example: the opening, its own branches, the closing. A root that reads one of
these its own way takes only the parts it wants, as the crew's does. A closing branch the family can't run never
plans. At startup `NumobRequirementsSystem` logs an error for each branch the family's traits can't run, naming the
node and the missing component.

**A family with no other brain.** `always: true` keeps its members on numob whatever `wg.npc.numob` and
`wg.npc.numob_convert` say, converts them if the family has `convert: true`, and ignores the `Kept` lists. Crew,
Traders, CavernRaiders, WGCivilians, WGTimidAnimals and WGPatternBosses have it.

**Families that feud or team up.** List other families on a family. `hostileTo` fights their members on sight and
never counts them as allies, whatever the factions say. `alliedWith` counts them as allies and never fights them.
`spares` leaves them alone until one hurts the mob, without making them allies. Each list is one-way, so list both
sides. The lists name families of numob mobs only. Players have no family, so factions decide about players. An
unknown or duplicate family is logged at startup. FaunaTerritorial spares Livestock and WGTimidAnimals, which are
allied with each other.

```yaml
- type: mobFamily
  id: Mercs
  # ...
  hostileTo:
  - Pirates
  spares:
  - Traders
```

**One mob that differs from its family.** Put `Numob` on its prototype with `traits:` (added on top of the family's)
or `family:` (forces a family). Or write the component value on the prototype, which beats traits.

Check the result in game with `numob <uid>`. Before writing a family, read a live mob's faction and root task.
Faction `Xeno` also holds spiders and Fervidus life, which is why Xenos matches by parent only.

## Trying the examples

Spawn the entity from the admin entity menu on a pressurized floor with gravity. `numob <uid> why` records its next
branch choices with the failed conditions, chance rolls included.

| Entity | Setup and expected result |
|---|---|
| `WGTimidGoat` | Leave it alone, come within seven tiles, then withdraw. The default root with `Animal` and `Prey` runs the flight and the return to idle. |
| `WGPatternDragon` | Place a hostile in sight six tiles away. The dragon telegraphs its first action for two seconds and recovers for two. At half health it switches to the second phase. |
| `WGPatternKing` | The King signals a smoke cloud with sparks and a cry. It pursues during recovery, speeds up after 30 seconds, and calls its court at 66% and 33% health. |
| `WGRouteCleaner` | Leave four tiles free to the east and three north. Spill a little blood near the second stop. The bot cleans first, then returns to that stop. The stock query skips pure water, which can evaporate. |

The examples are in [patterns.yml](../../../Resources/Prototypes/_WG/Numob/patterns.yml).
A scripted combatant gets `WGScriptedAbilities` and `MobPattern`. List each action with its range in `FaunaAbilities`
and weight it in a step's `actions`. A step can also spawn an `effect` at the creature, with an optional `sound` and
`telegraph` entity at the start of its `windup`. The action is chosen once. Losing the target or interrupting the
step cancels the pending cast. The pattern picks actions. Fauna keeps range, visibility, cooldowns, action events
and telegraphs. Fauna holds the mob for the longer of its `hold` and the active charge, slam, line or burst
telegraph, then the step adds `recovery`.

A phase runs its `steps` in order. Each step picks among usable `actions` by positive integer weight. A step with
only `recovery` pauses. When no action can run, the ordinary tree moves or fights. The cursor advances on a
successful action, survives a replan, and resets to step zero for a new opponent. `loop: false` runs the steps once
per target. Phase zero is the default, and the last matching later phase wins. Healing never resets a phase. A
phase's `healthAtMost`, `after` (seconds from first activation), `inHazard` and `signal` must all hold. An encounter
owner can raise `MobPatternSignalEvent` on the mob. Recovery finishes before a phase change. `speed` multiplies a
phase's movement. `moveDuringRecovery: true` lets pursuit and melee run between casts. After `resetAfter` seconds
(20) with no visible hostile, the pattern clears its target, timer, phase and signal. Fauna keeps health, spent
summons and action cooldowns. The Remade Director keeps its encounter policy.

## Components

Each field is a YAML value with its default in the component's file under `Content.Server/_WG/Numob/`. Only fields
worth tuning are listed. Times are seconds, distances are tiles.

**Numob** - marks the mob.

- `traits` - traits added to the family's.
- `family` - forces a family.

**MobSenses** - the mob's scored list of hostiles and its one target. A downed or unconscious body is not a target.
`MobSensesSystem.Rethink` brings the next sense pass forward by up to 75 ms, in 4 slots so mobs asked together don't
all replan in one tick. `Reveal(target, until)` makes a stealthed body visible to every mob for a while (a scan, a
flare), and `IsStealthed` honours it. Sight is checked once per pass for the 6 nearest candidates and cached for
100 ms (`SeenThisPass`).

- `darkSightRange` (1.5), `wellLit` (0.25) - light decides how far the mob sees. A hostile no light falls on is seen
  within `darkSightRange` tiles. The range grows with the light level on the hostile, up to the full sight range at
  `wellLit`, which is about 3 tiles from an ordinary wall light. The level is the map's ambient light plus every
  working light within `lightRange` (12) whose light reaches the hostile with no wall between. The sum is the engine's
  light shader formula (`LightLevelSystem`, MIT), so light fades towards a light's edge, and a flashlight or helmet
  light (`lightMask` cones) lights only what is in front of it. A hostile holding or wearing a working light is fully
  lit, so it is seen from far off even when its own light points away. A shot that isn't suppressed lights the
  shooter for the watching mob's `muzzleReveal` (1 s). The level is worked out once a second per target. Lights in the open
  come from a lookup that skips containers, and carried lights come from the people in range, each person's light
  cached for a second. The sum stops once the hostile is well lit, and a hostile within `darkSightRange` is never
  looked up. The hostile the mob already watches stays in sight out to `trackFactor` (1.25) times the range its light
  allows, up to the full sight range, so one at the edge of the dark isn't lost and found with every step. A
  `darkSightRange` at or above the sight range sees in the dark (`SeesInDark`). Wary mobs use the same light level.
- `blindable` (true) - a flashed or blinded mob sees nothing while it lasts. Known hostiles go hidden, a mob that
  takes cover takes cover, and the decision is `Blinded`.
- `resumesOnRecovered` (true) - a mob with `WGNpcIntent` fights a target it downed again as soon as it stands
  (`MobSpareSystem`). Off, it waits out that module's cooldown. A target it lost or warned off keeps the cooldown.
- `alertRange` (10), `alertMode` (Callout) - who hears of a hostile it sees. Callout tells allies in range, Witness
  allies that can see the caller. Farther allies hear only through `MobComms`.
- `hearAllies` (true) - hearing an ally fight tells the mob whom it fights. Off for Undead and Hivemind.
- `lostGap` (3) - with its hostile unseen this long and a clear line to the last seen spot, the mob fires the `lost`
  bark and stays tense.
- `calmPlanInterval` (0, 1 on the Animal, Humanoid, Construct and Undead bodies) - seconds between plans with no
  hostile and no alert. Otherwise it plans at the HTN rate, 0.45 for most mobs. 0 always uses that rate.
- `idlePlanInterval` (0.1) - seconds before a fighting mob with no plan asks for one.
- `calmSmash` (false) - whether a calm mob paths through obstacles it must break, such as windows. With a hostile or
  an alert, a mob that smashes always may.
- `stuckTime` (6), `stuckDistance` (0.75), `stuckDetour` (30) - a walking mob that stays within `stuckDistance` for
  `stuckTime` gives up the walk and paths round breakable obstacles for `stuckDetour`, so it uses the door. A
  `stuckTime` of 0 turns it off. A mob within `stuckNear` (1.5) of its destination is not counted.
- Target score, highest wins: nearness, plus `visibleWeight` (0.5) in sight, up to `damageWeight` (0.5) for damage
  dealt, `stickWeight` (0.25) for the current target and `armedWeight` (0.15) for a gun (half for a melee weapon),
  minus `crowdWeight` (0.15) per ally already on it.
- `alertMemory` (20), `threatMemory` (6), `loudMemory` (20) - how long an alert lasts, how long the mob remembers its
  attackers, and how long after a loud sound a lost hostile still raises a Loud alert.
- `hearingRange` (15, animals 12) - range for a sound of loudness 1. A gunshot is 1.4, an explosion 2, a melee blow
  or sprinting footsteps 0.6, a reload, a racked round or an opening door 0.5. Each wall between, up to 3,
  multiplies the range by `wallHearing` (0.7). A gunshot carries 21 tiles in the open and about 15 through one wall.
  A loud sound gives a Loud alert, a quiet one a Quiet alert and some awareness of the source.
- `noPathMemory` (2) - how long a target with no path counts as unreachable.
- `visionAngle` (200, animals 240) - degrees of the cone round its facing in which it notices hostiles. Within
  `closeRange` (2.5) facing does not matter.
- `faceTolerance` (3) - degrees off its wanted facing before it turns. Every turn is sent to each client in view. 0
  turns every time.
- `noticeNear` (0.3), `noticeFar` (1.2) - seconds of clear sight to notice a hostile next to it and at the edge of
  its vision. At `suspectAt` (0.35) awareness it gets a Quiet alert, goes to look and fires the `Suspect` bark. Being
  hurt, shot at or told by an ally skips the wait.
- `tenseTime` (120), `tenseNotice` (0.6) - after a search finds nothing, it finds a body or it loses its hostile, the
  mob is tense this long. Its time to notice is multiplied by `tenseNotice`.
- `darkFactor` (0.5), `stillFactor` (0.7), `sprintFactor` (1.3), `downFactor` (0.6) - notice speed for a hostile in
  pitch dark (rising to full at `wellLit`), standing still, sprinting or lying down.
- `senseInterval` (0.5), `contactSenseInterval` (0.2) - seconds between looks when calm and with a hostile or alert.
- `unwatchedContactScale` (2), `unwatchedRange` (32) - contact looks come this many times further apart while no player
  on the map is within the range and neither the hostile nor the threat is played. A scale of 1 turns it off.
  Preconditions and operators read the last look (`Sense` changes nothing). A new target or a hit forces a look and
  a replan.
- `visibilityHold` (0.4) - a change in whether the target is in sight must hold this long before a replan, so a
  target in a doorway doesn't replan the mob every look. A new or first-seen target replans at once.
- `hostileMemory` (15) - how long a hostile is remembered.
- `intuition` (3) - how long it knows a hidden hostile's real position after last sensing it by sight or a blow
  (`MobKnownHostile.SensedAt`). A hostile it was only told of stays where it was told.
- `guardTime` (0, 90 on Searches and CrewBody) - how long it then faces the last seen spot.
- `rushSpeed` (2.5), `rushRange` (8), `rushHold` (3) - when a hostile counts as rushing it.
- `glanceMin` (15), `glanceMax` (25) - how often an idle mob looks at something nearby.
- `blockedWeight` (2) - score a mob with a gun takes off a hostile it has no clear shot at.

**MobLeash** - how far the mob goes from home.

- `range` (20) - the distance.
- `hard: true` - it ignores hostiles outside that range, also after being hurt.

**MobAim** - how the mob shoots.

- `reactionMin` (0.4), `reactionMax` (1.2) - the wait before the first shot.
- `missStart` (0.9), `missEnd` (0.15), `rampTime` (3) - the miss chance falls from start to end over `rampTime`.
- `missMin` (1), `missMax` (2) - tiles off the aim point a missed shot lands.
- `semiAutoInterval` (0) - minimum time between successful semi-auto shots. Zero uses the gun's own rate.
- `burstMin` (2), `burstMax` (5), `pauseMin` (0.5), `pauseMax` (1.5) - shots per burst, then the pause.
  The `Aims` trait sets 4–7 shots and 0.25–0.6 seconds. On its last rounds every burst is `burstMin`.
- `pressureMissMin` (1), `pressureMissMax` (2) - with plenty of ammo, a mob with no turn to shoot fires to miss by
  this many tiles. A miss along the line of fire still hits.
- `pressureRounds` (3), `pressureCooldown` (6) - most shots in one run of that fire, and the wait before the next.
  In between the mob moves to cover, firing aimed shots on the way.
- `hitGap` (0, Aims trait 0.2) - for this long after any numob's bullet hits the target, the mob's aimed shots at it
  miss. This spaces out a group's hits. It is multiplied by `hitGapClose` (0.5) within `closeRange` (3), and by
  `hitGapAway` (2) against a target facing more than `hitGapAwayAngle` (120) degrees away. Difficulty `aim` divides
  it.
- `firstMiss` (off, Aims trait on) - the first shot at a new target misses.
- `blindFireCooldown` (12) - after a burst at a hidden hostile's last seen spot, no other until this passes or the
  hostile is seen. Only a mob with plenty of ammo fires at a hidden hostile.
- `lastAmmoFocus` (0.25) - on its last rounds the mob holds fire until its focus reaches this, unless the target is
  within `closeRange`.
- `movingMiss` (0.15) - added to the miss chance while walking. Gun mobs fire while they walk to cover, to a flank
  point or away from a hostile.

It holds fire while an ally is in the way:

- `fireLineBody` (0.45) - how close to the line of fire a living ally ahead blocks the shot.
- `fireLineSpread` (5) - degrees the blocked line widens by with distance.
- `fireLineRange` (30) - how far along the line allies are checked. An ally behind a wall does not count.
- `fireLineLead` (0.3) - a moving ally counts as wider by its speed times this. It also blocks if it will be in the
  line when the bullet arrives, even from behind a wall.
- `fireLineContact` (0.85) - an ally this close to the shooter blocks at any angle.
- `fireLineMelee` (1.5) - an ally this close to the aim point blocks at any angle.
- `fireLineMoveAfter` (0.5) - blocked this long, the mob reloads if its magazine is at or below `blockedReload`
  (0.75, on `MobInventory`). Otherwise it takes cover if hurt or under gunfire, or walks to a tile with a clear line.

A mob with a built-in ranged attack and no `MobAim`, such as a spitter or a ranged hivebot, holds fire the same way
with the default numbers.

**MobSquad** - the mob's squad, and attack turns that cap how many mobs hit one target at once.

- `attackSlots` (2) - how many.
- `slotMin` (4), `slotMax` (7), `restMin` (2), `restMax` (4) - turn length, then rest.
- `melee: true`, `closeRange` (3) - applies the cap to melee within that range.
- `squadRange` (20) - a mob joins a squad of its group within this of the squad's first member. A member more than
  twice this away, or on another map, leaves and joins a squad where it is. One whose group changes joins a squad of
  its new group. Squads of different groups never count against each other. Orders reach squad mates within this.
- `memory` (10) - every member knows each hostile any member sees, where and when, as told, for this long
  (`MobSensesSystem.Recall`). The squad forgets it after its longest member memory.
- `flankers` (1), `suppressors` (1) - members in contact sent round the side and set to give covering fire. The
  nearest and the rest hold the line, in lanes `laneSpacing` (2) tiles apart. Flankers go round opposite sides. A
  member hurt past `restHurt` (0.5) or with a dry gun rests and takes no attack turn.
- `lowAmmoGun` (0.75), `lastAmmoGun` (0.4) - how much of a gun a member low on ammo, or on its last rounds, counts
  for in squad confidence. A squad short of ammo retreats sooner.
- `advanceAbove` (0.5) - members advance only while squad confidence is at least this. Caps on movers and advancers
  count squad members only.
- `retreatBelow` (0.6), `recoverAbove` (0.75), `swapTime` (3) - below `retreatBelow` the squad retreats. Half fall
  back firing while the other half cover them, then they swap. It stops at `recoverAbove`, or once no member has
  seen a hostile for `retreatLinger` (8).
- `routeBelow` (0.35), `surrenderShare` (0.5) - in contact and below `routeBelow`, or with that share fleeing, the
  whole squad flees until confidence reaches `recoverAbove` or contact is lost for `retreatLinger`. Surrendered
  members count as fleeing.
- `groupSurrenderShare` (0.75) - once that share of the squad has surrendered, every member that can surrender and
  is hurt past its `surrenderHurt` does. The leader giving up doesn't make the rest.
- `breakShare` (0.5) - until more than this share of the squad at its largest is crit or dead, it holds together. No
  member flees on its own morale or surrenders, and the squad doesn't rout. A lone mob, or one in a squad of one,
  goes by its own morale.
- `aliveWeight` (0.5), `healthWeight` (0.3), `gunWeight` (0.2), `leaderBonus` (0.1), `fleePenalty` (0.15) - the
  parts of squad confidence.
- `electLeader` (Soldier and Raider), `leaderSteady` (0.15), `leaderDeathPenalty` (0.5) - a squad with no member
  holding its own `MobLeader` elects its healthiest member, the longest in the squad on a tie. The leader stays until
  it falls or leaves. It gets a `MobLeader` from `leaderTrait`, or with these numbers when that is unset. It steadies
  the squad and adds `leaderBonus`. Its death shakes those who see it (bark `leader-down`). One member that elects
  is enough. SoldierMorale and Raider set `electMinSize: 2`, `succession: 20` (the wait to replace a lost leader)
  and `leaderTrait: ElectedLeader`.
- `retreatMode` (Waves, Rally on CrewBody) - Waves is the retreat above. Rally (`MobSquadSystem.Rally.cs`) starts
  when `rallyLosses` (2) members went down within `rallyLossMemory` (120), or confidence drops below `retreatBelow`
  in contact. It needs `rallyMembers` (3) standing and a living member with `rallies` (true) to lead, the squad's
  leader first. Followers gather at a rally point and hold it with weapons up, every unseen hostile held and
  remembered. They push after `rallyHoldQuiet` (10) without sight of a hostile, or after `rallyHoldLimit` (45) for
  stragglers. A push lasts at least `rallyPushTime` (30) and until `rallyPushLull` (10) out of contact, then a new
  point is picked. The rally ends below `rallyHoldMembers` (2), with no member left to lead, `rallyAbsentGrace` (20)
  after the last known hostile, or after `rallyGiveUp` (90) without sight of one. One member in Rally mode is
  enough, and the leader's numbers rule. A module picks the point and places (`MobSquadRallyPointEvent`, by default
  the follower nearest the squad's middle), keeps members out (`MobSquadRallyJoinEvent`) and hears each posture
  (`MobSquadRallyEvent`). `WGNumobRallyCompound` walks each follower to its place, weapon drawn, covering the way in.
  The crew's muster is this mode, its point from `WGCrewMusterSystem`.
- Squad behaviour combines its members' numbers, whoever joined first. Retreat, rout and surrender follow the most
  cautious member (highest `retreatBelow`, `routeBelow` and `recoverAbove`, longest `retreatLinger`, lowest
  `surrenderShare`, `groupSurrenderShare` and `breakShare`). `swapTime`, `flankers`, `suppressors`, `laneSpacing`
  and the confidence weights are averaged. What one member does alone, such as turns, rest and `advanceAbove`, uses
  its own numbers.
- `followGap` (1.2) - a walking member keeps this far from the squad mate ahead. Cover picking avoids squad mates'
  routes.

**MobCover** - picks cover against hostiles with guns.

- `radius` (7) - search distance.
- `rays` (160), `enoughHidden` (8) - a search scores every tile by distance, allies and danger, then checks sight
  lines best first. It casts at most `rays` and stops after `enoughHidden` tiles hidden from the main threat. Only
  tiles it reaches are checked for free, unclaimed and safe. Tile hazard answers are cached per mob for 0.25 seconds
  (`MobHazardSystem`), so a new hazard can be noticed that much later. Sight-line answers are cached for the tick and
  shared by every mob searching against the same threat. All searches together cast at most 600 rays a tick
  (`MobTacticsSystem.RaysPerTick`). A search that runs out resumes next tick.
- `MobTacticsSystem.PickFallBackPoint` runs the same search against one named hostile, for a mob that falls back by
  its own rules. It has no cooldown, and a miss leaves no trace on the mob.
- `duckOnSight` (true, CrewBody false) - ducks on first sight. Suppression still sends it into cover.
- `duckMin` (1.5), `duckMax` (3), `duckChance` (1) - how long a duck lasts and how often it ducks between bursts.
- `chargeDistance` (6) - a mob with no gun charges an armed target closer than this, and takes cover only from one
  farther away. After a search finds no cover it waits `noCoverHold` (5) before searching again. These holds only
  stop a repeat search. The no-cover bark and the wait happen only if the mob starts that plan.
- `spreadRadius` (2) - keeps it off allies' tiles.
- `dangerMemory` (60) - how long it avoids tiles where an ally died.
- Paths pay extra per tile: up to 6 for the 3 by 3 block where allies died in the last 60 seconds, and 0.75, up to
  3, for each mob past the first whose path crosses the tile in its next 6 steps (cvars `wg.npc.numob_path_death_*`
  and `wg.npc.numob_path_crowd_*`). A route a few tiles longer wins.
- `keepBonus` (3), `keepTime` (6) - score the last picked point keeps for this long, so only a clearly better point
  replaces it.
- `fireFailCooldown` (2) - wait before looking for a fire point again after a search finds none.
- `refuseTime` (20), `maxRefused` (16) - a point the mob found no way to is skipped for `refuseTime`. The list
  empties at `maxRefused` points.
- Against a hostile holding a laser only opaque walls count as cover. A mob hit by a shooter it has no clear shot at
  takes cover.
- `fireLineWeight` (3), `fireLineClearance` (0.9) - what a tile loses within the clearance of an ally's line to the
  target.
- `clearCoverBonus` (3) - extra tiles a blocked mob walks for a tile beside cover.
- `clearCooldown` (3) - wait between tries.
- `clearPathDistance` (1.5) - how close to the target its path there may pass.

**MobFlank** - moves to a tile at an angle to the target.

- `idealAngle` (80), `minAngle` (20), `maxAngle` (150) - the wanted angle and the accepted range.
- `cooldownMin` (6), `cooldownMax` (10) - how often.

**MobMorale** - a number from the mob's health, allies near, allies killed and incoming fire.

- `regroupBelow` (0.4) - below it the mob falls back to allies.
- `fleeBelow` (0.2), `fleeMax` (15), `rallyTime` (20) - below it the mob runs for up to `fleeMax`, then can't flee
  again for `rallyTime`.
- `fleeHurt` (0.25), `surrenderHurt` (0.85) - how close to going down a mob must be before low morale makes it flee,
  and before it surrenders at all, its squad's surrender included. Suppression and an ally's death alone don't break
  it.
- Morale can go below zero, so a `regroupBelow` or `fleeBelow` of 0 or less turns that state off. Most doctrines
  set `regroupBelow: 0`. The crew (Soldier without SoldierMorale), Prey and Herd also set `fleeBelow: 0`, and
  Hivemind sets both to -10. A rout, a hive pulling a body back or a wary mob's flight still makes it flee, because
  morale owns fleeing.
- `safeDistance` (20) - a fleeing mob this far from its danger, with no hostile in sight, stops, uses a healing item
  it has or sees, and watches.
- `allyDeathPenalty` (0.25), `damagePenalty` (0.6) - these two set how brittle a family is. On a Wolfmed body the
  damage share is how close the body is to going down, so pain and blood loss count.
- `canSurrender`, `surrenderBelow` (0.05), `surrenderDistance` (4) - a mob that can surrender does so below
  `surrenderBelow`, when its squad surrenders, or when it flees with a hostile in sight this close. It stows its held
  items in its bag or a spare slot, throws what fits nowhere `throwDistance` (2.5) tiles to its side, raises its
  hands (emote `WGNumobSurrender`), then walks away and hides in cover. While a hostile is in sight it stays
  surrendered and pleads ("I give up!"), at most every 8 seconds per grid. Other mobs stop fighting it. SoldierMorale
  and Raider set it.
- `lastStandHits` (2), `lastStandWindow` (6) - a fleeing or surrendered mob hit this often in this time fights to
  the death. It never flees, regroups or surrenders again, and re-arms from its bag. 0 turns it off, as on Prey and
  Herd. The count restarts when the mob surrenders, so hits taken while running don't count.

A fleeing mob shows a yellow `!` beside its head, a surrendered one a white figure with raised hands to the right of
its head (`MobMoraleSignal`, the only part of numob the client sees with the overlay off).

Squad orders - light orders between allies, on `MobSquad` with `orders: true` (Soldier and Raider set it).

- `orderRange` (8) - how far orders reach for a mob in no squad. In a squad they reach squad mates within
  `squadRange`.
- `supportTime` (3) - how long one ally gives covering fire when a mob flanks, approaches or reloads.
- `advancers` (2, Raider 3) - how many mobs walk to a hidden target. The rest hold. An advancer moves from tile to
  tile hidden from the target. When no hidden tile is closer, as against the wall of the target's room, it paths
  straight at the target, through doors. A target seen only through glass counts as hidden.
- `waitMin`, `waitMax` (5 to 8) - a mob that finds no tile to fire from waits in cover this long while another goes
  first.

**MobSearch** - what happens after the target is lost.

- `searchersLoud` (3), `searchersQuiet` (1) - how many mobs search. The rest watch.
- `durationMin` (20), `durationMax` (30) - how long.
- `headingWeight` (4), `headingMemory` (5) - search points along the target's last heading go first. A quiet search
  walks, a loud one runs. A hurt member, or one with a dry gun, watches.
- `coverExits` (off, on through the Searches trait) - a watching member goes to the nearest door of the search area
  no other member watches. It stands up to `holdBack` (2) tiles from it, on the search's side, facing it. With no
  door left it faces where the target was lost. A member that can't reach its door within `exitGiveUp` (15) gives
  it up for that search.

**MobMemory** - the mobs of one faction on one home grid share a memory of hostiles and an alert phase. It changes
how fast they notice and where they patrol and search. It sends no mob anywhere.

- Phases are Calm, Wary and Hunted. A mob that loses its hostile, ends a search or finds a body makes its group
  Wary. The group is Hunted instead if a hostile hurt a member, or a member's shot hit one, within `huntedTime`
  before that.
- `waryTime` (5 min), `huntedTime` (10 min) - phase length. A sighting restarts it. When it runs out the group drops
  one phase.
- `waryNotice` (0.7), `huntedNotice` (0.5) - multiply the time to notice a hostile, for a mob that is not tense.
- `restlessFrom` (Hunted), `restlessActivity` (Patrol) - from this phase the mob uses no idle spot and its routine
  counts as this activity, so it neither sits nor rests.
- `patrolBias` (2), `patrolBiasRange` (10) - while the group is not calm, a patrol area this near the last sighting
  counts as this much longer unwalked.
- `searchScale` (1.5) - a search started while Hunted lasts this much longer. It starts from the group's last
  sighting when that is within `searchMemoryRange` (12) of the usual start and newer than `searchMemoryAge` (90 s).
- `knowsAgain` (on), `againGap` (30 s) - a hostile no member has seen for this long is called out to allies at once
  when one sees it, with the `again` lines of the Contact bark. The trace shows `KnownAgain`.
- `hostileMemory` (30 min) - how long a hostile is remembered. A group remembers up to 16.

**MobKeepDistance** - a mob with a gun backs off from a hostile closer than `distance` (3, Raider 2), firing as it
goes.

- The distance comes from the held gun, through `MobEngageRange` (on every humanoid):
  - Shotguns and wide guns are Close, two-handed guns with a tight spread Long, a gun with an exploding round
    Explosive, the rest Medium.
  - `closeMin` (1.5), `mediumMin` (3), `longMin` (5), `explosiveMin` (5) - the distance per kind, scaled by
    `distance` against 3.
  - `closeBand` (4) to `explosiveBand` (8) - how far out it looks for cover to fire from. A mob already inside its
    band with a clear shot fires from where it stands.
  - An explosive round is never fired at a target closer than `explosiveMin`.
- `standDistance` (1.5) - a visible hostile this close is never hidden from. The mob backs off firing, and with
  nowhere to go stands and fires until its gun is empty. 0 turns it off.
- `standLeave` (1) - seconds the hostile must stay past `standDistance` before the mob returns to its other rules.

**MobHeavyAttack** - in melee the mob winds up heavy attacks from the MeleeCombat module, with the same warning
wedge as a player's. It needs `WGMeleeCombatant`, which the HeavyMelee trait adds. A heavy swing hits everything in
its arc, downed allies included. The mob does not start one with an ally in the arc, and drops it if an ally steps
in before the release.

- `chance` (0.3), `guardChance` (0.7) - the chance each time `cooldown` ends, against an open and a guarding target.
- `cooldown` (4, HeavyMelee trait 2.5) - time between tries. A try waits until the weapon is ready and the target in
  reach.
- `safeTime` (0.5), `frontArc` (120), `crowdRange` (2) - against a target that doesn't guard, a try also waits for a
  safe moment. The target is exposed, attack-locked or out of stamina, looks away by more than the arc, or its
  weapon is not ready for `safeTime`. Another hostile the mob sees within `crowdRange` blocks the try.
- `abortMargin` (0.75) - the windup is dropped if it ends with the target this far past the swing's reach.
- `feintShare` (0.35) - how far into a windup a feint breaks it off.

While it winds up the mob turns to its target, and the blow lands even if its melee task has ended.

**MobMeleeFootwork** - how the mob moves between attacks. Out of reach of a moving target it steers `leadTime`
(0.4) seconds ahead of it.

- `style` (Circle) - Circle stays in reach and circles the target (Soldier, Fanatic, Raider, Predator, Hive, Pack,
  Territorial). Lunge waits out of reach, darts in to attack and pulls back (no family). Press walks up and attacks
  from in front, with no circling or backing off (Undead). The traits are CirclesInMelee, LungesInMelee and
  PressesInMelee.
- `faceTarget` (true) - within `faceRange` (3) the mob keeps facing its target while it circles or steps back, as a
  player in combat mode does. Farther out it faces where it runs. The hold lasts `faceLinger` (1.5) after its
  footwork ends, so it is not dropped and restored with every swing.
- `standAgainstPassive` (true) - against a target that stands still, holds no weapon and winds up nothing, the mob
  stands in front and attacks, whatever its style. Footwork resumes when the target moves, takes up a weapon or
  winds up.
- `walkRange` (0, Press trait 3) - inside this range of its hostile the mob walks. Any style.
- Circle: `holdFraction` (0.8) - share of the weapon's range the mob closes to between swings. A mob already closer
  only moves sideways. `pressureFraction` (0.6) - the share kept against a target that guards or is exposed, with no
  side switching. `windupFraction` (0.6) - share of its swing's reach it closes to while winding up a heavy attack.
  `flipMin`, `flipMax` (1.5, 3.5) - seconds before it picks a side again. `flankAllies` (off, on through
  FlanksInMelee: Hive, MeleeTrained, MeleeDuelist) - with another attacker on the same target within `flankRange`
  (3), the mob circles away from it so the two end up on opposite sides. It counts as opposite past `oppositeDot`
  (-0.7, the cosine of the angle between them), and once in place holds it down to `oppositeKeepDot` (-0.35).
  `crowdFraction` (0.45) - closer than this share of the weapon's range, the mob eases back out.
- Lunge: `standoff` (1.6) - share of the weapon's range it waits at. `retreatTime` (0.8) - seconds it pulls back
  after an attack. `lungeMin`, `lungeMax` (0.3, 1.2) - the wait before the next attack. `flinchChance` (0.5) - chance
  to pull back from a target whose heavy attack can no longer be stopped.

A mob with no `MobMeleeFootwork` runs in and swings.

**MobMeleeReact** - a mob in melee answers what its target does. Every `interval` (0.05) it looks at a hostile it
sees within `range` (3.5) and its front `seeArc` (180). It does nothing with a gun in hand. It comes from the
MeleeBrawler, MeleeTrained and MeleeDuelist traits. A humanoid without it only raises guard.

- A heavy windup at the mob: after `reactMin` to `reactMax` (0.3 to 0.55) it picks one answer by weight. `guard` (1)
  raises guard. `parry` (0) raises guard `parryLead` (0.15) before the blow lands. `stepBack` (0) backs out to the
  target's reach plus `stepMargin` (0.5). `dodge` (0) backs off with the dodge move. `clash` (0) starts its own
  heavy attack, or guards when it can't. Guard and distance last `linger` (0.4) past the windup.
- An opening: the target is exposed, vulnerable, attack-locked or out of stamina, or ended a heavy windup within
  `punishWindow` (0.8). The mob starts a heavy attack with `punishChance` (0.5).
- A guarding target: a heavy attack started on it is a feint with `feintChance` (0).
- Three more openings, each rolled once as it starts: the target begins to use an item such as healing or a reload
  (`itemPunishChance`), the target raises its guard (`guardBreakChance`), or the mob gets outside the `behindArc`
  (200) degrees in front of the target (`backstabChance`). A hit starts a heavy attack. The chances are 0 unless a
  trait sets them: MeleeBrawler 0.1, 0.25, 0.25, MeleeTrained 0.3, 0.4, 0.5, MeleeDuelist 0.3, 0.6, 0.7.
- A mob with `readsWeapons` (on `MobSenses`) ignores the windup of an empty-handed target unless `cautionUnarmed` is
  set. Against a target holding a gun it stays as close as against one that guards.
- `restAbove`, `restBelow` (70, 40) - at the first stamina damage the mob backs off to `restRange` (2) times the
  target's reach, and comes back at the second. 0 turns it off.
- Each answer is a decision: `MeleeGuard`, `MeleeParry`, `MeleeStepBack`, `MeleeDodge`, `MeleeClash`,
  `MeleePunish`, `MeleeFeint`, `MeleeRest`, `MeleeItemPunish`, `MeleeGuardBreak`, `MeleeBackstab`.

**MobPullBack** - decides when a mob that would fall back with its squad, regroup or flee fights on, and when one
that pulled back returns. The Animal and Humanoid traits add it. The squad retreat and the morale states ask it, and
a mob that stays counts as Steady.

A mob stays for `standTime` (8) when:

- a hostile it sees is within `contactRange` (2.5) and moves at least `outrunFactor` (0.9) times its speed.
- it has nowhere to flee to.
- it took `hurtHits` (2) hits within `hurtWindow` (6) while pulling back.
- after `gainTime` (4) of pulling back it is less than `minGain` (2) tiles farther from the threat.

A mob returns, and can't pull back again for `returnHold` (10), when:

- it knows of no hostile.
- an ally within `helpRange` (8) fights a hostile in contact range and the mob has `helpHealth` (0.5) of its health.
- `reinforced` (2) more allies are near it than when it pulled back.
- after `minAway` (5) it has `recoverHealth` (0.6) of its health and a loaded gun or none.

A squad retreats in waves only when a member has a loaded ranged weapon (`retreatNeedsGuns` on `MobSquad`). Its
retreat ends at once when no member knows of a hostile. Each stay or return is a decision (`PullBackStay`,
`PullBackReturn`, scored by the reason) and is counted per family in `numob stats`.

**MobDifficulty** - on a mob, a grid or a map, the first found in that order when numob starts on the mob. 1 is
normal.

- `aim` - higher divides aim reaction, the miss ramp time and burst pauses.
- `awareness` - higher divides time to notice, time between looks and awareness decay. It multiplies hearing range,
  vision range, vision angle (up to 360), alert range, hostile memory and search length.
- `tactics` - higher divides flank cooldowns, the back-off distance and the morale levels for regroup and flee. It
  multiplies cover candidates, attack slots, advancers and heavy attack chance. In `MobMeleeReact` it divides the
  reaction time and multiplies every answer weight but guard, the punish chance and the feint chance.
- `toughness` - divides the damage the mob takes.
- `tier` - a `mobDifficultyTier` prototype that sets all four: Easy, Normal, Hard or Brutal
  (`Resources/Prototypes/_WG/Numob/mob_difficulty.yml`). A part set on the component wins over the tier.
- `difficulty` (1) - the value of every part that neither the component nor the tier sets.

**MobDoorUse** - opens doors on its path.

**MobEva** - in bad air the mob goes on internals from a charged suit tank, swapping a run-down one for a spare in
reach, or from any breathable tank it carries. Back in good air it comes off them after `keepOn` (5). It checks every
`interval` (0.5), asleep or not. `reservePressure` (300 kPa) is a run-down tank. `foulAir` (1) and `cleanAir` (0.5)
kPa of other gases put internals on and take them off. A module first dresses the mob or sends it to air through
`MobEvaCheckEvent`, as the crew's void kits and canister refills do. `MobEvaSystem.IsImmune` says whether a mob
needs no air. On CrewBody and the Eva trait. Walking out of bad air is `MobHazard`'s job.

**MobOverwatch** - covers a held hostile with its weapon drawn, standing still and facing the way the hostile would
come (`MobOverwatchOperator`). It stops when it may fight the hostile, numob no longer holds it, or it has covered it
unseen for `limit` (90). `enabled` (true) turns it on or off (the crew's skill traits, from Regular).
`MobOverwatchAttemptEvent` lets a module forbid it, as the crew do for the shuttle console, the guns and a crewman not provoked.
On CrewBody. `MobSensesSystem.Brace` is separate and only sharpens a mob's senses after a report.

**MobRules** - `engagement` (OnSight, or WhenAttacked, Never) says when the mob may start a fight. A module adds it
to a mob whose candidate hostiles it judges through `MobJudgeHostileEvent` (see How a mob gets its behaviour).

**MobItemUse** - picks up and uses healing items, and grenades found within `searchRange` (6).

- `supplyRange` (0) - how far the mob goes to a supply point. 0 is any point in its home area, or on its home grid
  when it has no area. Below 0 turns supply points off.
- `treats` (true), `treatGap` - whether and how often it treats its own wounds in a fight.
- `treatsCalm` (false, CrewBody true), `calmTreatGap` (8) - outside combat, `WGNumobCalmTreatCompound` checks
  carried medicine first, then a useful loose item in sight within `searchRange`. Crew fall back on the supplies in
  `conjureTreatment`.

**Grenades** (`MobGrenadeSystem`, task `MobGrenadeOperator`) - a mob throws a grenade it carries or picked up at a
hostile it lost sight of `minUnseen` (3) seconds ago. It aims at the tile nearest the last seen spot that has a clear
line to it, so the blast reaches round the corner. It shouts its `grenade` bark (or a plain line) first. It keeps the
landing outside its own blast and clear of anyone it spares, leaves `minFuse` (1.5) on the fuse at landing, checks
again before letting go, and keeps its side from hunting into the blast (`BlastHeld`). One throw per group per grid
every `groupCooldown` (20) seconds. The group is the mob's `MobGroupKey`. These three are operator fields, and
`MobGrenade` overrides `minUnseen` and `groupCooldown` per trait. Families change who throws, at whom and whom it
spares through `MobGrenadeAttemptEvent`, `MobGrenadeTargetsEvent` and `MobGrenadeSpareEvent`, as the crew do.

**Supply points** (`MobSupplySystem`) - the storage a mob takes healing items, ammo, guns, grenades and
extinguishers from when it needs them and is out of a fight (no hostile known, no alert, no hit within
`threatMemory`).

- Every locker, crate, anchored storage and anchored wall cabinet on a grid counts. A grid's list is made when one
  of its mobs first needs something, and made again once it is 30 seconds old.
- A mob uses only the ones on its home grid, or on the grid it stands on when it has no home.
- It walks to the storage and opens it, which puts a locker's or crate's contents on the floor. It takes the item
  and leaves the storage open.
- It unlocks locked storage on its home grid. A mob with no home leaves locked storage alone.

**MobAid** - treats an ally that is down or dead and can't help itself. From the HelpsAllies trait (in Soldier,
Raider and Merciful). The mob uses the item on the ally as a player does, so the game's healing and defibrillator
rules apply.

- An ally in crit, or down on a Wolfmed body, gets a healing item that treats its damage.
- A dead ally is brought back with a defibrillator. If its damage is too high for the shock, the mob first heals it
  to `reviveMargin` (5) under its death threshold, and only when a defibrillator is there for afterwards. A
  defibrillator needs both hands. The gun goes into a bag, or onto the floor when no bag takes it, and comes back out
  when the visit ends, however it ends. `gunAwayTime` (30, on `MobInventory`) is the longest it stays away. A
  defibrillator with no charge is not taken.
- A mob that is down or has surrendered treats nobody.
- `range` (12) - how far the mob looks for an ally. `checkInterval` (1) - time between looks.
- `medic` (false, Medic trait true) - a medic goes at once. Others wait `deferTime` (3), so a medic in the squad
  takes the ally first. One mob treats one ally at a time. The ally is reserved for `seekClaimTime` (3) while a mob
  is on its way, renewed at each look, and for `claimTime` (20) once it treats.
- Out of a fight the mob may fetch the item from the floor or a supply point. In a fight it uses only what it
  carries, and only when the ally and the way to it are out of every known hostile's sight.
- Out of a fight with nothing found that way, the mob looks farther every `fetchInterval` (5), when `fetches` (true).
  It searches its home area, or its home grid when it has no area (`fetchRange` 0, a number makes it a tile range).
  It looks on floors and furniture with no line of sight needed, then in supply points there, then, with
  `takesFromFallen` (true), in the hands and kit of an ally that is down or dead. It walks there and takes it. Any
  mob with `MobAid` does this. The ally it set out for stays its ally while out of `range` on that walk.
- `callsForAid` (true) - a mob with `MobComms` that has nothing to treat a downed or dead ally with calls it in, at
  most every `callCooldown` (30). Every friendly mob with `MobAid` on those comms then counts that ally as one to
  treat for `callTime` (120), however far it is. A medic goes first, as for any ally. The decision is `AidCall`. A
  medic does not call, nobody calls for a dead ally that healing cannot bring back, and an ally is called for once
  per `callTime`, whoever calls.
- `medicWait` (20) - a mob with nothing for an ally calls a medic that can hear it and waits this long before it
  fetches an item itself. An item neither on the mob nor within its `searchRange` counts as one to fetch. With no
  living medic on its comms, or inside its own `callCooldown`, it fetches at once. 0 turns the wait off. A medic is
  asked once per ally per `callTime`, whoever asks.
- A dead ally is healed only when healing everything the item treats would bring it under the defibrillator's
  threshold. An ally lying past the mob's leash and `searchStray` is left.
- `throws` (off, on for Soldier) - in a fight the mob throws a hypospray or healing item it carries to an ally that
  is up, has lost `throwHurt` (0.4) of its health, carries no healing item and stands within `throwRange` (7) in the
  mob's sight, when the ally or the way to it is in a hostile's sight. The mob keeps its items once it has lost
  `throwOwnHurt` (0.2) of its own health. `throwCooldown` (20) - the wait between throws. The ally picks the item up
  from the floor like any other.
- `maxTries` (12), `retryDelay` (1), `giveUpTime` (60) - after that many uses on one ally the mob leaves it alone
  for `giveUpTime`. The same after more than `seekTries` (3) starts in a row that never reach the ally, or more than
  `seekTries` walks to it that fail or find it out of reach. Starts closer together than `seekGap` (3) count as one.
  An ally another mob is treating, or one inside a container (carried or in a pod), is left alone.
- `revive` (true) - whether the mob uses a defibrillator at all. `revivable` (true) - the mob does not turn
  unrevivable when it dies, so allies and players can shock it. It stays uncloneable.

**MobMercy** - a calm mob treats a downed or dead foe as `MobAid` treats an ally, after every ally. From the
Merciful trait, with options set by Arrests and Disarms. Nothing happens while the mob has a hostile, an alert or a
fresh hit.

- `foes` (`HumanoidAppearance`) - whitelist of foes that get mercy. The foe must also be of a faction hostile to the
  mob.
- The first treatment gives the foe mercy. Every mob with `MobMercy` on the giver's side then leaves it alone, also
  once it stands again. Mobs without the component fight it as before.
- Mercy ends when the foe damages a mob of that side. It is then fought as any hostile and never healed by that side
  again. It is still cuffed and disarmed when it goes down.
- A cuffed foe is left alone while cuffed.
- `disarm` (false) - before healing, the mob takes the foe's weapons from its hands, worn slots and bags. It takes
  what passes `weapons` (guns and explosives) and melee weapons dealing at least `minMeleeDamage` (10), so a crowbar
  goes too. A weapon within `looseRange` (1) of the foe, such as its dropped gun, is taken as well. Each take lasts
  as long as stripping it, at least `takeInterval` (1), and the owner gets the strip warning. The weapon goes into
  the mob's bags, or to its feet when no bag takes it.
- `arrest` (false) - before healing, the mob cuffs a living foe with what passes `cuffs` (`Handcuff`). It carries or
  finds the cuffs like any item and uses them on the foe as a player does. After `cuffTries` (3) it heals the foe
  uncuffed. A dead foe is cuffed once it lives again.
- `range` (12), `checkInterval` (1) - the look for a foe to disarm or cuff. `seekTries` (3), `seekGap` (3) and
  `giveUpTime` (60) work as on `MobAid`.
- A calm mob carrying taken weapons brings them to the nearest storage with `MobArmoury` on its home grid, looked for
  every `stashInterval` (10). A locker is unlocked, opened, filled, closed and locked again, and one found open is
  closed. Storage the mob cannot walk to is skipped. After `seekTries` walks that never arrive it leaves that
  storage for `giveUpTime`. With no such storage it keeps the weapons. A walled-in storage on the home grid is still
  picked, and only the give-up ends the walks to it.
- A foe still to disarm or cuff comes before healing any other foe. Cuffs count only when the mob carries them or
  they lie loose, not inside storage. A foe with no hands is not cuffed.

**MobArmoury** - a marker for mappers. Put it on a locker, crate or anchored storage that should take the weapons
merciful mobs bring in. A gun rack holds guns in item slots, not storage, and takes none.

**MobLoot** - once no hostile is sensed, the mob gathers items into its bags and keeps them. `LootBodies` turns on
`bodies`, `LootArea` turns on `floor` and `storage`, and both share `LootWants`, which has a limit per kind of item.
Mercenaries, Explorers (with their bosses and medics) and Punks have both.

- `wants` - what it takes, most wanted first. Each entry has a `whitelist`, `tables` (spawn tables whose items count,
  such as the salvage treasure tables) or both, and a `max`, the number the mob carries before it stops wanting that
  kind. A stack counts as one. With no room left, the mob drops the bagged item it wants
  least, if it wants it less than the new one. It never drops weapons or ammo.
- `bodies` (false) - a dead, downed or surrendered body in sight that is not an ally, searched hands first.
  `interval` (1.5) is the least time per item and `maxItems` (6) the most it takes from one body. With `stripTime`
  (true) an item the body wears or holds takes as long as stripping it, and the body's owner gets the strip warning.
- `floor` (false) - loose items in sight.
- `storage` (false) - supply points on its home grid within `storageRange` (30), looked through every
  `storageScanInterval` (10).
- `range` (8) - how far it looks for a body or a floor item, every `scanInterval` (2).
- `seekTries` (3), `seekGap` (3) - walks to the same body or item start at least the gap apart. After that many
  walks that never arrive the mob is done with it.

**MobInventory** - replaces the mob's built-in gun with a kit from `mob_kits.yml`.

A kit (`mobWeaponKit`) has:

- `glove` - the marker item. `mobs` - mob prototypes that get the kit with no marker item.
- `weapon` - the gun the mob holds when its loot gives it none. `ammo`, `spares` - what it loads and how many spares.
- `offhand` - an item for the other hand. `sidearm` - a second weapon stowed in a bag.
- `keepMarker` - leaves the marker item on the mob.

The component has:

- `supplies` - items put in the mob's bags when it is armed, each with an `amount` (1) and a `chance` (1).
  Mercenaries and Syndicate get a bruise pack and a gauze at a chance, punks a gauze. The in-hand items of the mob's
  loadout, which a simple mob drops at its feet because it has no hands yet, are stowed at the same time.
- `extraSupplies` - more items for the bags, for a trait that adds to another trait's `supplies` (Medic, Arrests).
- `markerSlots` (gloves, neck) - the slots checked for the marker item.
- `lootSlots`, `bags` - the loot bundles in these slots are rolled into real bags. A loot roll leaves out the weapon
  the kit already gave.
- `stowSlots` (back, belt) - spare magazines and the sidearm go into the bags made from loot bundles, then the items
  worn in these slots.
- `earlyReload` (0, 0.34 on `RealWeapons` and its variants but Explorer and Cult) - reloads before empty when no ally
  is reloading.
- `reloadAnyway` (2.5) - a mob with no cover to reload in reloads in the open after this long.
- `drawSlots` (CrewBody: back, suit storage, belt, pockets) - slots it draws its weapon from at a fight
  (`MobDrawWeaponOperator`) and holsters it to after (`MobHolsterWeaponOperator`), a gun in the first slot over any
  other. The draw is a plan of its own, so the fight is planned with the weapon in hand. A weapon it picked up is
  drawn where it is held and holstered in the first free slot that takes it. A dry drawn gun goes back to its slot
  and the next best weapon comes out (numob's stow). `MobWeaponDrawnEvent` tells modules of a draw, and the crew
  call it aloud.
- `prefersGuns` (false, CrewBody true) - an unarmed mob looks for a gun before a melee weapon, even one that never
  had a gun.
- `bottomless` (false) - never runs dry. An empty gun with no ammo found refills where it stands after the usual
  reload time. The crew set it from `InfiniteAmmo` as the traits go on.

`MobInventorySystem` is split by job. `.Kit` arms the mob on spawn, `.Guns` answers gun state, `.Reload` finds ammo
and reloads, `.Ammo` tracks reserve ammo, `.Hands` stows and wields, `.Draw` draws from and holsters to the draw
slots. The gun and hand primitives need no `MobInventory` on the mob, and the crew use them too:

- `GetAmmo` - a pump gun's spent shells and a bolt-action's spent chambered case don't count.
- `Rack` - cycles a pump gun, or closes an open bolt or works it to clear an empty or spent chamber, without toggling
  the wield.
- `ClearSpent`, `IsFull`.
- `Wield` frees a hand by stowing, never by dropping. `Unwield` frees the hand on the same tick.

The ammo and ammo-box searches pass their limits to `MobItemUseSystem` in the `MobItemQuery` (`MinRounds`,
`AmmoFor`), which the candidate event carries to the handlers.

What a mob with a kit does:

- It reloads from spare magazines and drops the gun on death.
- The magazine it takes out, and anything in its other hand when it needs that hand, goes into a worn bag or a spare
  slot. When neither takes it, a magazine drops to the floor and anything else is kept to drop on death, like loot
  that did not fit.
- With a gun that is empty or at `refillAt` (Last) and no loaded spare, it walks to an ammo box whose rounds fit,
  carried or in sight. It takes the box in hand and uses it on the magazine in the gun, or on the gun itself when it
  takes loose rounds (revolver, shotgun, bolt rifle). The box moves its rounds over one at a time. When the refill
  ends the box goes into a bag or a spare slot.
- Low on ammo and with no hostile, alert or threat, it fetches ammo for its gun from the floor within `searchRange`
  or from a supply point, and puts it in a bag or a spare slot. With no magazine or loose round to fetch it takes an
  ammo box whose rounds fit. A mob that put its dry gun away fetches ammo for that gun the same way.
- With none to fetch it fills up from a fitting ammo box: the gun or its magazine first, then its carried magazines,
  emptiest first. A dry gun it put in a bag is taken out again for this.
- The ammo state shows on the overlay's gun line and is what `MobAim` and `MobSquad` read. The `LowAmmo` bark fires
  when the state gets worse.
- With no ammunition left it draws the kit's `sidearm`, a melee weapon. The empty gun goes into a worn bag, or stays
  in the other hand when none takes it.
- With no gun it can fire, it picks up a loaded one from its bag or the floor, its own included.
- A gun that takes one round in an item slot, such as a crossbow, is loaded from the ammunition the mob carries.
- A gun that recharges is never empty and needs no `ammo`.

**MobHive** - from the Hivemind trait (Xenos, Flesh, Silicons). Every hive body of one group is one mind. There is no
node body, and the hive ends with its last body. A body still has to notice a hostile with its own eyes. Once one
does, the hive knows it with no delay and no call. The hive never sends every body:

- `bodiesPerHostile` (2), `gunBonus` (1) - bodies sent at one hostile, counting bodies already fighting it.
- `maxCommitted` (6), `maxShare` (0.4) - most bodies fighting or sent at once, and most share of the live bodies.
  Sent bodies are the nearest awake ones that are free and not badly hurt. The rest hold, braced.
- The local shout is off (`alertRange` 0). A held body that hears a sound or half-sees something does not go to look.
  The hive sends one scout there. After a fight it sends `scouts` (2) to where it last fought, within `trailTime`
  (60).
- `withdrawHurt` (0.6) - a fighting body hurt past this is pulled back (it flees) once a fresh body can take its
  place. No body flees, regroups or surrenders on its own.
- `withdrawShare` (0.6) - after losing this share of its most bodies the whole hive pulls back for `retreatTime`
  (20), then only ambushes. It sends nobody and bodies fight only what they see. `ambushTime` (0, HiveRegroups trait
  180) - after this long in ambush with no hostile known, the hive hunts again with the bodies it has left. 0 keeps
  it in ambush for good.
- Each body is pulled back by its own `withdrawHurt`. The hive's other numbers combine its bodies' as a squad's do:
  the lowest `withdrawShare`, the longest `retreatTime` and `ambushTime`, and the mean of the rest.
- The HiveStrike trait (Xenos, Flesh) adds `MobPack` with `tell` (0.6). Once the sent bodies are in their slots they
  hold facing the target for the tell, then rush together.

**MobComms** - reports a hostile to allies out of earshot. From the Radio trait (Crew, Syndicate, Mercenaries,
Pirates, Marines, Explorers) or the HiveCall trait (Constructs). A report sends only the nearest few allies and
braces the rest, so one mob can't pull a whole base. A listener's module can refuse a report
(`MobCommsDeliverEvent`). The caller's module hears that one went out and how many it reached (`MobCommsSentEvent`).
The crew pass reports only between working crew headsets on the intercom, and the caller says its line.

- `kind` (Radio) - Radio reaches allies on the same map after `delay` (1.5), with a radio bark and click. If the
  caller stops fighting in that time the report is lost. Hivemind reaches allies on the caller's grid only, at once
  and silently.
- `jammable` (true, HiveCall false) - a radio jammer near the caller or a listener blocks the report.
- `range` (80, HiveCall 40), `cooldown` (15, HiveCall 10) - reach and time between two reports from one mob.
- `responders` (2, HiveCall 3) - allies one report sends. Only awake allies that aren't fighting, alerted, fleeing
  or surrendered go. An ally asleep at that moment (no player within `npc.player_pause_distance`, 32, and not on a
  low-power turn) is only braced.
- `netCap` (4, HiveCall 5) - most allies sent toward one hostile at once across every report. A sent ally counts
  until its alert runs out and while it fights that hostile, so reports can't chain into a rush. The net is the
  caller's group. Only allies of its group hear a report and count against the cap.
- `braceTime` (20) - allies that hear but aren't sent stay put and notice hostiles at once.

**MobBark** - barks on 33 events. `sets` lists the bark sets it speaks from, and the first with lines for an event
wins. The Humanoid body sets the events but names no set. The Animal body has no set and barks with emote sounds
only.

**MobWary** - one component behind Prey, Herd and Territorial. It steps its reaction through calm, uneasy, hold,
flee and fight. Its senses notice and track what it fears as held hostiles and keep its threat. It passes its notice
to allies (`MobSensesSystem.WarnAllies`). Wary allies grow uneasy or react with it, others get a contact alert when
it reacts. Its flight is morale's flee state, so Prey and Herd carry a `MobMorale` that flees for nothing else. A
wary mob with no way out (`MobGiveUpOperator` `Retreat` in `WGNumobFleeCompound`) fights a close threat in melee or
holds. A wary mob holds every known entity its faction is not hostile to, so it fights only what it claimed.

- `reaction` (Flee) - Flee or Fight.
- `fears` - the factions it reacts to, though its faction is not hostile to them.
- `warningTime` (0, Territorial 2) - a territorial fighter's grace period before attacking. A hit provokes it at
  once.
- `noticeRange` (10), `reactRange` (5), `panicRange` (2), `runDistance` (10), `holdTime` (12) - the distances and the
  wait.
- `fightTime` (6), `fightsOnlyAttacker` (false, true on Prey and Territorial through WGFearsEveryone) - a fleeing
  mob with no way out fights a threat within `panicRange` for `fightTime`, or holds still. With `fightsOnlyAttacker`
  it fights only the one that hurt it a moment ago and holds still for anyone else.
- `patience` (6) - for Fight, how long a mob it fears may stay.
- `warns` - the mob leaves the factions it fears alone until it fights, even where its own faction is hostile to
  them. It says a `warn` bark at the feared mob, again every `warnInterval` (4). It attacks when that mob comes
  inside the react range, is still in the notice range after `patience`, hurts it, or (`shotsProvoke`, true) fires
  a gun in its sight. Allies in alert range join. One that leaves is forgotten, and its next visit gets the full
  warning again.
- `rushScale` (1.5) - react range multiplier while the threat charges the mob.
- `groupScale` (0.85), `groupFloor` (0.5) - react range multiplier for each ally within notice range, and the least it
  shrinks to. A herd lets a threat come closer than a lone animal does.
- `darkScale` (1.5) - react range multiplier for a threat standing in the dark.
- `homeScale` (0.03), `homeMax` (0.5) - share of react range added per tile from its leash home, and the most added.

A fleeing mob runs `step` tiles away from its threat (`MobPickBoltOperator`), trying the headings in `angles` in
order.

**MobHazard** - the mob stays off tiles that would hurt it and leaves one it stands on. Hazards are the entities and
tile effects of its `set` (a `mobHazardSet`, default `Default`), fire, bad air, and a tile where its surroundings
have recently hurt it (`hurtMemory`, 2). A burning mob on a safe tile rolls to put itself out. Animals, humanoids
and constructs have it.

- `explosives` (false, true on Humanoid, Construct and `KnowsExplosives`) - tiles within `blastRange` (3.5) of a
  primed explosive lying loose count as hazards, at the explosion's own radius when that is wider. One still in a
  hand counts for nothing. A primed flashbang or pellet grenade counts the same, a flashbang at its flash range when
  that is wider. No cover, flank or other walk is planned through such a blast. A walk that ends in a blast, or leads
  into one from outside, is given up (decision `BlastDrop`), so a mob picks again when a thrown grenade slides. Mobs
  hear a flashbang, pellet, smoke or gas grenade go off as a loud sound.
- `escapeRetry` (3) - the wait before a mob that found no way out of a hazard looks again.
- `escapeRange` (8) - how far it looks for a safe tile. `hurtClearance` (3) - hurt by something with no hazard on
  its tile, such as radiation, it goes at least this many tiles away. The picked tile always lies past the move's
  arrival range, so the mob does walk.

**MobWindowCare** - a humanoid does not shoot, grenade or smash a window with air on one side and vacuum on the
other. Under attack (`suppression` above 0.05) it fires through one, and so does a mob standing in vacuum itself
(`caresInVacuum`, false). `enabled: false` turns it off, as Suicidal does.

**MobPack** - pack members of one group take places on a ring round the target and rush together.

- `shadowRange` (6), `spread` (50) - the ring's distance in tiles, and the degrees between members.
- `minAllies` (2), `shadowTime` (8) - they rush once this many allies are in place, or after this long.
- `tell` (0, HiveStrike 0.6) - once all are in place they hold for this long, then rush together.

**MobHerd** - wander and flight favour staying near herd members of its group. `range` (20), `cohesion` (3).

- `alignment` (1) - how strongly a wandering member walks the way its herd moves.
- `followShare` (0.4) - when this share of the herd is moving, a standing member sets off too.

**MobLights** (on `Humanoid`) - switches the lights the mob wears or holds (head, belt, suit, hands) through the
player's toggle action. Off while it lurks or holds an ambush. On when it has no hostile, is searching or lost its
hostile in the last `lostLight` (20) seconds, has no light on, and its spot is darker than `wellLit` without them.
Otherwise they stay as they are. `checkInterval` (2), slowed in low energy. A mob with no light does nothing.

**MobLurk** - a member with few allies beside it hides out of the target's sight and waits.

- `maxAllies` (0) - the most allies it may have beside it.
- `range` (5), `notice` (12) - it hides between these distances from the target and attacks within `range`.
- `patience` (20) - it also attacks after this long, when hurt, or when members of its group arrive.
- `letPass` (false, Cunning true) - with more than one hostile known, it lets the first come within `range` and
  attacks when a second one does.
- `group` (off, on through the Ambusher trait) - the mob lurks together with allies within `groupRange` (15) that
  also have it. Allies beside it don't make it attack. The group attacks together when the target stands within
  `zone` (6) of `minInReach` (2) of them, when one of them is hit, or when `patience` runs out. Alone, a mob follows
  the rules above.
- `blockShare` (0, Ambusher 0.34) - this share of the group, the members nearest where the target was first
  noticed, go there when the group attacks to block its way out. A mob gives that up after `blockTime` (12) or when
  hit. It has arrived within `blockReach` (1.5) of the place. With `holdsExit` (true) it then stays for `holdTime`
  (30, decision `BlockHold`), fights a hostile that comes within `holdReach` (2.5) of the place and goes back when
  the hostile backs off. With `holdsExit: false` it gives the place up on arrival.

A module that knows of an opening numob doesn't commits a lurking or shadowing mob with `MobLurkSystem.Spring` and
`MobPackSystem.Spring` (decision reason `Opening`). The Remade spring one when its prey's back is turned or someone
is pinned.

**MobLeader** - raises the morale of its group. The Leader trait gives it for good. A squad with `electLeader` gives
it to the member it elects.

- `range` (10, Leader trait 14), `steady` (0.2) - members of its group within range get `steady` added to morale.
- `deathPenalty` (0.8), `enrage: true` - allies that see it die take the penalty, or with `enrage` gain it.

**MobDormant** - stands still until it sees a hostile itself, is hurt or hears a loud sound.

- `wakeDelay` (1) - how long before it acts.
- `wakeLoudness` (1) - how loud a sound must be to wake it. A gunshot is 1.4, a melee fight 0.6. 0 turns waking by
  sound off.
- `resetAfter` (30), `homeRange` (2, Dormant trait 0.5) - after this long with nothing known it walks back to within
  `homeRange` of its home and goes still there.
- A mob whose prototype sets `AggroVisionRadius` above `VisionRadius`, such as a mimic, sees that far while awake
  and gets its short sight back when it goes still.

**MobHaunt** - a calm mob spends time at the idle spots of its home grid. The `Humanoid` trait has it: humanoids
stand by fires, sit on chairs and benches and rest in beds. A grid's spots are listed once, the first time one of
its mobs looks for one.

- `uses` - the kinds of idle spot. Each has a `whitelist`, a `pose`, `seats` (1, how many mobs share a spot),
  `stayMin` (15) and `stayMax` (40) in seconds, and `cooldown` (60), how long a mob stays away from a spot it left.
- `pose` - `Stand` puts the mob beside the spot, facing it. `Sit` buckles it onto an anchored seat. `Lie` buckles it
  into an anchored bed, where it rests. A seat or bed a player is in is left alone.
- `range` (12) - how far from the mob a spot may be.
- `calmTime` (60, Humanoid 120) - how long it waits after it last saw a hostile. It also waits out any alert and its
  guard time.

**MobRoutine** - idle humanoids cycle 6 minutes at idle spots, 4 on patrol, 6 at idle spots and 4 resting, starting
at a random point in the cycle. A mob without a free bed falls back to its idle spots.

**MobPatrol** - with `roam: true` it visits the areas of its grid that have gone longest without a visit, and patrols
share visit times. With `wholeGrid` it picks among the rooms of its whole home grid (`MobRoomsSystem`), the least
lately walked first less the walk there, skips rooms with bad air, and its leash stretches to the grid. A `route` of
tile offsets from the spawn point, which moves with its grid, or a module's patrol
points (`MobPatrolPointsEvent`, `MobPatrolPickedEvent`) take precedence. `mode` (Loop) is `Ordered` to stop at the
end, `Loop` to wrap, `Random` to pick another stop or `PingPong` to reverse at each end. A stop has an `offset` and a
`wait` in seconds. A failed move skips the stop after a short backoff, and an interrupted visit keeps its index.

A single mob can take more traits than its family's, listed under `traits` on its `Numob`.

## Home areas

Humanoids with `area: true` on `MobLeash` share a home area. Nearby homes of one faction on a grid form a group. Its
bounding box grows by `margin` tiles on each side, and mobs may go `stray` tiles past that. Humanoid sets 12 and 8.

`WGNumobAreaMarker` fixes the area for the mobs that spawn inside it. `size` on its `MobAreaMarker` sets the box.
Animals, undead and constructs keep a distance leash. To search where it lost a hostile, a mob goes `searchStray`
(12) tiles past its leash.

## Cvars and commands

- `wg.npc.numob` (default true, server only) - read as each mob spawns. Off, a new mob is neither converted nor run
  by numob and keeps its original root task, except in `always: true` families (crew, traders, cavern raiders). A mob
  keeps the state it spawned with through death, rising and faction changes.
- `wg.npc.numob_difficulty` (default 1, server only) - the difficulty of mobs with no `MobDifficulty` on them, their
  grid or their map.
- `wg.npc.numob_convert` (default true, server only) - the conversion switch, read as each mob spawns. Off, only
  `always: true` families and maps with `NumobConvertMap` (the arena, `numobdemo`) convert. Only simple mobs convert:
  the root task must be in a `mobConvertRoots` list or the family's `roots`, and a prototype in `exclude` keeps its
  own. More rules, all in `mob_families.yml`:
  - Kept mobs never convert unless their family has `always: true`. The `Kept` entry lists them by root task
    (`keepRoots`: turrets, utility bots, traders, crew), prototype (`keepParents`: city residents, ship squatters,
    cavern people) or component (`keepWhitelist`: `Trader`, `WGStranger`, `WGCrew`). People with a dialogue menu
    belong here.
  - A mob with no family of its own falls to a fallback by body and faction: `AnyUndead`, `AnyConstruct`,
    `AnyMonster`, `AnyPrey` (the `Passive` faction), `AnyHumanoid`, then `AnyAnimal`.
  - A root task with its own quiet-time habit (eating corpses, food or ore, mopping, following an owner, a Remade's
    hiding place or hunt point) is on the `KeptHabits` list. For such a mob `WGNumobIdleCompound` runs that habit
    first through `MobOriginalRootPrecondition`, and numob does the rest.
  - `keepRoot: true` on a family keeps its members on their own root task and only adds the traits. Little of numob
    reaches such a mob, since its old task still picks its targets and moves.
  - Not converted, because their fight is their own: mobs that maul a downed target to death
    (`FaunaMaulCompound`, `ChimeraHostileCompound`, `PolarisHooliganCrabCompound`), attack through walls
    (`FaunaXrayHostileCompound`), kite with no gun (`FaunaKiteCompound`), the fugu, slimes, the Remade spitter,
    lurker and infector, the spider queen, the gingerbroodmother and rat servants.
- `wg.npc.numob_idle_mode` (server only) defaults to `sleep`. Idle mobs beyond their sleep radius stop
  planning, moving and sensing. A nearby player wakes them. A ghost doesn't count. Combat, fresh harm,
  active rescues and urgent crew duties keep mobs awake at full rate. A crewman with a chore or a walk back
  to a post stays awake in low energy. Modules request these rates through `NPCStayAwakeEvent` with
  `StaysAwake` or `Unhurried`.
  - `lowpower` keeps distant idle patrols running in low energy too. `fullpower` keeps every Numob awake
    at full rate. Unknown values fall back to `lowpower`. Other NPCs use their usual sleep rules.
  - In low energy, `lowEnergyThink` (0.5 s) spaces out plan steps. Each step accounts for elapsed time.
    `lowEnergySlowdown` (3) stretches the other checks. Distant, quiet walkers can hold a course across
    open floor for up to six ticks. Doors, turns and the approach to a destination get full steering.
    `wg.npc.numob_low_power_budget` (40) limits how many low-energy thinks begin each tick.
  - Empty maps count as distant once the first player survey has run. The extra slowdown for perception
    and planning is disabled when the server turns off the player distance checks.
- `wg.npc.numob_overlay` (default false, client only, needs the Debug admin flag) - on, every living `Numob` mob
  within 20 tiles gets a box above its head: its family, states (asleep, wary, morale with suppression, last stand,
  dormant, awake, returning home), current action, command and suspended orders, job, planner status, encounter
  phase, break or post, and target with distance and seen or hidden.

  The mob nearest the cursor, within 64 pixels, also shows:
  - Its traits, four to a line.
  - One line each, when it applies: its hive, comms state (reporting, responding or braced), alert, how long it stays
    tense, its group's phase when not calm, awareness, gun with rounds, ammo state and `dry` or `blocked by ally`,
    engagement rule, air, hazard, overwatch, drawn weapon, reload or empty time, ducking or no cover found, squad with
    role and confidence and retreating, surrendered or routing, attack slot, order, mercy and home area.
  - Its 5 newest decisions with score and age in seconds.
- `numob <uid> [why|why off]` - what a mob got, what it runs and what it decided lately. `why` traces its plans.
- `numobdemo [seed] [vessel] [event] [family]` - builds a vgroid on a new map with convert on, puts a ship beside it
  and moves you onto the ship. Takes about 3 minutes. Arguments go in any order. The defaults are a random seed,
  Guppy, `BluespaceDungeonBasalt` and the vgroid's own mobs. A family swaps every vgroid mob for a random arena
  spawner mob of that family on the same spot.
- `numobcrew board|fight|clear` - sets up a ship crew test. `board` spawns a crewed ship to board and a kitted ship
  for you. `fight` spawns two crewed ships ordered to attack each other. `clear` removes them. Arguments name the
  vessels, crew profiles and a boarding rule (`warn`, `ignore` or `hostile`).
- `numob stats` prints the counters for the current interval and starts a new interval.
- `numob barks` lists spoken lines and why other lines were skipped.

Each mob keeps its last 16 decisions, in View Variables on the `Numob` component under `Log`. Every hit on an ally
logs a `FriendlyHit` decision on the shooter and a server log line. Numob's decisions are the `MobDecisionKind`
names. Another module logs under a name of its own with the string overload of `NumobSystem.Log`, without adding to
the enum.

## Tracing

The trace writes a server log line on the sawmill `numob.trace` each time a mob does something. Off, it costs
nothing.

`wg.npc.numob_trace` (default false, server only) turns it on for every mob with `Numob`.
`wg.npc.numob_decision_log` (default false, server only) keeps each mob's recent decisions and their counts for
`numob <uid>` and the overlay. The line kinds:

- `decision` - each decision as it is recorded, with its place and score.
- `plan` - the plan's root branch in brackets (its number and first task), then `start`, `step` with every step
  passed since the last line, `replaced` by another plan, `failed` (with `melee` and the NPC melee status when it
  has one), `ended` or `stopped early`. Steps count from 1.
- `senses` - the target, seen or hidden, and the alert kind, when either changes.
- `hurt` - damage taken by type, then who dealt it, with `ally` when an ally dealt it.
- `state` - which of asleep, dormant, tense and fleeing apply, when that changes.

A line holds the time in seconds, the mob's net entity id, its prototype, its family, the kind and the detail:

```
812.4 4312 MobMercenary Mercenaries plan [46 MobFindRestock] start step 2/4 MobFindRestock>MoveTo
812.9 4312 MobMercenary Mercenaries plan [46 MobFindRestock] stopped early at step 2/4 MoveTo
```

A plan that failed had a step's operator fail. One that stopped early failed a step's check or lost its place to
nothing better. One that ended reached its last step.

`-` means none: no family, plan, target, alert or state. Turning the trace on writes each mob's current plan, senses
and state once.

## The arena

The arena is `/Maps/_WG/Numob/numob_arena.yml`, loaded with `loadmap` and `mapinit`. Its mobs are spawner markers
(`mob_spawners.yml`). The map has `NumobConvertMap`, so they convert whatever `wg.npc.numob_convert` says.

- The start room, the mercenary scenes Squad and Choke, the zombies and the viscerators.
- Hall, Dead end, Items (guns, ammo, melee, grenades and healing on the floor), an open field and the dinosaurs.
- Eleven humanoid bases of 30 by 25 tiles: Mercenaries, Punks, Cultists, Explorers, Syndicate, Pirates, Marines,
  Wizards, VoidShades, Squatters and the experimentation victims. Each has beds, seats, a fire, lockers and crates
  with guns, ammo and healing items, airlocks on their own power, and items on the floor.
- The livestock, then the alien, construct and animal rooms.
- Two rows north of the rest, one room for each family with no room above: prey and timid animals, other animals
  and vermin, kiters, lurkers (mimics among real closets, crates and an airlock), Remade, wild xenonids, any
  humanoid, ship crew (bar, kitchen, medbay, janitor's corner), cavern raiders, traders and civilians, the pattern
  bosses and the rogue silicons. A family with few mobs elsewhere has more of them in its own room.

## The demo base

The demo base is `/Maps/_WG/Numob/numob_demo.yml`, loaded with `loadmap` and `mapinit` like the arena. It is one
walled mercenary base of 60 by 40 tiles on a Grasslands planet: rooms on hallways, no open yard, 30 mercenaries from
spawner markers. One `WGNumobAreaMarker` makes the whole base their home area.

- The player starts at (40, 4), south of the base behind a line of rock. The cache there holds armour, a helmet, a
  duffel bag, a pistol, a submachine gun and a shotgun with ammo, medkits and grenades, beside a fire.
- The gate is the gap in the south wall at (39-41, 20). It opens on the gate yard, the only open room, with
  barricades, crates and two fires. A cargo store is west of it and a training room east of it. A side door is in
  the east wall at (70, 38).
- Hallways: a spine runs north from the gate yard at x 39-41 to the command room door at (40, 50). Two hallways cross
  it and run the width of the base, at y 38-39 and y 48-49.
- Between the gate yard and the first hallway: barracks and mess to the west, armoury and vault to the east. The
  vault opens only from the armoury.
- Between the two hallways: recreation room and kitchen to the west, med bay and ward to the east.
- North of the second hallway, west to east: generator room, supply store, command room, officer quarters, a second
  barracks.
- The armoury, vault, med bay, ward and command room have airlocks, nine in all, powered from the generator room.
  The other doors need no power.
- Every room and hallway has unpowered wall lights, and the planet has a day and night cycle.
- Ammo lies on racks in most rooms and both hallways. Guns, ammo and grenades are in the armoury and vault. The
  armoury's gun safes need access the mercenaries lack. One defibrillator is in the med bay and one in the command
  room.

What to look for, and where:

- Radio reports and the cap on responders: start a fight in the gate yard and count who comes down the spine.
- Supply points: the gun safes and ammo racks in the armoury, the lockers in the barracks, the medicine lockers and
  the defibrillator in the med bay.
- Idle life and routine: the beds in the barracks and ward, the mess and recreation tables, the seats at the fires.
- Patrols and body finds: leave a body in a side room and wait.
- Door use: every room is behind a door, and the armoury, med bay and command room are behind airlocks.
- Cover and flanking: the barricades in the gate yard, the training room and the spine. The two hallways and the
  doors between neighbouring rooms give more than one way round.
- Squad retreat and surrender: wear the gate squad down from behind the rock line.
- Medics, the defibrillator and thrown healing: two medics start in the med bay.
- Exit cover and search: break contact inside a room with two doors and watch them.
- Alert phases and memory: leave through the gate after a fight and come back.

## Ships

- Ship crews (`WGCrew`) are numob mobs of the `Crew` family (`CrewBody`, `Soldier`, `Radio`, `Eva`), added by
  `WGCrewNumobSystem` in NpcCrew. Numob alone decides for them. Crew code only sets trait values, events and jobs
  (`WGCrewTest.CrewCodeLeavesCombatAndSteeringToNumob`). Their root stays `WGCrewCompound`. It takes
  numob's layers (`WGNumobWorkOpeningCompound`, `WGNumobDutyCompound`, `WGNumobHolsterCompound`) and fights only
  through `WGNumobCombatCompound`, gated by `MobMayFightPrecondition`.
  - A crewman knows only what its senses' `Known` holds: its own sight, its squad's
    memory and numob's radio. The Crew family's `Radio` trait needs a working crew headset (`WGCrewCommsSystem`).
    Crew code that names a hostile, such as a rally on a ship's tamperer, tells numob through
    `MobSensesSystem.Report`. The crew add only their marked hostiles and an attack command's target through
    `MobSenseHostilesEvent`. Their rules (`WGCrewWeaponSystem.Assess`, answering `MobJudgeHostileEvent`) drop the
    hostiles a crewman leaves alone and hold the ones it may only cover (`MobKnownHostile.Held`). Out of sight a
    crewman follows only a hostile in numob's memory. The squad's `Hunters`, set from skill, is how many go after an
    unseen hostile. The rest hold it, and numob's overwatch (`MobOverwatch`) has them cover its way in for up to
    90 s.
  - A crewman's attackers are one record: a timed grudge in `MobAggroSystem` (`Grudge`, `HasGrudge`, under
    `numob-grudge`), read through `WGCrewSystem.HasGrudge` and `StruckBy`. The crew answer `MobRetaliateEvent`, so
    upstream retaliation keeps no memory for them. Their rules read numob's senses (`Threat`, a known hostile's
    `Damage`) for who struck. An attack on a crewman, a crewman down or a tamperer raises one ship-wide alarm
    (`WGCrewSystem.AnswerAttack`), told to numob through `MobSensesSystem.Report`. The crew's alert reads
    `MobGroupContactEvent` and does not poll senses.
  - Skill is one tuning trait per level (`WGCrewSkillGreen` to `WGCrewSkillElite` in
    `Resources/Prototypes/_WG/NpcCrew/skills.yml`), added through `MobCollectTraitsEvent` for the crewman's
    effective skill. It sets `MobAim` miss chances, focus time, semi-auto interval, burst sizes and pauses.
    It also sets the `MobMorale` base, whether and how often `MobItemUse` treats
    the crewman's wounds mid-fight (veterans and elites, once a minute), `MobSquad.Hunters`, rally leading
    (`MobSquad.Rallies`, from Regular) and covering held hostiles (`MobOverwatch.Enabled`, from Regular). Spawners
    that set skill go through `WGCrewSystem.Apply` or the crew setup's mission, which call
    `NumobSystem.ReapplyTraits`. `MobInventory.Bottomless`, for a crewman whose ammunition never runs out, is set as
    the traits go on. `MobDifficulty` scales the result like any mob's.
  - `CrewBody` zeroes morale's regroup and flee and the squad's retreat and rout waves. The squad retreats by rally
    (`retreatMode: Rally`). A crew losing a boarding fight musters at the rally point `WGCrewMusterSystem` picks,
    holds and pushes together. A ship's surrender is a stand-down command (`WGShipSurrenderSystem`). Crew take
    cover when suppressed and leave fire and bad air (`MobHazard`). Out of a fight they stop short of a tile that
    would hurt them.
  - Drawing and holstering (`MobInventory.DrawSlots` on `CrewBody`, `MobDrawWeaponOperator`,
    `MobHolsterWeaponOperator`), reloads (`MobReloadOperator`, magazines in slots and webbing included) and rearming
    (`WGNumobRearmCompound`) are numob's. A dry drawn gun goes back to its slot and the next weapon comes out. A
    crewman with no weapon in hand or slot picks up a gun, else a melee weapon. The crew only say "engage" and
    "empty". Semi-automatic fire keeps a person's pace (`MobAim.SemiAutoInterval`).
  - Out of a fight a hurt crewman treats itself (`MobItemUse.TreatsCalm`). Unless it is the pilot or a gunner, it
    also treats an ally down or hurt nearby (`WGNumobAidCompound` behind `WGCrewDutyPrecondition`). In bad air it
    goes on internals (`MobEva`). Void kits, low tanks and canister refills answer `MobEvaCheckEvent` in
    `WGCrewEvaSystem`. A guard's round comes through `MobPatrolPointsEvent`. A crew with work stays awake through
    `NPCStayAwakeEvent`.
  - Their allies (`MobAllyCheckEvent`) are those the crew's weapons spare (`WGCrewFriendlyFireSystem.IsCrewAlly`).
    They hold fire for an authorized visitor and shoot a hostile one whatever its faction. Kit and jobs stay the
    crew's.
  - Engagement is `MobRules.Engagement`, read and written through `WGCrewSystem.GetEngagement`/`SetEngagement`. A
    crewman's post is mirrored into `MobLeash.Home`, so it walks back with `MobPickHomeOperator` (`offGrid: true`),
    leg by leg through docking ports like every point a `MobPointOperator` picks.
  - Crew who never fight and civilian clerks share `WGShelter` and `MobCowerOperator`. The ship module raises the
    alarm through `WGCrewSystem.Panic` and adds the `WGCrewShelter` trait (its shelter barks). The assigned post does
    not change.
- A crewman whose rule is to fight only its attackers, such as the pilot or a gunner, does not check alerts and
  joins no search (`MobCrewHuntsPrecondition`). It stays on its post.
- Crews differ by faction and by ship through traits. A crew profile's `traits` go on every crewman of it and an
  encounter ship's `traits` on that ship's crew, collected by NpcCrew through `MobCollectTraitsEvent` before the
  skill trait: `WGReaverCrew` (ReaverCampaign), `WGAdsAutomaton` (AdsIncursion), and the ship doctrines and tempers of
  ShipTactics (`WGShipDoctrine*`, `WGShipTemper*` in `ShipTactics/numob.yml`). A doctrine says how the crew's ship
  fights beside others: which plays its pack flies, when it runs in, falls back or rams, what its guns aim for and
  which side it shows, and with `WGShipDoctrineBastion` how a gun platform stands in the line of fire for the hull
  it defends. `WGShipTacticsSystem` reads it from the pilot and writes each choice to the pilot's decision
  log. The flying itself stays the pilot's crew-owned job.
- `MobEvaGear` (trait `Eva`, on Marines and the Crew family) - the mob fetches and wears the pressure gear on its
  ship or its leash home grid: suit, helmet, mask, tank, magboots, jetpack. It uses what it wears, carries or finds
  in storage there. A mob with none stays in good air. Its internals are `MobEva`'s. A crewman in a void kit is
  sealed, so bad air sends it for nothing. It still fetches magboots or a jetpack when its hostile is off-grid.
  A body bad air can't hurt (`MobEvaSystem.HurtByBadAir`), such as any `MobHumanoidHostileBase`, never fetches a
  suit, helmet, mask, tank or jetpack.
  - It dresses when the air on its tile or the next tile of its path is bad (`dressOnBadAir`), or when its hostile
    is off any grid or on a grid it cannot walk to (`dressOnHostileAway`) and within `awayRange` tiles (40 on Eva, 0
    for any distance). The second reason also works in a fight, before the mob would hide from a hostile it cannot
    reach.
  - Pieces in `keeps` (magboots on Eva) are fetched whenever one is free, with no danger and no suit needed, and are
    never put back. Magboots are on wherever there is no gravity, deck or open space.
  - A tank goes in suit storage, and a rifle worn there moves to the hand (`toHand`). With `returnGear`, gear taken
    from storage goes back after `returnDelay` (60 s) of safety, unless that storage stands in bad air.
  - A mob in a suit and helmet that breathes from a tank, or carries a charged one, is sealed. Low pressure is no
    hazard to it, so it paths, takes cover and fights in a vented room. When its tanks run out it is no longer
    sealed and leaves the bad air.
  - A mob in bad air puts its suit helmet up and fetches its gear before anything else, in a fight too.
  - The jetpack goes on in open space while a move is in progress or the mob drifts faster than `jetDriftSpeed`
    (0.5). It then brakes down to `jetStopSpeed` (0.1) or until a push has turned the drift round. A flight has
    arrived once the mob is in range and slower than `arriveSpeed` (1), so a mob that comes in fast brakes and turns
    back. On a deck with gravity or with magboots on the jetpack stays off. On a deck without either the mob flies,
    and tables, railings and machines stop it as they stop a walking mob. A downed or dead mob's jetpack is switched
    off. A surrendered mob in open space flies back to its home grid.
  - `fliesStraight` (true) - off any grid the mob's moves go straight at their target (`MobSpaceMoveSystem`). With
    a jetpack it flies, fights and uses what it carries in open space, and brakes when recoil pushes it.
- A crewman who turns zombie stops being crew. `WGCrewSystem` removes every NpcCrew component before numob picks
  its family, so it becomes a Zombie, or a plain upstream zombie when numob doesn't run that family.
- Every system that makes a mob hostile to someone claims it in `MobAggroSystem` under its own key (`numob-alert`,
  `numob-wary`, `numob-command`, `numob-grudge`, `crew-security`, `crew-breaking`, `npc-intent`, `judgeline`),
  with an optional expiry. Hostility lasts while any claim does. Hostility from before the first claim is never
  removed. Hostility something else drops while a claim lasts is restored the same tick.
- A mob stores where it saw, heard or lost a hostile relative to the grid under that point, or to the map off a grid
  (`NumobSystem.Anchor`, read back with `NumobSystem.ToMap`). The point moves, turns and jumps with that ship, a
  docked partner included, whether the mob is awake or not. Remembered directions (the lost hostile's heading and
  velocity, a search's heading) use the same grid's frame. A point whose grid was deleted, or that ends on another
  map than the mob, reads as nullspace and is forgotten.
- Gunfire is heard only from a shooter with a body, so ship cannons and turrets alert nobody.
- A mob with no grid under it cannot path unless it flies. A mob with `MobLeash` counts every tile of another ship
  as outside its leash.

## Commanding mobs

A director, an event or an admin tool commands a mob through `MobCommandSystem`, the one channel from outside. Any
HTN mob whose root task has the command branches takes commands, numob or not. Squad orders (`MobSquadSystem`) are
separate.

- `Command(mob, MobCommand)` takes one of `MobCommand.MoveTo`, `Retreat`, `Hold`, `Follow`, `Attack` or `StandDown`.
  `CommandAll` takes a group. A command replaces the previous one, and the mob drops its plan on the next update.
  Repeating an order from the same issuer refreshes its duration and priority. A different issuer goes through the
  priority check, even for an identical order. A command needs a living mob, an HTN root with command branches
  (`TakesCommands`) and a valid target or destination. Losing any of these ends it. A mob a player has taken (an
  actor or a mind) refuses commands, and one taken mid-command drops it. While an attack command lasts, the mob's
  acting morale and wariness read steady and calm (`MobMoraleSystem.GetActingState`), so it neither flees nor
  regroups. Only surrender holds.
- `fight` says whether the mob fights on the way (a retreat doesn't). `duration` ends the command after that long.
  `issuer` names who gave it, so `Clear(mob, issuer)` clears only that issuer's command.
- A move or retreat ends once the mob arrives, and the point becomes its leash home. A hold makes its
  point home once the mob gets there and goes on, so a hard leash doesn't blind it to hostiles round the point. A
  move, retreat or hold fails when its point on the mob's grid has had no path for 3 s, or when the mob has not come
  0.5 m closer in 15 s outside a fight (`StallTime`). The second test catches a point on another map or grid that no
  path test can judge. A point on a grid docked to the mob's is walked leg by leg through the docking ports
  (`MobNavigationSystem.Waypoint`), each leg pathed on one grid. Follow ends when the target is gone, or dies if it
  is a mob. An attack makes the target known and claims it hostile
  (`MobAggroSystem`, `numob-command`) until it is down, then releases the claim. A target that hit the mob keeps an
  alert claim as long as any attacker's would. Stand down releases the mob's alert aggro and holds its fight.
- `priority` (`MobCommand.Director` 0, `Encounter` 10, `Surrender` 100). A running command refuses another issuer's
  of lower priority, and `Command` returns false. Another issuer's of higher priority suspends the running one
  (`MobCommandComponent.Suspended`). It resumes when the higher one ends, unless its time ran out or its point or
  target went away. An equal one, or any from the same issuer, replaces it. `Clear(mob, issuer)` also drops that
  issuer's suspended commands. Ship surrender stands crews down at `Surrender`. JudgeLine sends its guards at
  `Encounter`, and a player's order (below) is at `Encounter` too.
- `MobCommandEndedEvent` is raised on the mob with the kind, issuer and reason (`Done`, `Expired`, `Replaced`,
  `Cleared` or `Failed`), also for a suspended command that is dropped.
- Movement orders wake sleeping NPCs and keep them awake while travelling. A guard at its post may sleep. Cross-grid
  movement and reachability share one dock search. It examines up to eight grids and picks the first crossing on a
  shortest connected route.

A root reads commands with `MobCommandPrecondition` (`kinds`, and optionally `fight` and `atGoal`). It walks with
`WGNumobCommandMoveCompound` (`MobPickCommandPointOperator`, then `MoveToOperator`) or stays with
`WGNumobCommandStayCompound`. Put a stand down, and a move or retreat with `fight: false`, above the fight. Gate the
fight with `MobCommandPrecondition` `fight: true`, so a move that can't plan doesn't fall through to it. Put the
other moves and holds below the fight, so the mob fights on the way. `WGNumobStandDownCompound` and
`WGNumobMoveNoFightCompound` (both in `WGNumobOpeningCompound`) and `WGNumobCommandGoalCompound` (in
`WGNumobDutyCompound`, which `WGNumobClosingCompound` runs) hold these branches, so every root that uses them takes
commands. `TakesCommands` searches the root task's subtrees, once per root, for a `MobCommandPrecondition` that names
`kinds`. A root without one refuses commands. A stock tree takes commands by listing these subtrees, as the cavern
people's trees in `Resources/Prototypes/_WG/CavernEncounters/htn.yml` do.

A root whose work goes on through a stand down opens with `WGNumobWorkOpeningCompound` (hazards and a move without a
fight, no stand down), as the crew's `WGCrewCompound` does. Every branch that fights or readies for a fight (taking
someone alive, rearming, the fight, the rally and the overwatch) is gated with `MobCommandPrecondition` `fight: true`
and no `kinds`. That is met unless a command holds the fight, so a stood-down crewman keeps working. Its fight branch
also takes an attack command, which `MobMayFightPrecondition` lets through whatever the crewman's rules say.

**Players' orders.** `MobOrdersSystem` puts four orders in a numob mob's verb menu for a player it answers to:
follow me, hold here, stand down, and carry on, which lifts the order so a director's suspended order resumes. They
are commands under the issuer `numob-order`. A module decides who a mob answers to through the broadcast
`MobOrderAuthorityEvent`. By default nobody. A ship crew answers to its Boss (`WGShipCommandSystem.OnOrderAuthority`).

Who commands mobs:

- Ship surrender (`WGShipSurrenderSystem`, NpcDialogue) stands down the ship's crew and every numob mob aboard that
  is friendly to them, as `surrender <grid>`. It clears the order when the ship takes its surrender back.
- A JudgeLine responder (`WGJudgeLineSystem`) sends each guard it posts after the nearest threat, as `judgeline`,
  and clears the order when the guards stand down.
- `WGNpcIntentSystem` walks an NPC to its victim and away after a hold-up or theft with a move that doesn't fight,
  as `npc-intent`, for the phase's time. It clears the order when the engagement resets. An NPC whose brain runs the
  intent tree (`holds: true`), such as a cavern raider, walks through that tree. One whose tree takes no commands
  stays put.
- A rescued cavern surveyor follows whoever leads it (`Follow`, as `cavern-surveyor`). A freed trapped miner walks
  out (`MoveTo` without a fight, as `trapped-miner`). Their systems clear their state when the command ends.

Not commands:

- A crewman's post (`WGCrewComponent.Post`) is its standing assignment. It says which ship is the crewman's to hold,
  which decides whom it fights, and where it works its duty. `WGCrewSystem.SetPost` is its only writer after
  spawning (encounter directors, JudgeLine, the ship roster) and applies it to the blackboard. A guard's patrol leg
  only moves where it walks (`SetPatrolPoint`). A command may send a crewman elsewhere for a while. The post is where
  it goes back to.
- Remade (`WGRemadeDirectorSystem`) doesn't run numob and its trees have no command branches, so its mobs can't take
  commands. Their modes stay their own jobs and keys.

## Building a root task

A root task is an `htnCompound`: branches in priority order, each with preconditions and tasks. A task is a subtree
(`!type:HTNCompoundTask`) or one operator. Subtrees, operators and preconditions are under
`Content.Server/_WG/Numob/HTN` and in `numob.yml`.

Each numob node names the components it needs with `[NumobRequires(typeof(...))]`, or with `INumobRequirements` when
the answer depends on its fields (an inverted precondition often needs nothing). Operators derive from `MobOperator`,
which refuses to plan when the mob lacks one. `NumobTreeTest` fails a node that does neither.

Nodes for any mob:

- `MobChancePrecondition` - met with `chance` (0 to 1), rolled at each check.
- The upstream `KeyBoolEqualsPrecondition`, `KeyFloatGreaterPrecondition` and `KeyFloatLessPrecondition` compare
  blackboard values. Don't use `KeyFloatEqualsPrecondition`, which compares the value with itself.

Errand nodes, under `HTN/PrimitiveTasks/Operators/Errands`, are for work that is not a fight: fetch a thing, carry
it somewhere, use it. Any NPC may use them, ship crews included. An errand is a compound whose branches are its
phases, each gated by what the mob holds (`MobHoldingPrecondition`). A mob interrupted halfway picks up from what it
holds, not from a remembered step.

- `MobFindEntityOperator` - the nearest entity matching `whitelist` and not `blacklist`, `Loose` or `Anchored`,
  within `range`, stored under `key` with its coordinates under `coordinatesKey`. `nearKey` measures from another
  stored point. `claim` keeps other mobs off it while the plan runs. `reject` makes the mob leave a thing alone for
  that long when a plan step fails and the thing is still loose. A plan cut off by a better one, such as a fight or
  a command, rejects nothing. HTN marks a failed plan with `NumobBlackboard.PlanFailed` (key `WGPlanFailed`) while it
  shuts down.
- `MobFindSeatOperator` - a free chair. `MobFindVendorOperator` - a powered vending machine selling a snack or a
  drink, and which item to buy. `MobFindItemOperator` with `sources: Held` and `checkUse: false` - what the mob holds
  that matches `whitelist`.
- `MobClaimOperator` - claims what an earlier step picked under `key` (such as a `UtilityOperator` pick) until the
  plan ends.
- `MobTakeItemOperator` with `unstow: false`, `setActive: false` and `rejectAll` (seconds every mob leaves a thing it
  couldn't take) picks a thing up. `MobUseOnOperator` uses the held thing on the target, such as rubbish on a bin.
  Also `MobVendOperator`, `MobSitOperator` and `MobConsumeOperator` (eat or drink the held thing).
- `MobWaitOperator` - stays put `min` to `max`, or for the seconds under `minKey` and `maxKey` (such as
  `MinimumIdleTime` and `MaximumIdleTime`). In cover, `breakOnClearShot` ends the wait early when the mob has a
  loaded gun and a visible target with a clear line of sight. The usual ally checks apply.
- Put the upstream `MoveToOperator` between a find and an act, with `removeKeyOnFinish: false` when a later step
  reads the same coordinates.

A find with nothing to find fails to plan, so its branch is skipped, and it does not look again for `retry` seconds.
Each find node is throttled separately. Any `MobOperator` can hold itself back the same way with `HoldRetry`, per mob
and node (`MobPickBoltOperator` shares one key across every bolt). In `PlanShutdown`, `PlanFailed` tells a failed
plan from an interrupted one.

`MobErrandSystem` is the one claim store. It keeps claims on things and grid tiles, rejects (for every mob or for
one), retry holds and item search holds. Cover points and guards' patrol points claim their tile (`TryClaimTile`
refuses a tile another mob holds). Seats, work posts, medics' patients, a cook's appliance and ingredients, carried
cargo and pest hunts claim their thing. A claim has a purpose (`MobClaimPurpose`: Treatment, Sitting, Workplace,
Cooking, Transport, Occupancy, Hunt), a priority and the assignment revision it was made for. A higher-priority
claim takes the thing over and raises `MobClaimBumpedEvent` on the previous holder, as a pilot walking to its seat
bumps a crewman on a break. An old plan can release only the claim of its own revision. Claims of a mob that dies,
goes down or is taken by a player stop counting. The editor draws a data field that names a blackboard key as read
or set from its name. Mark it `[NumobKey(writes)]` where the name misleads.

A module's utility consideration derives from `MobUtilityConsideration` and scores itself (`GetScore`), so it needs
no case in `NPCUtilitySystem`. Examples: the crew's `WGTargetOnHomeGridCon` and numob's `MobTargetUnclaimedCon`.

**Layers.** Every root is built from the shared layers listed at the top of `numob.yml`, with the family's branches
between them and no layer copied: `WGNumobOpeningCompound` (or `WGNumobWorkOpeningCompound`), survival, combat,
`WGNumobDutyCompound` (a command's move or hold, a squad's rally, overwatch), the family's work,
`WGNumobHolsterCompound`, `WGNumobJobCompound` and `WGNumobQuietCompound`. `WGNumobHolsterCompound` puts a drawn
weapon back once the mob has no hostile or threat and has lost or let go of none in the last 15 s. It sits below
anything that draws on purpose, so no work branch starts by holstering.
`WGNumobClosingCompound` runs ally aid, mercy and the last four for a root with no work of its own. A layer added to
a shared compound reaches every root that lists it.

**When to fight.** A mob with `MobRules` fights only when `MobMayFightPrecondition` allows. An attack command always
allows it. Otherwise a module answers the broadcast `MobMayFightEvent`, else `MobRules.Engagement` decides:
`OnSight`, `WhenAttacked` (only while it remembers being hurt) or `Never`. A module that forgives an attacker before
upstream retaliation remembers it answers `MobForgiveAttackerEvent`. The crew answer both in
`WGCrewEngagementSystem`.

**Jobs.** A job kept by its own system (a chef's dish, a medic's patient, a trader's meal, a Remade's order, a
worker's rounds, numob's `MobEva` walk to air) implements `IMobJob`: a name, a category (`Emergency`, `Duty`,
`Needs`, `Routine`), its stages, the stage a mob is at, where that stage is done and an assignment `Revision`.
`MobJobSystem` finds every system that implements it. `Stage` and `Goal` only read, because they run while HTN plans,
also for plans that are thrown away. A job commits in `GoalStarted`, `Act` and its own update. One branch serves
every stage that is walked to: `MobJobPrecondition` (`job`, or `jobs` and `categories` as a filter, and `stages`),
then `MobPickJobGoalOperator` (`targetKey`, and `rangeKey`, filled with the job's range or `defaultRangeKey`), a
`MoveToOperator`, then `MobJobStepOperator` (optional `interval`). It calls the job's `Act` for the stage the plan
was made for. A walk or step whose job revision changed under it fails and skips `GoalEnded`, so a medic sent from
one patient to another never acts on the first. `MobJobFilterOperator` sets a filter the later job nodes read, so a
root lists one shared job compound behind a filter, not a copy per job. `WGNumobJobCompound` runs the mob's jobs one
category at a time, highest priority first within each. When the plan ends, `GoalEnded` hears whether it finished,
failed or was interrupted by a better plan. `MobJobTest` fails a tree that names a job or stage no system has. With
`checkPath` (default true) an unreachable goal lets the planner try the next job in the category. The accepted plan
calls `GoalUnreachable` and waits `retry` (2 s) if the assignment, stage and goal still match. Put
`pathfindInPlanning: false` on the next `MoveToOperator` to reuse the path. A stage done in place must implement
`CanActInPlace`. Call `MobJobSystem.Invalidate` when an assignment changes.

`expectedJobs` on a family lists the job names its root must reach. The startup validator follows category, job and
stage filters. Use one terminal compound per branch. The planner appends a subtree's children behind any remaining
tasks, so put primitive setup before the subtree. The editor flags sequences that break this order.

Recovery is shared. `MobJobSystem.Unreachable` and `Avoids` keep a per-worker cooldown on a target it couldn't reach
(short when blocked, longer with no path), so the job moves on to its next candidate. `Stalled` watches progress
toward a goal for every job. `MobJobSystem.Unsettled` says whether a mob is too frightened to work.

**Priorities.** The order of modes is the comment at the top of `numob.yml`. Crew put urgent air before a grab or
fight, then duty orders, patients, refills, kit and assigned work, then stations, breaks and routine. Within a
category the highest priority job wins. `safePursuit` on `MobSenses` keeps a humanoid out of bad air and blast zones
while chasing. `MobItemUse.combatTreatment` (0.35) and `safeTreatment` (0.2) are the hurt fractions it treats at.
`MobGrenade` may override the operator's `minUnseen` and `groupCooldown`. Crew `Struck` timestamps stay as evidence
for AdsIncursion, rewards and bartender orders when an attacker is forgiven.

**Civilian workers.** Spawn `WGMobCivilian` and an anchored `WGCivilianDesk` on the same grid, and inspect the worker
with `numob <uid>`. No map spawns them. Add chairs, bins and stocked food and drink vendors to exercise the needs tree
in `civilians.yml`.

- `MobCapabilities.skills` is the one skill list (skill name to level). Work posts and crew job eligibility read it.
  Crew roles grant theirs in `roles.yml` (Maintenance, Repair, Cooking, Medicine...), so a worker can cover for a
  missing specialist. A crewman's combat skill tier is separate (`WGCrewSkills`).
- `MobWorker` sets the shift (five minutes, plus up to a minute of `shiftJitter` so workers spawned together don't
  break at once) and the 45-second break. The work board is the one break scheduler, crew included. A module vetoes
  a break through `MobBreakAttemptEvent`, as the crew do during work or a fight. The break runs the shared
  `WGNumobNeedsCompound` (bin rubbish, drink, eat, finish what is in hand, sit).
- Add `MobWorkPost` to an anchored object. `skill` restricts who can work there. Workers take higher-priority posts
  first, then the closest free post. The shared claim keeps two workers off one post.
- The `Rounds` job walks to the post and stays for `duration` (eight seconds). Completion raises
  `MobWorkCompletedEvent` on the post. `MobWorkOutput` makes something there (a desk files paper). The next visit is
  due after `interval` (two minutes).
- Commands, breaks and interrupted plans release the post. An unreachable post is released at once and set aside for
  that worker, and the board assigns the next one.
- Crew maintenance runs up to three jobs per crew at once, each with its own worker and target.

**Places, offers and taming.** `MobPlacesSystem` keeps, per grid, the places mobs know by kind (`mobPlaceKind` in
`mob_places.yml`: seats, vending machines, bins, air supplies, and marked-only armories, medical stores and
ammunition). A place is an anchored entity that passes the kind's whitelist (loose ones too for a `loose` kind, such
as air supplies), or any entity marked with `MobPlace`. `MobFindPlaceOperator` (`kind`, `range`, `key`,
`coordinatesKey`) picks the nearest free one and claims it while the plan runs. A player who uses a held item on a
numob mob offers it. Modules answer the broadcast `MobOfferEvent` (payment, a hire, food). Numob answers it for a mob
with `MobTame`, which eats food it likes from the hand and spares the feeder for `spare` (5 minutes) unless the
feeder hurts it.

The operators that pick a point to move to are one class each, under `HTN/PrimitiveTasks/Operators/Points`:
`MobPickCoverOperator`, `MobPickFlankOperator`, `MobPickBoltOperator` and the rest. `MobPickHomeOperator` walks home
inside the leash, or with `returning` to go dormant. One `MobFaceOperator` picks the angle to face. Its `what` is the
`Alert`, the `Wary` threat, the last seen hostile (`Guard`), a `Glance`, the danger it fled (`Safe`) or the
`SearchOrigin`. Their scoring is in `MobTacticsSystem`. A pick that finds no way changes nothing. The branch after
it, `MobGiveUpOperator` (`what`: `Retreat`, `Return`, `Lurk` or `Shadow`), plans only while the mob is still fleeing,
heading home, lurking or shadowing, and gives that up as it starts.

## The behaviour editor

`python Tools/_WG/Numob/editor/serve.py` opens a local page that edits the root tasks, the subtrees and each family's
`root`, and every other Wolfgate module's HTN trees. Any file under `Resources/Prototypes/_WG` that holds an
`htnCompound` is listed under its module's name (`NpcCrew/htn.yml`), with compounds nothing else runs marked `root`.
Its schema covers every HTN operator and precondition, so crew nodes get cards and inspectors too.

- A compound draws as a tree read left to right: the selector, its branches top to bottom in the order they are
  tried, each with its guard conditions, then the branch's steps. A subtree step opens in place. **Open all
  subtrees**, zoom and folding are there for large roots.
- **Check against family** shrinks the branches that family can never run to one line naming the missing component.
  Opened, they show the traits that give it. **Hide what <family> never runs** leaves them out.
- Cards word each node as a sentence ("if health below 35%", "Move to Target within MeleeRange"), from the templates
  in `Tools/_WG/Numob/editor/labels.js`, and name each branch after the subtree or last action it runs. A new node
  shows its type name until it gets a wording there. The problems list flags a wording that names a field the node
  no longer has.
- Cards list only fields set away from their defaults. Blackboard keys show as coloured chips, filled where a node
  sets the key and outlined where it reads it. Pointing at one lights up every use of the key in view, and its
  tooltip lists the compounds that set it.
- Clicking a card opens it in the inspector on the right, with typed inputs and the summary from the node's C# doc
  comment. `serve.py` supplies missing or inaccurate upstream summaries. Drag cards to reorder them, or drag a
  condition onto a branch or step to make it guard that. Delete, Alt+Up/Down, Ctrl+D, Ctrl+Z and Ctrl+S work on the
  selected card. Editing a subtree warns when other compounds use it.
- A family's page sets its root, or makes a new one from the default root's branches it can run.
- The problems list shows unknown nodes and fields, missing required fields, subtrees that don't exist, family roots
  with branches the family can't run, and keys a node reads that nothing sets.
- **Save** rewrites only the prototypes that changed and keeps every other line, comments included. Comments inside
  a changed prototype are lost.
- **Upload YAML** downloads the changes for `loadprototype` on a running dev server. Every HTN mob replans at once,
  and the live mobs of a family whose root changed move onto it.

The page reads `Tools/_WG/Numob/numob_nodes.json`, built from the C# nodes by `NumobSchemaTest`. That test fails when
a node or field changes until the file is regenerated: set `WG_NUMOB_SCHEMA=write` and run
`Tools/_WG/Testing/test.ps1 -Test NumobSchemaTest`. `serve.py --check` re-emits every tree the editor opens and
reports any that would change. `node Tools/_WG/Numob/editor/validate.mjs` runs the problems list without a browser
and fails on any problem. CI runs it in `wg-modules.yml`.

## Rules for changing the root task

Change the root only when the existing components cannot express a behaviour.

- Numob compares branch choices at the first difference. A running plan at [2, 5] outranks [4, 0] because branch 2
  wins at the root. A plan at [2, 3] can interrupt it. A lower-priority idle plan cannot. An operator that needs a
  target must stop when that target becomes invalid.
- A precondition must not change anything. It runs many times a second, for plans that are thrown away. An
  operator's `Plan` only picks. Claims, reservations and other changes go in its `Startup`. The one exception is a
  memo only the same node reads, such as `HoldRetry` after a search that found nothing, so the next replans don't
  search again.
- A new plan replaces a running one only when its branch is higher up. A running plan finishes even after its
  precondition turns false.
- Idle is the last branch and has no precondition. The opening (hazards and commands that forbid the fight) is at
  the top, then the dormant, morale and wary branches.
- `MoveToOperator` with `shutdownState: PlanFinished` finishes at once, so it is never the last task of a plan.
- A `MoveTo` after a cover pick (`MobPickCoverOperator`, `MobPickFlankOperator` and the others) uses
  `rangeKey: MovementRangeClose`, or the mob stops short of its tile.
- A melee swing's `TargetInRangePrecondition` uses `rangeKey: MobMeleeSwingRange`, a little past `MeleeRange`. The
  check is strict, so with `MeleeRange` a mob whose walk stopped at exactly that range, as on the next tile centre,
  would never swing. The walk keeps `MeleeRange`, or a big target such as a vehicle has no spot near enough.
- Tunable numbers go on a component as data fields, never in code.
- Numob is the one brain of the mobs it runs. No other module writes their combat components, aggro or steering.
  Modules configure numob through traits, events, commands and jobs. `NumobSingleBrainTest` scans
  `Content.Server/_WG` for those writes and fails any outside numob that isn't on its allow-list with a reason. The
  list: squatters and strangers run their own scripted brains, vehicle boarding and cowardice steer only with the HTN
  off, sentries are turrets, and Remade keep their own director and trees. The ship-scale gunner and pilot brains
  stay crew-owned jobs.

## Cost

Run `NumobLoadProfileTest` explicitly to measure AI time. The combat cases fail if no sampled mob has a hostile
during the measurement. Each run samples 300 ticks at 30 ticks per second after a 150-tick warmup.

Two local DebugOpt runs on 2026-12-12 gave the ranges below, for the Numob and NPC systems only. Newer runs are in
the [four workload comparison](PR_CHECKLIST.md#local-performance-evidence-2026-12-12).

| Scenario | Awake | AI per tick | Whole tick |
|---|---|---|---|
| 100 idle mobs | 100% | 2.62 to 3.68 ms | 5.90 to 8.27 ms |
| 100 mobs in combat | 91 to 93% | 4.72 to 6.95 ms | 10.96 to 12.72 ms |
| 6 crew and 6 boarders on a moving ship | 100% | 1.13 to 1.23 ms | 3.29 to 4.17 ms |

The target is 2 ms of AI time per tick for 100 awake mobs. Both 100-mob cases miss it. `NPCSystem` and
`MobSensesSystem` cost the most in combat. Pathfinding led the idle case. These are local measurements. Compare runs
on the same machine and check the awake and contact counts.

## Todo

- Explore small idle movements between walks and herds that turn together.
- Prototype humanoid mobs that fight in space with an EVA suit or hardsuit, a jetpack and an air tank.
- Family relationships exist (`hostileTo`, `alliedWith`, `spares`) but only the grazing animals use them, and nobody has
  played with them yet. Whether they should replace faction relations for numob mobs is still open.
- Explore a director system that manages a grid or area. It should only cover the places, mobs and groups where it
  makes sense: two groups of mobs on two different grids don't need to be balanced against each other.
- Use more known places: civilians find bins and the EVA job finds air supplies through `MobPlacesSystem`, but no
  family's tree goes to an armory, medical store or ammunition when it needs one yet.
- Explore how territorial mobs could spare players who disengage after a warning.
- Consider hive adaptation: hive bodies grow resistant to the damage type the hive takes most, until the player
  switches weapons.
- Consider barks for animal mobs, such as screams or roars when they have the sounds. Maybe emotes for humanoids
  too, or at least a framework that lets devs add emotes and species sounds as barks.
- Consider changing barks in vacuum: the Speech module turns them into whispers that carry about 2 tiles, so a fight
  in a vented area is silent. Radios are not part of this yet.
- Animals on vgroids overheat in vacuum: their bodies reach 329-334 K against a 325 K limit, and they take Heat
  damage until they die. This comes from Wolfgate's temperature system, not numob.
- Research gaps marked todo: ambushes across a line, props, idle fidgets, flocking, a
  cap on live mobs, finding bodies, opening doors on patrol, covering exits and hit-rate rules.
- Syndicate mobs leave their loadout tool on the floor at spawn. The loadout hand pickup fails without numob too.
- Not tested yet: boarding a moving ship, cannon fire, and the overlay as a non-admin.
- Intelligent animal behaviour, such as Xenos: smarter than a normal animal.
- Explore splitting the existing traits into smaller ones for more customisation, or combining ones that are always
  taken together.
- More answers to `MobOfferEvent` beyond taming, such as paying a mercenary off.
- Consider more complex movement and dodging in melee. Zombies may need their own, for example dumb melee against
  smart melee.
