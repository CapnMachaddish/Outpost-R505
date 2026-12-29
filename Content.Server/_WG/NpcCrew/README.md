# NpcCrew

NPC crews for ships: staff pick a ship and a roster, and the crew flies, guns, guards and treats people by its orders.

Crew Setup has a four-step creation flow (ship, roster, rules, review) and an active-crew sidebar. Ship, vessel and
equipment lists are searchable; post coordinates and equipment overrides expand per member. Selecting a live crew
opens its mission queue, settings and separate admin tools. Add-to-end preserves progress; explicitly editing a
draft enables reorder/remove/replace. Each crew keeps its draft across selection and automatic refresh. Refreshes
preserve dropdown buttons, filters and unfinished clicks; polling runs on display frames rather than prediction
replays. Security settings can be changed without replacing the queue;
unauthorized boarding and docking independently support Ignore, Warn and Hostile. Authorization uses company
membership where available, otherwise a shared NPC faction, unless the system commanding the crew's home grid
answers `WGCrewAuthorizeEvent` first (ShipCommand does, by the visitor's standing and zone, and may set the
response per visitor). Likewise `WGCrewForgiveEvent` on the home grid lets the ship forgive whoever hurts, shoves or
robs a crewman (ShipCommand forgives the Boss): the deed is then neither remembered, answered nor reported, upstream
`NPCRetaliationSystem.TryRetaliate` included. A crew's ordered docking destination is authorized
for that approach. Incoming ships do not cause the stationary crew to announce that it is docking. Radio officers
announce their own approach and completed docking, and warn unauthorized arrivals.

`WGCrewSparedSystem` marks player vessels a crew takes for its own side: a hull showing the crew's faction on its IFF,
or, running dark or under another flag, one with a living, uncuffed player of that faction aboard. They are never
warned, hunted or zoned, and their fire is answered only past `OwnFactionStrayHits` (40) hits in 30 s.

A profile can name datasets its crews' first and last names come from (`firstNames`, `lastNames`) and components every
crewman gets (`components`), so a faction's people sound like one: Union crews carry Russian names and a Russian accent,
Federation and Dynasty crews their own names, pirates nicknames and a pirate's drawl. Each navy's loadouts wear its own
headset, with the faction channel's key, and its own service ID cards (TSFMC, PDV and USSP ranks; pirate and mercenary
cards for those crews); every crew card carries the crewman's name and role title.
A profile can give its roles titles of its own (`titles`, by role: the ADS calls its pilot a Helm Unit, not a First
Officer), used on the crewman's name and card in place of the role's. A profile can also swap hull parts out (`hullSwaps`): the encounter system applies them to a ship's grid before anything
goes aboard, so pirates never fly durasteel (any durasteel plating becomes plain plastitanium in place,
anchored and turned as it was). Every profile that kits its crew as pirates (the Reavers, corsairs and fugitives) must
swap all of it; `PirateProfilesNeverFlyDurasteel` checks this.

An engineer (`WGCrewEngineer`) is posted beside the plant on every encounter ship whose roles allow one. The ship
arrives commissioned (generators full and lit, antimatter engine jarred and injecting, fission reactor fuelled with
cerenkite rods in the slots its prefab leaves for them, its coolant loop charged with nitrogen once its pipes appear
and its control rods half out, batteries charged) with fuel for the trip stowed in a `WGCrewFuelStores` crate in the
hold: stacks, jars, and a full change of fuel rods. On a ship with an engineer, from then on nothing tops the plant
up but him: a generator under
ten units of fuel, a reactor jar under 200 or a spent fuel rod sends him to the crate for a stack, a jar or a rod,
which he feeds in by hand (the spent rod comes out onto the deck), and a plant with fuel in it that is off he switches
on. From his post he also trims the fission reactor's control rods to its casing temperature, in when it runs hot
and out when it runs cold, and all the way in when the fuel is spent, the loop dry or the casing overheating; and
every second he trims the turbine's stator load onto its best speed (up while it runs fast, in big steps while it
overspeeds, down while it runs slow, halved when it stalls), its flow rate set at commissioning to the textbook
100 L/s per gas channel plus 200. No
stores, or no living engineer, and the ship goes dark; a ship stranded for fuel gets neither. A fighter whose roles
leave no room for an engineer tops its own generators up whenever they run low, as long as any of its crew live.
A persistent ship (a Reaver hub) is stocked to its prototype's `fuelStores` jars and stacks a generator (12 for the
hubs: about eight hours of an AME at 0.6 units a second), and every five minutes `RestockFuel` tops its crate back up to
two while its engineer lives. With no living engineer left it is refuelled like a fighter.
Crewmen carry no radiation receiver, so standing by a reactor costs them nothing.

Posts keep to breathable deck where a hull has any. A shuttle console or gunnery console with no air beside it (an open
cockpit), or a hull with no air at all, is manned from open deck instead, and a crewman whose post has no safe air is
spawned in a void kit (`WGCrewVoidKit`): his profile's `voidKit` (by loadout in `voidKits`), else
`WGCrewVoidKitGear`. Each is a pressure suit with its helmet built in, a mask, and a tank that is topped up for as long
as he wears it. What he wears that already does a slot's job stays, and a hat goes under the suit's helmet where the
suit allows. Crew with `WGCrewSuitUp` (the pirate profile) or a profile `voidKit` get the kit when they first stand on
a tile with bad air, or when work needs EVA and they aren't ready, and the pirate profile is also immune to
pressure and breathing. Numob's `MobEvaSystem.IsImmune` treats such crew as always ready for EVA: they never shout
"air", drop a job over an empty tank, or sleep-wake for bad air. Going on and off internals is numob's (`MobEva` on
`CrewBody`); void kits, low tanks and canister refills are `WGCrewEvaSystem`'s, on numob's `MobEvaCheckEvent`.

An attacking ship presents its guns. Every 30 s `WGPilotDutySystem.GunBearings` counts, for 16 bearings round the
hull, the guns with a clear line of fire past their own ship (fire control's own test); inside 1.5 times its attack
orbit the pilot holds the best armed bearing on the target, taking the nearer of equal sides, instead of flying nose
along the orbit. A hull whose guns bear equally all round flies as before.

Point defence (`WGGunnerDutySystem.PointDefence`, `WGMissileThreat`). While a missile is headed for the ship, a gunner
at the console turns its light guns on it: any gun up to medium size that fires four rounds a second or more and isn't
a launcher (Phalanx, L85, Draupnir and the like). Three guns go on the missile that arrives first, then three on the next, up to
eight missiles; the ship's other guns stay on its target. A missile counts when its seeker is on the ship, or when it
has no lock and will pass within 40 m in the next 8 s. Only enemy missiles are shot at. One fired by the ship, its own side, its formation, a friend or a ship under truce is left alone unless that ship has turned on
the crew, and so is one whose launching ship can't be told. A ship's gun reach leaves flares out, and takes a missile at its own top speed up to its seeker's range.

Conduct aboard (`WGCrewConductSystem`): a crew that does not already fight strangers and is not in a fight tells a
player it sees with a gun in hand to put it away, and turns on him if it is still out after 10 s; holstered in time,
nothing comes of it. Anyone the ship's command forgives (`WGCrewForgiveEvent`) or welcomes where he stands
(`WGCrewAuthorizeEvent`) may carry a gun aboard; a ship with no command keeps the rule for everyone. Items aboard when
an encounter ship is set up are marked `WGCrewPropertyComponent`; a player seen by one of its fighters picking one up
is fought at once, unless the ship forgives him. A pilot with `FleeAttackers` (traders) runs directly
away from the nearest attacking ship instead of circling it.

Stealth (`WGCrewStealthSystem`): crews do not see a mob numob counts as stealthed (`MobSensesSystem.IsStealthed`: a
stealth suit faded below the crewman's `StealthThreshold`) or a ship whose IFF is hidden (a cloak).
`WGCrewWeaponSystem.CanSee` drops the mob, and the alert ship lists, zones, hunts and extort marks drop the ship. A
hostile act shows either to every crew for a while: a mob that attacks, strips or robs a crew or fires a gun is
revealed to numob (`MobSensesSystem.Reveal`) for 60 s, and a ship reported attacking is seen for 120 s. A theft in
plain view is still noticed.

A Warn crew gives a stranger it notices aboard `WarnTime` (30 s) to leave; if he stays, or strikes any crewman, the
crew's fighters (on-sight crew, marines, the captain and radio officer; not the shuttle console or the guns) take him on as
their own attacker, by the usual rules: in sight, and as many as the skill's hunt party going after him unseen (numob's squad `Hunters`). A when-attacked hand answers only
his own attacker, held as a numob grudge (`MobAggroSystem.Grudge`, `WGCrewSystem.Grudge`) after each blow, and until then neither fights nor
covers anyone, but keeps working; out of sight, numob's memory of him
(his own sighting, his squad's or a radio report) is all a crewman follows. Only a blow to a crewman himself sends
him straight after someone he cannot see. Crew who never fight, including the
cowards a profile's `cowards` chance makes (half the hauler deckhands), share the civilian `WGShelter` trait.
`WGCrewShelter` adds their bark, an alarm, a stranger or an attack startles them (`WGCrewSystem.Panic`), and
they run from the threat crying out (morale's flee and its bark), then lie on the deck until the hold wears off
(`MobCowerOperator`). Off their post's grid crew answer an attacker in sight only when sent
there, on a job or a raid, or when he is their faction's enemy anyway (a raider carried off); a crewman who only
defends his ship goes home. Crew never show the SSD sleep icon, and spawn with their suit sensors off, so the crew
monitoring console lists players rather than every NPC in the sector; a player who takes the suit can turn them on.

Foot boarders must be seen within normal sight range through an unobstructed view before security reacts.
Personal AI devices, loose silicon brains and station AI cores/remote eyes are equipment, not boarders; physical
cyborg chassis and hostile NPC bodies still qualify. Crew relay sightings through numob's radio, only between
working crew headsets on the crew intercom (`WGCrewCommsSystem`); switched-off, removed or blocked radios do not share
contacts. Boarding alerts go to both the local and alert channels. Deckhands and marines select safe deck patrol stops 45–90 seconds
apart, unless `WGCrewPatrolOrdersComponent` gives them a route to walk or, with none, keeps them at their post; other
roles keep their stations. A grid's `WGGunnerPolicyComponent` can hold its gunners to firing only once fired on, or
on whoever has fired on a ship docked to them (`WGCrewAlertSystem.Docked.cs`). Pilots and gunners maintain their
facing toward occupied consoles.
Pilots, gunners, captains and radio officers defend themselves only against personal attackers, even when their
engagement rule is On Sight. They actively return after displacement or combat; pilots retain their assigned shuttle console.
Pilots and gunners walk to a free chair within reach of their console first and buckle in while they hold it, so rams
and hull hits don't knock them down, and unbuckle when they leave the post (`WGCrewSeatSystem`). A chair they can't
reach is passed over for 30 s and they walk straight to the console; with no chair free they stand, as before. A
pilot outranks a gunner for a chair both could use: when no other is free, the gunner gets up and works standing.
A pilot leaves the controls to a player the crew authorize who works a shuttle console of the ship, and his orders, dock timers
and waypoints included, wait until 3 s after they stop; a boarder at the shuttle console only shares the input with him.
Injury and casualty reports require a witness or working headset reception on the same ship.

Crew use their equipped ammunition and weapons, then ammunition and weapons they find nearby (an empty loose gun
is left lying), then unarmed combat.
They stop pursuing hostiles that leave their ship. Assigned supply/salvage trips remain allowed, and displaced
crew return home when work ends. Departure waits for living autonomous crew to return aboard, then releases
the docks and backs clear before resuming the next flight order. Long docking approaches face the flight path;
the final docking corridor still uses the required port alignment and may involve lateral thrust.

Escort Grid assigns separate staggered formation slots behind and beside the leader, with spacing enlarged for
hull clearance. Slots move and rotate with the leader, and escorts match its heading. Captain reactions preserve
the slot when resuming an interrupted escort. Connected escorts and their protected ships share incoming hull
and shield attacks across crew groups and companies. This includes an uncrewed protected freighter and chained
escorts; temporary evasion and losing a captain or pilot do not break the assignment while other crew survive.
A crewman who takes the helm over during an attack goes on with the fight (`WGCaptainSystem.TakeOver`).
Explicit replacement orders, pausing, skipping or cancelling the escort end its membership. Formation ships
are excluded from gunner targets and protected from crew cannon fire, including shield capacity. Follow Grid remains the simpler
proximity-following order and does not join this defensive alliance. Weapon locks alone do not trigger hostility.

Circle Grid slowly orbits the destination's bounds center. Default cruise, circle and attack limits are 10, 4 and
6 m/s; attack defaults to at least 350 m. Pilots use gentle thrust and turning, full braking, hull clearance and
stopping distance. Hold retains a fixed anchor and brakes small drift instead of continually steering around it.
A pilot with `FaceThreats` (a mission setting) turns a holding hull in place so its best armed side faces the ship that
attacked it, or else the nearest zone intruder the crew was told of; it never flies at them.
Flight tuning in creation/live settings exposes 37 speed, handling, clearance and docking values. Reusable
`wgCrewNavigation` profiles supply scenario defaults; each mission gets an independent copy. Changes apply to
the current pilot without restarting the queue. A cruise, follow, attack or near-target speed of 0 sets no limit
(the `WGCrewNavigationHunter` profile): the pilot flies as fast as the hull's thrust allows, and travel budgets count
on its `BaseMaxLinearVelocity`. See `Docs/_WG/NpcCrew/navigation.md` for scenario configuration.

Autonomous crew projectiles pass through allies; allied damage is also stopped before wound routing, armor or
retaliation. When a crewmate blocks a shot, the shooter first tries to reposition. After the configured
`fireLineMoveAfter` delay (0.5 seconds by default), it can fire a non-explosive gun past its own protected crew
at a visible hostile. For the next second, each follow-up shot at that hostile rechecks protection and renews the
window. Other allies and surrendered characters still block the shot.
Crews holster when no living hostile remains. Forward travel faces the destination, and pilots face
their console when taking the shuttle console. Spawned crew register ordinary, revocable ID credentials even on map-loaded
ships that do not yet have ship access management.
A gunner's guns hold fire while any ship its crew does not count as hostile lies between them and the aim point
(`WGGunnerDutySystem.LineOfFire.cs`, a ray per gun every half second), so bystanders and friends are not shot through;
a company whose `wgStanding` has `recklessFire` (the Reavers) fires through strangers. No crew fires through its own side
(`WGCrewAlertSystem.OwnSide`: faction, formation or kind): each time the guns are laid, a gun holds fire, and drops the
burst it is in, while such a ship is in its lane or within 20 m of the aim point, now or by the time the round gets there
(`WGFireLine`). Ships docked to it, and for the Reavers the batteries and hub of its own stronghold, are left out, as
rounds pass them. Fragments and mines of a crew's round spare the same allies the round does.
A grid with `WGCrewFoesComponent` (an encounter ship's `foes`, such as a favour's escort wing) counts as hostile only
a ship with one of those NPC factions aboard and no players (`WGCrewAlertSystem.IsFoe`, checked in `ValidShip`).
Crew-operated cannon rounds also protect allies and allied hulls, retaining their firing origin after a gunner dies
or a player takes over. Explicit Attack orders, incoming fire and hostile docking permit retaliation against
the targeted ship, including a normally friendly company; escorts in the same formation remain protected. A cannon
round that passes an allied hull spares everyone aboard it too, attackers included, so nobody is shot through a
standing wall once their ship stops counting as hostile. Before a
hit from a vessel of another faction counts as an attack, the crew ask (`WGCrewFriendlyFireQueryEvent`) whether anyone
vouches for it as a friend of the ship; the encounter it is fighting in does, by alliance or by whom it has been
shooting, and a friend's fire is let pass outright. Fire from a vessel an NPC crew flies with no player aboard is
never an attack on a ship of its own faction or formation, nor on or from a ship with `WGCrewTruceComponent`, unless
the crew was ordered onto that ship or already counts it a hostile (`WGCrewAlertSystem.Unmeant`): NPC crews never mean to hit their own side, and
without this two groups of one faction shooting at the same vessel took each other's misses for an attack and
turned on one another.

A pack's tactics (the ShipTactics module) shape an attack through these hooks, each kept until changed:
`WGPilotDutySystem.SetAttackPlan` sets the orbit radius, speed and direction a pilot holds while attacking
(`AttackRadius`, `AttackSpeed`, `AttackClockwise`); `SetAttackStation` has him hold a station off the target in place
of the orbit, as metres from the middle of the attacked hull in the world's frame, so it keeps its bearing however the
target turns; `SetAttackFacing` names the side of the hull he keeps to the target out to three times his orbit, in
place of the best armed one (`SectorSide`, with `GunSectors` giving the guns that bear on each of 16 sides); and
`SetAttackRam` has him fly straight into the target at full speed with his best armed side to it, with no range to
stop at, no speed limit, no braking and no steering round the hull. A pilot's `FocusTarget` is the threat its captain
turns to before the nearest one; and a gunner's `Focus` is chosen before a nearer target, unless a nearer ship is
firing on his own, with `AimPoint` a part of it to lay the guns on. `SetHoldStation` moves the station a holding
pilot keeps to a point in the world, flown to at a speed (`HoldSpeed`) and then held, with the best armed side to a
named vessel (`HoldFace`) before the nearest threat; other orders end it. `WGCrewHullHitEvent` carries the weapon's
damage.

A crew profile's `traits` are numob traits every crewman of it gets, and a ship's `WGCrewShipTraitsComponent` (an
encounter ship's `traits`) adds more for the crew posted on that ship. `WGCrewNumobSystem` collects both before the
skill trait, so a faction's crews differ in numob's own values: Reavers carry `WGReaverCrew` and the wolfpack
doctrine, the ADS `WGAdsAutomaton` and the machine doctrine. They are named as text, since numob's prototypes are
server only; `EveryCrewTraitExists` checks them.

A damaged ship is repaired with no order (`WGCrewWorkSystem.Standing.cs`, `wg.crew.standing_repair`): a lost tile, a
destroyed snapshot structure or damage to repairable equipment marks the ship, and its deckhands and engineers take
repair jobs until nothing is left. A marked ship is looked at 3 s after the first hit and then every 5 s, a crew works
at most three jobs at once, and a queued work order hands out the jobs instead. One look reads the ship's breaks and
damaged things once for all its hands. Damaged things come from a list kept as damage lands, and the world's repairables
are walked only on a ship's first look.
Repair orders assign deckhands physical work through HTN navigation. Deckhands spawn with a recharging SRD in a bag or
on the belt (`WGCrewRepair`), draw it to rebuild and spend its charges as a player does. One without an SRD takes a
crewmate's from the deck or from one who fell. A hand on a repair keeps at it through a fight until he sees a hostile.
The ship's existing SRD snapshot is preserved,
or initialized when its first crew member spawns. Repair restores missing snapshot tiles/structures and uses normal
timed repairs for repairable equipment. Resupply docks and retrieves loose ammunition and filled oxygen tanks;
Salvage docks and retrieves loose material stacks. Workers carry cargo back to their posts. Neither job fabricates
supplies, opens containers or dismantles structures. Workers bound for a docked grid walk to their own port, step
across and path on the other grid, and back the same way. Nothing is picked that has no clear deck beside it, and a
worker who gets no nearer for ten seconds (a railing in the way, or no path) gives that target up for the next.
Unreachable work times out visibly and can be retried with pause/resume. These jobs require a deckhand, a pilot for the objective queue, and suitable EVA equipment.
Repair skips snapshot entries their SRD cannot rebuild, respecting prototype and grid restrictions and tool modes.

Internals come off in breathable air whichever tank feeds them, and go back on in bad air on any tank a crewman
carries; other gases must fall under 0.5 kPa before he takes them off and pass 1 kPa before he puts them on, so he
doesn't flick them. An idle crewman in safe air whose tank is under 600 kPa walks to a canister of breathable gas on his
ship and fills the tank to ten atmospheres from it (`WGCrewEvaSystem.UpdateRefill`); the shuttle console and the guns don't leave.
Default crew loadouts include pressure suits with built-in helmets, masks and finite oxygen tanks. Internals connect
before work and in unsafe air. Below the reserve threshold, crew replace the tank from a reachable loose spare or leave
work for safe air; once safe they can seek a filled tank on their home ship. Oxygen is not replenished magically.
A repair where the worker and the spot are both in breathable air needs no suit. Any other job, and a repair in bad
air, cannot start for a crewman without suitable protection or air.

Crew Setup also lists active crews and their remaining objectives, refreshing every two seconds. Select a crew
and build a queue of Hold, GoTo coordinates (repeat for patrol waypoints), Dock, Undock, Loiter or Circle at a grid, Escort,
Attack or Retreat to a grid. Append preserves the running task; Replace starts the edited queue from its first
entry. Edit, move up/down, remove, pause, resume and skip are available. Timed Hold/Loiter/Circle/Follow/Escort/Attack tasks use seconds;
zero means indefinite until skipped. Travel, retreat, dock and undock advance on arrival. Missing targets or a failed
dock pause the queue with a visible status; a replacement pilot can continue it. Immediate orders cancel the queue.
Queues last for the round and are scoped by ship and group. Attack explicitly assigns the gunner's target, including
a normally friendly grid. Incoming attacks temporarily override faction friendship for retaliation; vessel
threats expire after sixty seconds without further attacks.
An explicit hostile-docking response overrides faction friendship for that visitor. Captain interruptions during
automatic departure preserve the intended next order and its destination beyond the temporary undocking maneuver.

Crew AI stays awake away from player bodies (`KeepActive`, default true; opt out in VV for intentionally dormant
crew), answering numob's `NPCStayAwakeEvent` (`WGCrewSleepSystem`). A patient, active cooking job,
air errand or recoverable outfit keeps a crewman awake. With no player near, a chore (a repair, a patient, a meal,
clothes, the walk back to its post or ship) runs in numob's low energy; an alert, a threat, a grudge, an order, bad air,
an air errand or a console to reach keeps it at full rate (`WGCrewSleepSystem.WakeOf`). A failed repair route leaves a short cooldown on that
worker so another qualified hand can take over. Interrupting a repair pauses its progress timer.
With `wg.crew.sleep_idle` and the default Numob sleep policy, an idle crewman sleeps until a player approaches
or work arrives. A fire wakes eligible firefighters. The crew checks the active flammables tracked by the Fire
module and scans all flammables only when that tracking is disabled. Pest hunts and new dishes start only for awake
crew (`WGCrewSystem.IsAwake`), since an asleep one would hold the claim unworked.
Boarding detection, conduct, alerts, objectives and medic care keep running for sleepers.
They wake the crew, act without the HTN, or keep long-lived state. Loaded guns close their bolt/chamber a round before fighting, and ammunition checks continue during combat.
Captains evade external ship threats using their profile's attack orbit and restore the interrupted course after all-clear;
onboard-only threats still cause a hold. Pilots use Mono projectile avoidance outside docking.
The final docking approach aligns the ship early and enters the prechecked port corridor without the destination's
collision-avoidance buffer pushing it away. Approach and settle have bounded retries. The physical Dredger/Drillsite
regression uses the real hulls and thrusters, with test power supplied, and never uses FTL.

Human-style NPC crew for ships: each NPC works a job at a post and drops it to fight, then goes back to work. Crew
carry real loadouts and keep the weapon holstered until there is a fight; a dead crewman's kit is the loot. Mappers
place crew with `WGCrewSpawnPoint*` markers; admins use `wg_crew` to plan a grid (`plan here`), spawn the plan
(`spawn here`), spawn one role where they stand (`spawnrole deckhand`), list, clear a group, change a duty, give a
pilot orders (`orders <mob> hold | goto <x> <y> ... | loiter <x> <y> <radius> | follow <grid|here> | dock <grid|here> |
undock`) or set what a radio officer calls the ship (`callsign <mob> <text...>`).

Crew planning and setup spawning require clear flooring with safe pressure, temperature, oxygen and low
contamination. Unsafe marker posts are omitted. Dock and Follow orders expose a Destination grid picker;
select another grid on the same map, then apply orders. Refresh preserves the destination selection.

Spawn `WGMobCrewGunner` from the entity menu for a ready-to-work gunner, or use `wg_crew spawnrole gunner`
to assign crew membership and ship credentials. Crew Setup and gunner markers use the same NPC. It carries
the officer loadout and operates a powered gunnery console against reported hostile ships.

Built so far: the crew core (`WGCrewSystem`, `WGCrewComponent`, the `WGCrewCompound` HTN root with fight, duty and
idle branches), weapons (numob's draw and holster, with `WGCrewWeaponSystem` holding the rules of engagement), the planner (`WGCrewPlannerSystem`:
markers win, else a pilot and radio officer beside the shuttle console, a deckhand inside each airlock and the rest on open
deck), role prototypes (`wgCrewRole`) for deckhand, marine, pilot, radio operator, captain and gunner, the pilot duty and the
command. The pilot (`WGPilotDutySystem`, `WGPilotDutyComponent` on every officer) walks to the nearest powered shuttle console,
takes it and flies its orders (Hold, GoTo waypoints, Loiter, Follow, Dock, Undock) with Mono's ship steering; the
orders advance in the system, so the ship keeps flying while the pilot's HTN sleeps, and the shuttle console is let go when he
dies, is taken over, loses the console or leaves for a fight. Dock is flown by hand (`WGPilotDutySystem.Docking.cs`):
plan a free dock pair with a clear approach lane, fly to a standoff 40 m out from the target dock, settle, creep in and
connect the moment the docks line up, retrying up to three times, at another port each time while there is one, with
20 s between tries when every port is taken or blocked, and then holding (`WGPilotDockedEvent`,
`WGPilotDockFailedEvent`); `wg.crew.dock_ftl_fallback` docks by FTL instead of giving up. Undock releases every port
and backs off. The radio officer (`WGRadioOperatorSystem`, `WGRadioOperatorComponent`, added by his role's
`components`) stands guard at his post and reports what happens to his ship as himself: docking, undocking, jumps,
arrival, orders flown or docking aborted on Shortband; a mayday on the first hostile act of an attack (a crewman hurt
from outside the crew, or a hostile mob aboard), the boarding call, the captain or pilot going down and the all-clear
two minutes after the last hostile activity on Broadband (and a faction channel if set). Events only, no sitreps; he
goes quiet when he is down. Crew retaliation catches incoming damage before Wolfmed routes it through body parts, using upstream faction checks
and attack memory so officers fight back when hit. Captains evade external threats or hold for boarders, then resume the remaining
route afterward; newer orders, death, player takeover, or leaving the crew cancel that saved course.
Ship alerts (`WGCrewAlertSystem`) track the vessels firing on a ship, zone intruders, docking threats and stray hits.
A crew is also alerted while the numob senses of its living on-sight crew aboard know a hostile there, until 60 seconds
after they know none; the alert reads numob and gives nobody hostility or vision. What a crewman sees reaches his
crewmates through numob's squad memory and radio (the Crew family's `Radio` trait); `WGCrewCommsSystem` only lets a
report pass through a working crew headset on the intercom, passes it on to each receiver's boarding rule
(`WGCrewSecuritySystem.ReceiveSighting`) and has its sender say his line, the one intercom message per report. `ShareAlerts` on the crew
component opts out of both. Officers are excluded, and `WGCrewAlertEvent` / `WGCrewAlertClearedEvent` expose
transitions for other duties.
Crew use normal access readers before trying to pry a door. On ShipAccess-managed grids, `SpawnCrewman` equips
and registers an ordinary ID card through `WGCrewAccessSystem`; removing the card or revoking its allow-list entry
removes that access. Movement and duty changes never enroll crew on another ship. Unmanaged doors use the crew's
configured access tags and cards. The access-aware steering partial lives in this module, with small marked hooks
in upstream navigation.
Crew (`NavShove`) plan through loose crates at a cost, so they go round one when they can; one on their path is
braced against for a second and shoved onto a free tile beside it, never ahead or back onto them and never into a
doorway (numob's `NPCSteeringSystem.Shove.cs`). The pathfinder marks points held only by unanchored pullables as `Movable`.
Encounter cargo and raiders' stashes go on `CargoTiles`: open deck all round first, else a tile that keeps the deck
joined and blocks no door or machine.
Reloading is numob's (`MobReloadOperator`): real compatible magazines from equipment slots, webbing or a pack worn in
one, loose rounds or ammo lying near, through normal item interaction and in numob's reload time. Fighting crews carry
a magazine in a pocket and three to six more in webbing on the belt, with the sidearm in the other pocket; a
freighter's crew keeps its one or two magazines. A dry gun is stowed through numob's `MobStowGunEvent`, which the crew
answer only by calling it aloud: numob holsters it in its slot and draws a loaded sidearm, a melee weapon or nothing; no ammunition is created, unless the
crewman has `InfiniteAmmo` (a commanded ship's roster sets it, as numob's `MobInventory.Bottomless`), when his
magazine refills in place. Two-handed guns are wielded when drawn and after a reload, for their wielded spread.
Drawing and holstering are numob's too (`MobInventorySystem.Draw.cs`, the `CrewBody` trait's `drawSlots`: back, suit
storage, belt, pockets); the crew only call the draw and the empty gun aloud. The gun mechanics are numob's
`MobInventorySystem` primitives: `GetAmmo` counts rounds (spent pump shells and a bolt-action's spent chambered case
don't count), `Rack` cycles a pump gun or works the bolt, `ClearSpent` empties spent shells before an `InfiniteAmmo`
top-up, and `Wield`/`Unwield` take the second hand and free it on the same tick. Crew carry numob's `MobInventory`
and `MobItemUse` (the `CrewBody` trait; no marker slots, so no numob weapon kit arms them). Mid-fight, veterans and
elites treat their own wounds with carried or nearby medicine at most once a minute (`MobItemUse.Treats`/`TreatGap`,
set from the skill), and any crewman picks a grenade up to throw. A crewman with no weapon in hand or slot picks up
a loaded gun, else a melee weapon (numob's `WGNumobRearmCompound`); a weapon he picked up is drawn where it is held
and holstered in the first slot that takes it, else a bag, else the floor.

`WGCrewRallySystem` turns a whole crew on whoever downs one of them, through `WGCrewSystem.AnswerAttack` with
`stations: true` (the blow's wielder, else the downed man's
numob threat), and on a stranger aboard who damages, cuts into (a construction tool step) or unbolts any part of the
ship, unless he is of the ship's crew or company or the ship forgives him: every crewman who may fight, pilot and
gunners included, is told of him through numob (`MobSensesSystem.Report`, with an alert) and holds a grudge on him;
those who never fight panic instead. `WGCrewShipTamperedEvent` tells the campaigns. A crewman merely hit needs no rally: numob's ally alerts and
radio pass his attacker on, and numob's memory (`MobSensesComponent.Threat`, a known hostile's `Damage`) is what his
rules read for who struck him.

Skill sets how crew fight as well as how well. The crew's skill is the baseline; a profile's
`skillOffsets` raise or lower it per loadout (reaver hands a tier below, officers a tier above), clamped to
Green..Elite. What numob reads (miss chances, morale, treating wounds, hunt parties, whether he covers held hostiles
and can lead a rally) is each level's tuning trait in `Resources/Prototypes/_WG/NpcCrew/skills.yml`, which
`WGCrewNumobSystem` adds for the crewman's effective skill through `MobCollectTraitsEvent`; the rest (gunnery, shuttle console,
damage, grenades) is `WGCrewSkills`. `MobDifficulty` scales the traits like any mob's. A spawner that changes skill, offset or
`InfiniteAmmo` after the crewman spawned does so before `WGCrewSystem.Apply` or the setup's mission, which reapply
numob's traits (`NumobSystem.ReapplyTraits`). Every level can fire as soon as the gun is up. Effective skill after
loadout offsets sets the minimum semi-auto interval, burst length, pause and focus time in `skills.yml`. A Green
shooter fires 3–5 rounds with a 0.4–0.8 second pause and an Elite fires 5–9 with a 0.15–0.35 second pause.
The weapon's own cooldown still applies. Misses are numob's `MobAim` (focus building over a
fight, penalties for a moving target, moving himself and suppression); the skill trait sets its miss chances unfocused and
at full focus, from 0.8/0.45 for Green to 0.2/0 for Elite. A hit drops
the crewman's cached threat check and replans him on the spot (`WGCrewSystem.OnBeforeCrewDamage`). From Regular up, a crewman who knows of
a hostile aboard but may not hunt it braces: weapon drawn and loaded, facing its way, for up to 90 s without sight of
it. That is numob's overwatch (`MobOverwatch`, on from Regular by the skill trait); `WGCrewWeaponSystem.Brace.cs`
holds the hostile for him and keeps the shuttle console, the guns and a crewman not provoked out of it. Regulars and up also throw a grenade they carry (any slot item with a use timer;
reaver riflemen carry one `ExGrenade`), in a fight their rules allow (`MobMayFightPrecondition`), at a known hostile
out of sight for 2 to 15 seconds, within nine tiles and last seen at least six off (the grenade branch and tunables of
`WGNumobCombatCompound`): shouted
first, cooked by skill but always with 1.5 s of fuse left on landing, never with a crewmate on his feet or a bystander
in the blast (a crewman already down, conscious or not, holds no throw back), never where the throw or blast would
break a window open to space (numob's `MobWindowCareSystem`), once per crew every 10 s, and nobody hunts into it until it has gone off. The throw is numob's
(`MobGrenadeSystem`, the `MobGrenadeOperator` task); `WGCrewGrenadeSystem` only answers its events with the crew's
skill, targets and whom to spare. The cooldown
is checked again as he arms it, and the blast and flight path (anything a thrown item hits, loose crates included)
again as it leaves his hand: with someone or something now in the way he picks
another spot, or holds on while the fuse allows. Veterans and
elites hunt in pairs (the squad's `Hunters`); wounded, they take numob's cover when suppressed and treat themselves
when no longer under fire.

A crew that is losing a boarding fight musters: numob's rally retreat (`CrewBody` sets `retreatMode: Rally`), its
rally point picked by `WGCrewMusterSystem`. With two of its own down inside two minutes, three fighters still on their
feet and a squad member who can lead a rally (a regular or better; an officer a tier above a green crew counts), the
leader calls it aloud and the fighters stop hunting: they pull back to the crew post nearest to them that no hostile
is within five tiles of or has a line of sight to and that has a place for each of them (failing that, the nearest
with room for two, and the rest cover from where they stand), take places up to two tiles round it, the back of the
room first, and hold with weapons up, whatever each man's own skill (`Assess` holds every unseen hostile for a
follower, and numob's `WGNumobRallyCompound` walks him to his place). They still shoot what they see and throw
grenades round the corner. The pilot, gunners, captain and radio operator stay out of the muster
(`MobSquadRallyJoinEvent`) and, while it stands, go after nobody they cannot see unless he has just struck them. Once
most are in place and nobody has seen a hostile for ten seconds, or after 45 s regardless, the leader calls the push
and every follower goes after the hostile at once, hunt party or not, for at least 30 s and until ten seconds out of
sight of him; then they fall back to a fresh rally point. While the muster stands, the squad keeps its hostiles in
every follower's numob memory and the crew keep the followers' attack memory alive. It ends when nobody is left to
lead it, fewer than two fighters stand, no hostile has been known for 20 s or none has been seen for 90 s; a new one
takes two fresh losses, and a crewman already counted is not counted again for going down further. Green crews
without an officer never muster.

Since the Lupercal's first playtest: a crewman who sees a trespasser on a Warn ship names him and the zone aloud,
points him out (`PointingSystem.TryNpcPoint`) and gives him his time, gives a last warning ten seconds before it runs
out and says he is engaging when the fighters turn (`WGCrewSecuritySystem.Challenge.cs`). A player seen pulling or
carrying one of the crew's downed or dead is told to put him down and has ten seconds (`WGCrewConductSystem.Bodies.cs`).
Crew out of a fight patch their own wounds, one item every eight seconds (numob's calm treatment,
`MobItemUse.TreatsCalm` on `CrewBody`), and anyone hurt past 40 damage counts as calling for a medic
(`WGCrewMedicSystem.SelfCare.cs`). Out of a fight, numob's steering hooks keep them, as any numob mob, short of a tile that would hurt them
(`NPCSteeringSystem.Hazard.cs`, from `MobHazard`), walking rather than running past a puddle a run would slip them on
(`NPCSteeringSystem.Walk.cs`), and, when stuck, short of a spot an ally holds or stepping aside off the line they were stuck on, since a repath from the same spot runs back into the same body (`NPCSteeringSystem.Unstick.cs`). A guard's next patrol point passes over points another crewman stands on or is headed for, and a crewman at his post walks back only once he strays past `PostLeaveRange` (2.5), wider than `PostRange`, so a crewmate's nudge doesn't send him back and forth. Medics carry the people they take in (`WGCrewMedicSystem.Carry.cs`, through `CarryingSystem.TryCrewCarry`) and pull only when a carry fails. A downed crewman stops bumping doors open, a dead one's card comes off his ship's allow list and out of
its zone keys, and both come back on revival with the door lists it was on (`WGShipAccessServerSystem.SuspendEntry`); a card
swapped while he was down replaces the old one. Janitors (`WGCrewJanitor`, duty Janitor) mop puddles on their own ship
(`WGCrewShipPuddles`, scored by `WGTargetOnHomeGridCon`) and wash dirt off the floor across it with their own hands, as a cleanbot does, and wait at their post when it's clean.
A puddle another crewman's plan holds is left to him (numob's `MobTargetUnclaimedCon`, claimed by `MobClaimOperator` in `MobErrandSystem`), as is a dirty tile
another cleaner is headed for, so several janitors spread out. Every two minutes a janitor may go after a mouse or a
roach loose on his ship (`WGCrewPestHunterComponent` on the role, `WGCrewPestSystem`), one hunter to a pest by numob's
errand claim, for up to 45 s: the pest is a numob attack command, so numob's combat runs it down. He bins loose rubbish (anything tagged Trash, the medics' spent medipens included)
in the nearest disposal unit, one piece at a time and one janitor to a piece (the tidy branches of
`WGCrewJanitorCompound`, built from Numob's errand nodes), and his wash reaches 60 tiles and takes footprints, blood and dirt off the floor and Wolfmed's
blood splats off the walls (`WGPickDirtyTileOperator` and `WGCleanTileOperator` with `stains`).

Revived crew get back to it. A crewman left lying in a bed or on a table gets up once he is up
again and no medic has him: at once under 40 damage, else after two minutes' rest (`WGCrewRoutineSystem.GetUp`; seats
he is meant to sit in, a vehicle's or a break's, are left alone). Roster crew are dressed with some variety when staffed
(`wgCrewWardrobe` prototypes in `wardrobe.yml`, by role: colours, skirts, caps, glasses, scarves, pride pins), what
each then wears is remembered (`WGCrewOutfitComponent`), and a crewman stripped of any of it (for surgery, by a looter,
at his death) fetches each piece back from the floor or an unheld container and puts it on before other work
(`WGCrewOutfitSystem`, `WGCrewFindKitOperator`, `WGCrewWearOperator`).

Vermin are no boarders (`WGCrewSecuritySystem.IsFauna`): an animal that is no person, cyborg or borer and whose faction
and the crewman's aren't hostile either way is neither warned, reported, pointed at nor shot. A cortical borer is never
authorized and always answered as hostile, whatever the ship's command or zone says (`IsAlwaysHostile`).

Readiness (`WGCrewReadinessSystem`) follows the ship's PA (ShipPa): general quarters, Code Red or Black is Battle, Code
Yellow is Alert. At Battle every crewman but the shuttle console and the guns goes to his post and holds there
(`WGCrewAtStationsPrecondition`, `WGCrewStationsCompound`); on-sight hands keep their weapons out
(the `arms: true` branch of `WGCrewStationsCompound`, and the auto-holster leaves them be); patrols stop. Any change of readiness ends breaks,
replans the crew and gets a bark (`stations`, `alert`, `stand-down`).

Breaks run on numob's work board, the one break scheduler. `WGCrewDowntimeSystem` gives roster crew other than the
shuttle console and the guns a `MobWorker` when staffed (8 to 16 minutes between breaks, no civilian rounds) and answers
`MobBreakAttemptEvent`: no break unless it is Code Green with no fight, job, patient or pest on, and only one crewman
of a role on a ship away at a time. During a break, `WGNumobNeedsCompound` lets crew get a snack or drink from a
free machine through `AuthorizedVend`, eat or drink in a free chair, bin the wrapper or empty, or just sit down.
A break ends after five minutes. Cuffed crew leave their consoles and give up their work.

Errands are trees, not scripts. Every crew job with steps is an `htnCompound` whose branches are the steps, so it
opens, reads and reorders in the Numob behaviour editor:

- A break (`WGNumobNeedsCompound`), a janitor's tidying (in `WGCrewJanitorCompound`) and getting dressed again are
  built from find, move and act nodes: Numob's errand nodes
  (`Content.Server/_WG/Numob/HTN/PrimitiveTasks/Operators/Errands`) and the crew's own in `WGCrewRedressNodes.cs`. Each branch is gated by what the crewman holds.
- A grab (`WGCrewGrabCompound`), the chef's dish and bartender's order
  (`WGNumobJobRoutineCompound`), a deckhand's or engineer's job (`WGCrewWorkCompound`, in `work.yml`) and a medic's patient
  (`WGCrewMedicCompound`, in `medics.yml`) keep their job in their system, which says what step it is at (`Stage`),
  where that step is done (`Goal`) and does the step in `Act`. Each system registers as a Numob job (`IMobJob`). One
  branch, gated by `MobJobPrecondition` (`job: Chef`, `stages: [...]`), runs `MobPickJobGoalOperator`, a walk, then
  `MobJobStepOperator`, which calls the job's `Act` for the step the plan was made for.

The systems still decide what is due (which dish is short, who is the patient, which job a hand gets) and give up a
job that takes too long. A step that finishes ends the plan and the next plan picks the branch of the new step, so a
crewman interrupted halfway goes on from where the job stands.

Every crewman is a Numob mob of the `Crew` family (`WGCrewNumobSystem` adds `Numob` with `WGCrew`). His root stays
`WGCrewCompound`. Numob's senses track only the hostiles `WGCrewWeaponSystem.Assess` says he fights, his own marks
among them; out of sight he follows only one numob's memory holds (his own sighting, his squad's or a radio report). Once his weapon is drawn, he fights them with Numob's combat (`WGNumobCombatCompound`: cover, flanking, keeping
distance, fire in turns, squad suppress and advance), which also hunts a hostile nobody aboard can see. How many set
out after an unseen hostile is the squad's `Hunters`; numob holds it for the rest, so they cover it (numob's
overwatch). The Crew family has
`always: true`, so crew keep numob with `wg.npc.numob` off: they have no other fight. Numob's hazard layer comes first
in his root (`WGNumobHazardCompound`, from `MobHazard` on the `CrewBody` trait): burning on a safe tile he rolls, in fire
or bad air he walks out. His numob morale, its base from his skill, moves his cover and suppression; `CrewBody` zeroes regroup, flee and the
squad's waves retreat and rout, so numob never makes him run or give up: a losing crew musters (numob's rally) instead. Directors command crew as they do any Numob mob, through `MobCommandSystem`, with
numob's layers (`WGNumobWorkOpeningCompound`, `WGNumobDutyCompound`). A move or retreat without a fight
comes right after hazards. A stand down keeps him at work but grabs nobody, starts no
fight and joins no muster or overwatch. An attack sends him after a
target his own rules would leave alone: numob keeps that target whatever the crew's rules say. Like numob, crew
leave a hostile that is down, out cold or has surrendered. Other moves and holds come after the fight. Ship surrender
(`WGShipSurrenderSystem`) stands down the crew and every Numob mob aboard on their side, and takes it back when the
ship fights again. A JudgeLine responder sends its guards after the nearest threat with attack orders, taken back
when they stand down.

Chefs (`WGCrewChef`, duty Chef, post `WGShipCrewPostChef`, `chef.yml`) keep a small menu (`WGCrewChefComponent.Menu`:
a recipe and a count each) stocked on the galley's serving counter (`WGCrewChefServeSpot` markers, else tables beside
the post) (`WGCrewChefSystem`). A dish that runs short is cooked for real: the recipe's solid ingredients come from the
stores within 10 m (crates, lockers, the smart fridge or loose) and go to a free appliance: a hearth's oven (the
microwave and the range, which cook by hand since the Cooking module), where he puts the dish together and bakes it,
or a powered `Microwave` machine of the recipe's type, started with the recipe's own time; the result goes on the
counter. Nothing is spawned as food.
A `WGCrewChefPantry` crate gets one dish's worth of ingredients every four minutes while the chef works, up to two
sets per dish, so the galley stops when its stores and its chef are gone. See `Docs/_WG/NpcCrew/chef.md`.

Bartenders (`WGCrewBartender`, duty Bartender, post `WGShipCrewPostBartender`, `bartender.yml`) take drink orders said
at the bar ("a gin and tonic, please", matched against each `wgCrewDrink`'s Fluent keywords) or picked from their
"Order a drink" verbs, and serve them in turn (`WGCrewBartenderSystem`): a glass from the rack, a two-second pour at
each dispenser holding an ingredient, the reagents taken from its real bottles so mixes react in the glass, then the
glass set on the counter in front of the customer or handed over. Drinks are free, the bottles run dry, and the barred
and the crew's attackers are refused. Idle, he takes empty glasses off the bar back onto his rack. See
`Docs/_WG/NpcCrew/bartender.md`.
Hull impacts from another ship's artillery raise crew alerts and a radio mayday through the existing projectile
handler. Gunners walk to an available powered console and use Mono's ship targeting and fire-control path only
against explicitly reported hostile vessels, excluding friendly factions. Console loss, incapacitation, player
takeover, leaving the post, or changing duty stops their targeting.
Admins open Crew Setup from the Wolfgate tab or a crew NPC's admin verb. Choose a ship (or spawn a vessel), plan and
edit posts, roles, loadouts and engagement, then set company, NPC faction, radio channels and pilot orders. Preview
shows posts only to the requesting admin for 30 seconds; clear affects only the selected grid and group.
`WGCrewSetupSystem.TrySpawn` is the validated encounter-facing roster and mission API;
`WGCrewAlertSystem.ReportShipThreat` supplies encounter vessel threats. RES itself remains a separate project.

`design.md` under `Docs/_WG/NpcCrew/` is the full brief: pilot duty and orders, docking by hand, the event-driven
radio officer, crew alerting, the access-door edit and the Crew Setup admin window.

Medics (`WGCrewMedicComponent`, roles `WGCrewParamedic` and `WGCrewSurgeon` in `medics.yml`) treat people with
`WGCrewMedicSystem`. Once a second a free medic takes the patient most in need on his home grid or a ship docked to
it: the dead who can be brought back and hearts in arrest, then the unconscious, the downed and bleeding, the downed,
anyone who called for help, and anyone lying in a bed that heals. A paramedic takes anyone not yet in a bed, and those
in beds with minor injuries; a surgeon works the beds. `WGCrewMayTreatEvent` on the home grid lets the ship refuse
someone (ShipCommand refuses the barred and the crew's attackers), and a medic never treats whoever attacked him. On a
ship with no command he doesn't treat his faction's enemies either, so a crew leaves a boarder it shot where he lies, nor
an NPC whose side is the one with the quarrel, so a trader's medic leaves dead Reavers alone.
Each step reads the patient as they are and is a do-after the medic stands still for: shock a heart that can be
restarted (`WolfmedRevivalSystem.TryDefibrillate`; a paramedic gives three shocks on the spot), CPR for an arrest
that can't, a tourniquet on a limb's undressable bleed, gauze on any other bleed, an emergency medipen for the
unconscious and an anti-poison medipen above a toxin load, a brute or burn auto-injector for 40 or more of that damage
(each at most once a minute; real pens through `HypospraySystem.TryDoInject`, the spent pen dropped beside the patient),
then brutepack, medicated suture and regenerative mesh, applied through
`WoundHealingSystem.TryApplyHealing` with healing items the medic keeps off the map, so his kit never runs out. A
paramedic carries anyone downed to the nearest free medical bed (`WGMedicalBedComponent`, on the medical and stasis
beds; any bed that heals on a grid with none) (or the unrevivable dead to a morgue drawer) once the bleeding and the
heart are seen to, and the surgeon takes it from there. Someone on their feet is treated where they stand, however
hurt, and never dragged; a patient who gets up and walks away from a bed or out of a medic's hands, and isn't calling
for help, is let go with a word (`WalkedOff`). The shock count and the dose clocks are the patient's
(`WGCrewPatientCare`), whichever medic gave them, so letting a patient go and taking them again repeats nothing. With
no free bed or drawer a paramedic does what he can where the patient lies and then leaves them for 30 s, and a body
waiting so comes after every living patient. A medic who gets no nearer his patient, or their bed, for 30 s gives them
up and leaves them be for a minute (`MobErrandSystem.Reject`). The HTN branch (`WGCrewMedicCompound`) sits after the fight and before other
work; `WGCrewTreatedEvent` is broadcast after each treatment.

The surgeon also runs the autodoc (`WGCrewMedicSystem.Surgery.cs`). A bed patient who lacks a limb or an organ, or who
is down, dead but revivable (or only lacking blood or a heart) or badly hurt with work on the pod's triage plan
(`AutodocSystem.Plan` with `preview`, which shocks and transfuses nobody), is taken off the bed to the nearest free,
powered autodoc on his home grid and put in it. Before each run he fills the pod's reservoirs (an empty slot gets the
bottle from `Reservoirs`, anything there is topped back up) and puts the species' own missing part or organ, from the
patient's body prototype, in its tray, which is what lets the pod plan the replacement; then it plans its whole triage
and he starts it. When it waits on clothing he takes the garments off by hand and leaves them on the floor
(`AutodocSystem.TakeOffBlocking`) before its shears would cut them; at a table too, what he takes off lands on the
floor, never inside a pod or a carrier with the patient. He answers it when it waits for a part, starts another run while it still finds work (up to
`OperationsPerPatient`), and then takes the patient out and back to a bed, where they rest a while before he looks at
them for the pod again. Brains are never replaced. Assisting is a later phase.

When every pod on his home grid is busy or there is none, he operates by hand (`WGCrewMedicSystem.Table.cs`): the same
patients, on the nearest free operating table. He works from `Instruments`, an off-map autodoc whose library and triage
are what he knows and whose tools, tray and reservoirs are his, answering `WolfmedSurgeryToolsEvent` while he is at the
table. Each planned procedure runs step by step, a do-after per step with the real Shitmed step behind it
(`SharedSurgerySystem.WolfmedPerformStep` with `byHand`); he puts the patient under by the pod's rules, takes off
whatever is in the way whole, and gives a shock or dresses bleeding on a part he hasn't opened before going on. A step
that changes nothing three times, or a procedure that can't go on, is given up; `TableProcedures` caps the procedures
per patient. Then the patient goes back to a bed. Paramedics and the surgeon no longer count an operating table as a
bed to carry someone to.

And he clones from the ship's genetic records (`WGCrewMedicSystem.Cloning.cs`). A living player can use the verb on
him to be put on file: he takes their genetic record into the genetic database on his home grid; the same verb takes
them off file, deleting the record. Records made at the body scanner count the same. When a player on file is
cloneable he starts a free cloning pod aboard: at once if their body is gone or past reviving, otherwise after
`CloneAfter` (two minutes) with no medic working on it. The cloner still asks the player before they wake in the new
body; a clone they turn down or leave unanswered is tried once more after ten minutes, then not again until they are
alive.

## Local playtesting

Run `Tools/_WG/NpcCrew/Start-TestPair.ps1` from PowerShell to build and open an isolated local pair on port 1221.
Server and Client use sibling directories `bin/NpcCrewPlaytest.Server` and `bin/NpcCrewPlaytest.Client` to preserve
their dependency versions and the engine's development resource paths. `-BuildName` changes their shared prefix.
It uses the optimized `Tools` configuration, preserving admin tools without Debug physics-ray broadcasts, and
disables simulated latency, loss and duplication on both endpoints. Client sandboxing and UI diagnostics remain
enabled; mob pushing is disabled. Logs go to timestamped `wgcrew-playtest-*` files in TEMP. Existing
`TEMP/wgcrew-navigation-server-data` is preserved. Use `-SkipBuild` for matching existing binaries or supply
`-Port` and `-DataDirectory` for a separate session. The launcher refuses occupied ports and live output/data
directories, builds serially, and waits up to 60 seconds for server readiness before opening the client.

Debug ray traffic can delay reliable menu and Ghost Warp replies behind NPC visibility checks while world state
continues updating. A live 2048-ray probe delayed a Ghost Warp reply by 5.37 seconds with simulated networking,
versus about 0.2 seconds with simulation disabled. Longer combat playtesting remains necessary.

A ship flown by the simulation raises `WGCrewVirtualDockedEvent` when it docks for a Dock order, the
simulated counterpart of `WGPilotDockedEvent`.

An encounter ship's own passengers (`WGEncounterPassengerComponent`) are authorised aboard it whatever their faction, so a
crew never turns on what it carries, such as the Remade aboard a flesh ship.

The crew monitor lists only bodies that still hold a player's mind (#626): the player is in it, SSD, or dead and
watching as a ghost. NPCs of every kind drop off, and so do bodies a player has left for good, such as the old body after
a respawn or a mob they briefly controlled, which otherwise showed as "Unknown". `WGPlayerBodySystem.IsPlayerBody` makes
the check; one marked line in `SuitSensorSystem` skips the rest. The same change fixes the crew monitoring
server's timeout, which compared the seconds part of a reading's age instead of the whole age.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/NpcCrew/Commands/WGCrewCommand.Arena.cs`](Commands/WGCrewCommand.Arena.cs)
- [`Content.Server/_WG/NpcCrew/Commands/WGCrewCommand.cs`](Commands/WGCrewCommand.cs)
- [`Content.Server/_WG/NpcCrew/Components/Fire/WGCrewFireFighterComponent.cs`](Components/Fire/WGCrewFireFighterComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCaptainComponent.cs`](Components/WGCaptainComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewBartenderComponent.cs`](Components/WGCrewBartenderComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewChefComponent.cs`](Components/WGCrewChefComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewChefPantryComponent.cs`](Components/WGCrewChefPantryComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewChefServeSpotComponent.cs`](Components/WGCrewChefServeSpotComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewComponent.cs`](Components/WGCrewComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewEngineerComponent.cs`](Components/WGCrewEngineerComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewFoesComponent.cs`](Components/WGCrewFoesComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewGrabberComponent.cs`](Components/WGCrewGrabberComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewHuntedHullComponent.cs`](Components/WGCrewHuntedHullComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewMedicComponent.cs`](Components/WGCrewMedicComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewNonLethalComponent.cs`](Components/WGCrewNonLethalComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewOnSightComponent.cs`](Components/WGCrewOnSightComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewOutfitComponent.cs`](Components/WGCrewOutfitComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewPatrolOrdersComponent.cs`](Components/WGCrewPatrolOrdersComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewPestHunterComponent.cs`](Components/WGCrewPestHunterComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewPropertyComponent.cs`](Components/WGCrewPropertyComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewRadioComponent.cs`](Components/WGCrewRadioComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewRepairComponent.cs`](Components/WGCrewRepairComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewSeatComponent.cs`](Components/WGCrewSeatComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewSecurityComponent.cs`](Components/WGCrewSecurityComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewSeizedHullComponent.cs`](Components/WGCrewSeizedHullComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewShipFireComponent.cs`](Components/WGCrewShipFireComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewShipProfileComponent.cs`](Components/WGCrewShipProfileComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewShipTraitsComponent.cs`](Components/WGCrewShipTraitsComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewSpawnPointComponent.cs`](Components/WGCrewSpawnPointComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewSuitUpComponent.cs`](Components/WGCrewSuitUpComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewSurrenderedComponent.cs`](Components/WGCrewSurrenderedComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewTruceComponent.cs`](Components/WGCrewTruceComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewVirtualShipComponent.cs`](Components/WGCrewVirtualShipComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGCrewVoidKitComponent.cs`](Components/WGCrewVoidKitComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGGunnerDutyComponent.cs`](Components/WGGunnerDutyComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGGunnerPolicyComponent.cs`](Components/WGGunnerPolicyComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGHoldFireComponent.cs`](Components/WGHoldFireComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGPilotDutyComponent.cs`](Components/WGPilotDutyComponent.cs)
- [`Content.Server/_WG/NpcCrew/Components/WGRadioOperatorComponent.cs`](Components/WGRadioOperatorComponent.cs)
- [`Content.Server/_WG/NpcCrew/HTN/WGCrewAtStationsPrecondition.cs`](HTN/WGCrewAtStationsPrecondition.cs)
- [`Content.Server/_WG/NpcCrew/HTN/WGCrewDutyPrecondition.cs`](HTN/WGCrewDutyPrecondition.cs)
- [`Content.Server/_WG/NpcCrew/HTN/WGCrewRedressNodes.cs`](HTN/WGCrewRedressNodes.cs)
- [`Content.Server/_WG/NpcCrew/HTN/WGPickConsoleOperator.cs`](HTN/WGPickConsoleOperator.cs)
- [`Content.Server/_WG/NpcCrew/HTN/WGTakeConsoleOperator.cs`](HTN/WGTakeConsoleOperator.cs)
- [`Content.Server/_WG/NpcCrew/HTN/WGTargetOnHomeGridCon.cs`](HTN/WGTargetOnHomeGridCon.cs)
- [`Content.Server/_WG/NpcCrew/Systems/CarryingSystem.Crew.cs`](Systems/CarryingSystem.Crew.cs)
- [`Content.Server/_WG/NpcCrew/Systems/ExplosionSystem.CrewBlast.cs`](Systems/ExplosionSystem.CrewBlast.cs)
- [`Content.Server/_WG/NpcCrew/Systems/FireControlSystem.Crew.cs`](Systems/FireControlSystem.Crew.cs)
- [`Content.Server/_WG/NpcCrew/Systems/IWGCrewConsoleDuty.cs`](Systems/IWGCrewConsoleDuty.cs)
- [`Content.Server/_WG/NpcCrew/Systems/NuclearReactorSystem.NpcCrew.cs`](Systems/NuclearReactorSystem.NpcCrew.cs)
- [`Content.Server/_WG/NpcCrew/Systems/PointingSystem.NpcCrew.cs`](Systems/PointingSystem.NpcCrew.cs)
- [`Content.Server/_WG/NpcCrew/Systems/ShipSteeringSystem.Crew.cs`](Systems/ShipSteeringSystem.Crew.cs)
- [`Content.Server/_WG/NpcCrew/Systems/SpaceArtillerySystem.Crew.cs`](Systems/SpaceArtillerySystem.Crew.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCaptainSystem.cs`](Systems/WGCaptainSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewAccessSystem.cs`](Systems/WGCrewAccessSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewAlertSystem.cs`](Systems/WGCrewAlertSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewAlertSystem.Docked.cs`](Systems/WGCrewAlertSystem.Docked.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewAlertSystem.Mechs.cs`](Systems/WGCrewAlertSystem.Mechs.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewBartenderSystem.cs`](Systems/WGCrewBartenderSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewBartenderSystem.Orders.cs`](Systems/WGCrewBartenderSystem.Orders.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewChefSystem.cs`](Systems/WGCrewChefSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewCommsSystem.cs`](Systems/WGCrewCommsSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewConductSystem.Bodies.cs`](Systems/WGCrewConductSystem.Bodies.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewConductSystem.cs`](Systems/WGCrewConductSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewDowntimeSystem.cs`](Systems/WGCrewDowntimeSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewEngagementSystem.cs`](Systems/WGCrewEngagementSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewEscortSystem.cs`](Systems/WGCrewEscortSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewEvaSystem.cs`](Systems/WGCrewEvaSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewFireSystem.cs`](Systems/WGCrewFireSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewFriendlyFireSystem.cs`](Systems/WGCrewFriendlyFireSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewGrabberSystem.cs`](Systems/WGCrewGrabberSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewGrenadeSystem.cs`](Systems/WGCrewGrenadeSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewMedicSystem.Carry.cs`](Systems/WGCrewMedicSystem.Carry.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewMedicSystem.Cloning.cs`](Systems/WGCrewMedicSystem.Cloning.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewMedicSystem.cs`](Systems/WGCrewMedicSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewMedicSystem.SelfCare.cs`](Systems/WGCrewMedicSystem.SelfCare.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewMedicSystem.Surgery.cs`](Systems/WGCrewMedicSystem.Surgery.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewMedicSystem.Table.cs`](Systems/WGCrewMedicSystem.Table.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewMusterSystem.cs`](Systems/WGCrewMusterSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewNumobSystem.cs`](Systems/WGCrewNumobSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewObjectiveSystem.cs`](Systems/WGCrewObjectiveSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewObjectiveSystem.Virtual.cs`](Systems/WGCrewObjectiveSystem.Virtual.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewOutfitSystem.cs`](Systems/WGCrewOutfitSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewPestSystem.cs`](Systems/WGCrewPestSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewPlannerSystem.cs`](Systems/WGCrewPlannerSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewRallySystem.cs`](Systems/WGCrewRallySystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewRammingSystem.cs`](Systems/WGCrewRammingSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewReadinessSystem.cs`](Systems/WGCrewReadinessSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewRoutineSystem.cs`](Systems/WGCrewRoutineSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewSeatSystem.cs`](Systems/WGCrewSeatSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewSecuritySystem.Challenge.cs`](Systems/WGCrewSecuritySystem.Challenge.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewSecuritySystem.cs`](Systems/WGCrewSecuritySystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewSetupSystem.cs`](Systems/WGCrewSetupSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewShieldProtectionSystem.cs`](Systems/WGCrewShieldProtectionSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewShipKitSystem.cs`](Systems/WGCrewShipKitSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewShipStatusSystem.cs`](Systems/WGCrewShipStatusSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewSleepSystem.cs`](Systems/WGCrewSleepSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewSparedSystem.cs`](Systems/WGCrewSparedSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewStandInSystem.cs`](Systems/WGCrewStandInSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewStealthSystem.cs`](Systems/WGCrewStealthSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewSystem.cs`](Systems/WGCrewSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewSystem.Panic.cs`](Systems/WGCrewSystem.Panic.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewTaskBoardSystem.cs`](Systems/WGCrewTaskBoardSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewUiDiagnosticsSystem.cs`](Systems/WGCrewUiDiagnosticsSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewWeaponSystem.Brace.cs`](Systems/WGCrewWeaponSystem.Brace.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewWeaponSystem.cs`](Systems/WGCrewWeaponSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewWeaponSystem.Engage.cs`](Systems/WGCrewWeaponSystem.Engage.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewWorkSystem.cs`](Systems/WGCrewWorkSystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewWorkSystem.Engineer.cs`](Systems/WGCrewWorkSystem.Engineer.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewWorkSystem.Repair.cs`](Systems/WGCrewWorkSystem.Repair.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGCrewWorkSystem.Standing.cs`](Systems/WGCrewWorkSystem.Standing.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGGunnerDutySystem.cs`](Systems/WGGunnerDutySystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGGunnerDutySystem.LineOfFire.cs`](Systems/WGGunnerDutySystem.LineOfFire.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGGunnerDutySystem.Mounts.cs`](Systems/WGGunnerDutySystem.Mounts.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGGunnerDutySystem.PointDefence.cs`](Systems/WGGunnerDutySystem.PointDefence.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGPilotDutySystem.cs`](Systems/WGPilotDutySystem.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGPilotDutySystem.Docking.cs`](Systems/WGPilotDutySystem.Docking.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGPilotDutySystem.Navigation.cs`](Systems/WGPilotDutySystem.Navigation.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGPilotDutySystem.Stance.cs`](Systems/WGPilotDutySystem.Stance.cs)
- [`Content.Server/_WG/NpcCrew/Systems/WGRadioOperatorSystem.cs`](Systems/WGRadioOperatorSystem.cs)
- [`Content.Server/_WG/NpcCrew/WGCrewEvents.cs`](WGCrewEvents.cs)
- [`Content.Server/_WG/NpcCrew/WGCrewSkills.cs`](WGCrewSkills.cs)
- [`Content.Server/_WG/NpcCrew/WGFireLine.cs`](WGFireLine.cs)
- [`Content.Server/_WG/NpcCrew/WGMissileThreat.cs`](WGMissileThreat.cs)
- [`Content.Server/_WG/NpcCrew/WGPlayerBodySystem.cs`](WGPlayerBodySystem.cs)

### Shared

- [`Content.Shared/_WG/NpcCrew/WGBodyToolSystem.cs`](../../../Content.Shared/_WG/NpcCrew/WGBodyToolSystem.cs)
- [`Content.Shared/_WG/NpcCrew/WGCompanyFamily.cs`](../../../Content.Shared/_WG/NpcCrew/WGCompanyFamily.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewDrinkPrototype.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewDrinkPrototype.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewEngagement.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewEngagement.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewLimits.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewLimits.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewMedicDoAfterEvent.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewMedicDoAfterEvent.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewNavigationProfilePrototype.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewNavigationProfilePrototype.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewNavigationSettings.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewNavigationSettings.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewProfilePrototype.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewProfilePrototype.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewRolePrototype.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewRolePrototype.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewSetupMessages.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewSetupMessages.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewShipKitPrototype.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewShipKitPrototype.cs)
- [`Content.Shared/_WG/NpcCrew/WGCrewWardrobePrototype.cs`](../../../Content.Shared/_WG/NpcCrew/WGCrewWardrobePrototype.cs)
- [`Content.Shared/_WG/NpcCrew/WGGunnerPolicy.cs`](../../../Content.Shared/_WG/NpcCrew/WGGunnerPolicy.cs)
- [`Content.Shared/_WG/NpcCrew/WGMedicalBedComponent.cs`](../../../Content.Shared/_WG/NpcCrew/WGMedicalBedComponent.cs)
- [`Content.Shared/_WG/NpcCrew/WGPilotOrder.cs`](../../../Content.Shared/_WG/NpcCrew/WGPilotOrder.cs)
- [`Content.Shared/_WG/NpcCrew/WGStripAttemptEvent.cs`](../../../Content.Shared/_WG/NpcCrew/WGStripAttemptEvent.cs)

### Client

- [`Content.Client/_WG/NpcCrew/ShuttleNavControl.NpcCrew.cs`](../../../Content.Client/_WG/NpcCrew/ShuttleNavControl.NpcCrew.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewSetupClientSystem.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewSetupClientSystem.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewSetupOverlay.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewSetupOverlay.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Creation.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Creation.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewSetupWindow.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewSetupWindow.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Navigation.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Navigation.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Objectives.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Objectives.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Refresh.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Refresh.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Settings.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewSetupWindow.Settings.cs)
- [`Content.Client/_WG/NpcCrew/WGCrewUiDiagnosticsSystem.cs`](../../../Content.Client/_WG/NpcCrew/WGCrewUiDiagnosticsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WarningShotLayTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WarningShotLayTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGBodyToolTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGBodyToolTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewBartenderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewBartenderTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewLifeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewLifeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewLifeTest.SharedJobs.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewLifeTest.SharedJobs.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewLifeTest.Upkeep.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewLifeTest.Upkeep.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewMedicTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewMedicTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewPostRangeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewPostRangeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewSidestepPruneTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewSidestepPruneTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewSuitHelmetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewSuitHelmetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewSurgeonTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewSurgeonTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Arena.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Arena.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.AuditCombat.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.AuditCombat.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.AuditNavigation.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.AuditNavigation.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.AuditRaid.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.AuditRaid.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.BatchCrew.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.BatchCrew.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.BoardingDevices.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.BoardingDevices.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.CaptainHold.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.CaptainHold.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.CaptainResume.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.CaptainResume.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Captives.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Captives.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Chef.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Chef.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Circle.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Circle.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.CombatFixes.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.CombatFixes.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Command.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Command.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ConsoleSeats.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ConsoleSeats.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.CrewFixes.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.CrewFixes.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.DockRetry.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.DockRetry.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Doors.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Doors.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.EscortHostility.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.EscortHostility.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.FireAndRepair.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.FireAndRepair.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Flight.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Flight.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.FlightFixes.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.FlightFixes.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ForeignHelm.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ForeignHelm.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.HoldFacing.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.HoldFacing.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.HullSwaps.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.HullSwaps.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.HunterSpeed.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.HunterSpeed.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ItemUse.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ItemUse.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Lapse.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Lapse.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.LineOfFire.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.LineOfFire.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.LostShip.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.LostShip.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Muster.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Muster.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Navigation.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Navigation.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.NavigationSettings.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.NavigationSettings.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Numob.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Numob.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.NumobBridge.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.NumobBridge.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Objectives.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Objectives.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.OnSight.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.OnSight.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.OwnKind.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.OwnKind.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Panic.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Panic.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.PirateAir.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.PirateAir.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.PointDefence.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.PointDefence.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.PryGiveUp.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.PryGiveUp.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.RadioSecurity.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.RadioSecurity.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Reload.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Reload.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Routines.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Routines.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SafetyTactics.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SafetyTactics.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Security.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Security.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Sensors.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Sensors.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ServerNavigationSettings.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ServerNavigationSettings.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Setup.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Setup.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupFixes.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupFixes.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupFocus.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupFocus.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupNestedMenus.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupNestedMenus.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupUi.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupUi.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupVerbMenu.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SetupVerbMenu.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ShieldAggro.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ShieldAggro.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ShipStatus.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.ShipStatus.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Shove.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Shove.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SingleBrain.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.SingleBrain.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Skill.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Skill.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Sleep.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Sleep.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Spared.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Spared.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Stations.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Stations.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Tactics.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Tactics.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Titles.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Titles.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Unmeant.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Unmeant.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Work.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Work.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Wreck.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTest.Wreck.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTree.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGCrewTree.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGNpcDownedShootingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGNpcDownedShootingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NpcCrew/WGPlayerBodyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NpcCrew/WGPlayerBodyTest.cs)

### Unit tests

- [`Content.Tests/_WG/NpcCrew/WGFireLineTest.cs`](../../../Content.Tests/_WG/NpcCrew/WGFireLineTest.cs)
- [`Content.Tests/_WG/NpcCrew/WGMissileThreatTest.cs`](../../../Content.Tests/_WG/NpcCrew/WGMissileThreatTest.cs)
- [`Content.Tests/_WG/NpcCrew/WGTurbineTrimTest.cs`](../../../Content.Tests/_WG/NpcCrew/WGTurbineTrimTest.cs)
- [`Content.Tests/_WG/NpcCrew/WGWarningShotTest.cs`](../../../Content.Tests/_WG/NpcCrew/WGWarningShotTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/NpcCrew/ai_factions.yml`](../../../Resources/Prototypes/_WG/NpcCrew/ai_factions.yml)
- [`Resources/Prototypes/_WG/NpcCrew/bartender.yml`](../../../Resources/Prototypes/_WG/NpcCrew/bartender.yml)
- [`Resources/Prototypes/_WG/NpcCrew/chef.yml`](../../../Resources/Prototypes/_WG/NpcCrew/chef.yml)
- [`Resources/Prototypes/_WG/NpcCrew/companies.yml`](../../../Resources/Prototypes/_WG/NpcCrew/companies.yml)
- [`Resources/Prototypes/_WG/NpcCrew/gear.yml`](../../../Resources/Prototypes/_WG/NpcCrew/gear.yml)
- [`Resources/Prototypes/_WG/NpcCrew/htn.yml`](../../../Resources/Prototypes/_WG/NpcCrew/htn.yml)
- [`Resources/Prototypes/_WG/NpcCrew/markers.yml`](../../../Resources/Prototypes/_WG/NpcCrew/markers.yml)
- [`Resources/Prototypes/_WG/NpcCrew/medics.yml`](../../../Resources/Prototypes/_WG/NpcCrew/medics.yml)
- [`Resources/Prototypes/_WG/NpcCrew/mobs.yml`](../../../Resources/Prototypes/_WG/NpcCrew/mobs.yml)
- [`Resources/Prototypes/_WG/NpcCrew/names.yml`](../../../Resources/Prototypes/_WG/NpcCrew/names.yml)
- [`Resources/Prototypes/_WG/NpcCrew/navigation.yml`](../../../Resources/Prototypes/_WG/NpcCrew/navigation.yml)
- [`Resources/Prototypes/_WG/NpcCrew/numob_family.yml`](../../../Resources/Prototypes/_WG/NpcCrew/numob_family.yml)
- [`Resources/Prototypes/_WG/NpcCrew/profiles.yml`](../../../Resources/Prototypes/_WG/NpcCrew/profiles.yml)
- [`Resources/Prototypes/_WG/NpcCrew/roles.yml`](../../../Resources/Prototypes/_WG/NpcCrew/roles.yml)
- [`Resources/Prototypes/_WG/NpcCrew/shelter.yml`](../../../Resources/Prototypes/_WG/NpcCrew/shelter.yml)
- [`Resources/Prototypes/_WG/NpcCrew/ship_kits.yml`](../../../Resources/Prototypes/_WG/NpcCrew/ship_kits.yml)
- [`Resources/Prototypes/_WG/NpcCrew/skills.yml`](../../../Resources/Prototypes/_WG/NpcCrew/skills.yml)
- [`Resources/Prototypes/_WG/NpcCrew/stores.yml`](../../../Resources/Prototypes/_WG/NpcCrew/stores.yml)
- [`Resources/Prototypes/_WG/NpcCrew/wardrobe.yml`](../../../Resources/Prototypes/_WG/NpcCrew/wardrobe.yml)
- [`Resources/Prototypes/_WG/NpcCrew/work.yml`](../../../Resources/Prototypes/_WG/NpcCrew/work.yml)

### Localization

- [`Resources/Locale/en-US/_WG/NpcCrew/bartender.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/bartender.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/challenge.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/challenge.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/chef.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/chef.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/companies.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/companies.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/crew.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/crew.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/medics.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/medics.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/navigation.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/navigation.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/radio-reports.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/radio-reports.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/setup.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/setup.ftl)
- [`Resources/Locale/en-US/_WG/NpcCrew/shelter-barks.ftl`](../../../Resources/Locale/en-US/_WG/NpcCrew/shelter-barks.ftl)

### Tools

- [`Tools/_WG/NpcCrew/Start-TestPair.ps1`](../../../Tools/_WG/NpcCrew/Start-TestPair.ps1)

### Docs

- [`Docs/_WG/NpcCrew/bartender.md`](../../../Docs/_WG/NpcCrew/bartender.md)
- [`Docs/_WG/NpcCrew/chef.md`](../../../Docs/_WG/NpcCrew/chef.md)
- [`Docs/_WG/NpcCrew/design.md`](../../../Docs/_WG/NpcCrew/design.md)
- [`Docs/_WG/NpcCrew/handoff.md`](../../../Docs/_WG/NpcCrew/handoff.md)
- [`Docs/_WG/NpcCrew/navigation.md`](../../../Docs/_WG/NpcCrew/navigation.md)
- [`Docs/_WG/NpcCrew/proposals/behaviour-review.md`](../../../Docs/_WG/NpcCrew/proposals/behaviour-review.md)
- [`Docs/_WG/NpcCrew/proposals/medical-audit.md`](../../../Docs/_WG/NpcCrew/proposals/medical-audit.md)

## Non-modular edits

- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs): Admin tags and battlegroup lines for NPC-crewed ships.
- [`Content.Client/Verbs/VerbSystem.cs`](../../../Content.Client/Verbs/VerbSystem.cs)
  - opt-in traces distinguish missing UI replies from stale player attachments.
  - trace the response after the active menu handles it.
- [`Content.Server/_Mono/FireControl/FireControlSystem.cs`](../../_Mono/FireControl/FireControlSystem.cs): distinguish NPC bursts from later manual fire.
- [`Content.Server/_Mono/NPC/HTN/ShipSteeringSystem.cs`](../../_Mono/NPC/HTN/ShipSteeringSystem.cs)
  - Escorts hold the leader's heading instead of the bearing to a nearby slot.
  - Keep destination-hull avoidance scoped to crew pilots.
  - Crewed ships avoid their orbit and escort targets as physical obstacles.
  - Identifies crew steering without changing other NPC navigation.
- [`Content.Server/_Mono/NPC/HTN/ShipTargetingSystem.cs`](../../_Mono/NPC/HTN/ShipTargetingSystem.cs)
  - preserve the controller for autonomous cannon damage.
  - carry the NPC controlling this burst; public so a gunner can lay part of the guns on a second target.
  - attribute crew bursts without changing the muzzle.
- [`Content.Server/_Mono/SpaceArtillery/SpaceArtillerySystem.cs`](../../_Mono/SpaceArtillery/SpaceArtillerySystem.cs): notify crew of damaging impacts from other ships.
- [`Content.Server/Construction/ConstructionSystem.Interactions.cs`](../../Construction/ConstructionSystem.Interactions.cs): another mob's body is no tool (WGBodyToolSystem), so leave the drag to the machine's own handlers
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.cs`](../../Explosion/EntitySystems/ExplosionSystem.cs)
  - whose allies the blast spares
  - blasts that spare different ships stay apart
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.Processing.cs`](../../Explosion/EntitySystems/ExplosionSystem.Processing.cs)
  - whose allies the blast spares
  - a crew's blast leaves an allied hull's floor alone and starts no fire there
  - a spared tile counts as blocked, so it keeps its floor and catches no fire
  - no heat on an allied hull
  - an ally inside something, and what he carries
  - a crew's blast spares its allies
  - a spared locker, listed only for who is inside
  - a spared locker is neither lit nor thrown
  - the crewman whose round or mine it is, whose allies it spares
- [`Content.Server/Medical/CrewMonitoring/CrewMonitoringServerSystem.cs`](../../Medical/CrewMonitoring/CrewMonitoringServerSystem.cs): the whole age, not its seconds part, which wrapped every minute and kept stale sensors (#626)
- [`Content.Server/Medical/SuitSensors/SuitSensorSystem.cs`](../../Medical/SuitSensors/SuitSensorSystem.cs): only bodies that still hold a player's mind show on the crew monitor (#626)
- [`Content.Server/NPC/Systems/NPCSteeringSystem.cs`](../../NPC/Systems/NPCSteeringSystem.cs): a mob that cannot move but is where it was going has arrived
- [`Content.Server/NPC/Systems/NPCSystem.cs`](../../NPC/Systems/NPCSystem.cs): a mob someone plays, such as a possessing admin, has no AI to wake
- [`Content.Server/Shuttles/Systems/ShuttleSystem.Impact.cs`](../../Shuttles/Systems/ShuttleSystem.Impact.cs): crews take a ramming for an attack
- [`Content.Server/Verbs/VerbSystem.cs`](../../Verbs/VerbSystem.cs): opt-in tracing for missing menu replies after ghosting.
- [`Content.Shared/_Onyx/Wounds/WoundDamageRoutingSystem.cs`](../../../Content.Shared/_Onyx/Wounds/WoundDamageRoutingSystem.cs): Lets crew damage scaling skip the routed inner passes.
- [`Content.Shared/Strip/SharedStrippableSystem.cs`](../../../Content.Shared/Strip/SharedStrippableSystem.cs): the one being stripped learns who is doing it
- [`Resources/Prototypes/Entities/Structures/Furniture/beds.yml`](../../../Resources/Prototypes/Entities/Structures/Furniture/beds.yml): NPC paramedics take patients to medical beds only
- [`Resources/Prototypes/Entities/Structures/Machines/stasisbed.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/stasisbed.yml): NPC paramedics take patients to medical beds only

<!-- WOLFGATE-GENERATED END -->
