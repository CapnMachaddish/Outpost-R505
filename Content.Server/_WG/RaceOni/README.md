# RaceOni

What Oni can do that other races can't: feats of strength, unarmed schools and a breath attack.

Oni fight with two empty hands, a school and a breath, and their strength shows in where people end up. No part of this adds a
damage bonus. This module is that, and what else an Oni's body is good for. Each part is a component on `WGOniBody`, a parent of
`MobOniBase`, so any mob can be given one. Shoulder load, one arm and holding a door change no damage, stamina or gun numbers.

`WGOniStrengthSystem` holds what the feats share: who can begin one, who can keep it up, and what it costs. It stops one
point of stamina short of a collapse.

## Shoulder load

Right-click a closed crate or locker and heave it onto the shoulder. That takes 3 seconds and both hands, leaves 60% of
the carrier's speed and costs 2 stamina a second. The carrier climbs railings and tables as usual. Dropping it puts it in
front of them, and a click on free floor within 1.5 tiles puts it there.

- The crate sits in a container of its own on the carrier (`WGShoulderingComponent.ContainerId`). It is one entity
  throughout, with everything in it. `SetDown` is the only way out, and `End` tidies up after any removal.
- It can't be opened by its carrier. Anything else that opens it puts it on the floor first.
- In the container it has no collision, so shots and blasts miss it and hit the carrier in full. The client makes it
  unclickable (`WGShoulderedVisualsSystem`), or a blow aimed at the carrier would land on the crate and do nothing.
- The carrier can't attack, shove or start a pull (`WGBothHandsSystem`). The same goes for someone holding a door.
- Refused with a reason: open, anchored, wider than a tile, in the `Bulk` weight class, dragged by someone else, freight
  of a contract or a bulk order (also a contract's goods inside), or anything `PullingSystem.CanPull` refuses.
- Someone inside, alive or not and however deep, is only noticed when the lift ends. The verb must not find people in hiding.
- It comes down on a shove, 15 damage in one tick (`WolfmedBodyHitEvent`), falling, cuffs, a seat, spent stamina, leaving
  the body or disconnecting, and before a gib.
- A carrier who goes into a container, a cryopod or another body, or is deleted, leaves it where they last stood. So does
  one who enters a portal, or is moved more than 4 tiles or to another map in one tick: portals, teleporters and vehicle
  hatches break a drag, so they don't take a crate either. Stairs and falls between levels do (`CEZLevelMapMoveEvent`), and so does a ship's jump.
- Cargo weight counts for the ship as before, because the crate is still on the grid.
- The client draws the crate's own sprite higher and over the carrier (`WGShoulderedVisualsSystem`).

## One arm

An Oni who weighs at least 1.4 times as much as someone can choose to carry them on one arm, at 90% of the usual carrying
speed. A stock Oni weighs 1.7 times a stock human, just short of the 1.75 where the CharacterSize module uses one arm by
itself. It is the usual carry underneath (`CarryingSystem.OneArm.cs`), and the choice lasts for that carry.

## Hold the door

Right-click a fire shutter. After 2 seconds it goes up, the Oni steps under it, and it stays
open while they stand in the gap. It takes both hands and 3 stamina a second, about 40 seconds from full, and then 20 seconds of rest.

- The hold is on the door (`WGHeldDoorComponent`), which cancels `BeforeDoorClosedEvent` and checks its holders every
  tick. So it ends when a holder is shoved, falls, steps away or stops existing, and when the door is destroyed, loses
  its floor or is welded.
- An airlock is pried open instead, with both hands, no stamina and no rest: `PryTime` (1 second) without power, and then it
  stays open, `PoweredPryTime` (9 seconds, as the jaws of life take) with power, and then its motor shuts it as usual. It needs no access.
- Only doors bare hands can pry when dead (`PryUnpowered`), and only if `BeforePryEvent` lets a crowbar through, or for a powered
  airlock the jaws of life. That includes a fire shutter that has power or holds back pressure. Welds, bolts and blast doors are refused.
- A doorway with anything else solid fixed in it is refused, at the start and on every tick. Many shutters share a tile
  with an airlock, and reaching for a wall mount ignores what else is on its tile.
- The holder is only moved into the gap when the straight way there is clear for a body (`CanWalkTo`).
- Two can hold one door. It comes down when the last lets go.
- A door that was down, or tried to shut meanwhile, comes down afterwards, once nobody is in the gap
  (`WGDoorComingDownComponent`).
- The door is open like any other, so air goes through.

## Living tripod

The Plant Feet action with a long gun in both hands. After 1.5 seconds the Oni is `WGPlantedComponent`: they can't walk,
guard, dodge, swing or pull, and their gun spread factor is 1.5 where it was 4. Getting up takes 1 second.

- `WGOniAimSystem` works out the one factor in force and writes it to `PlayerAccuracyModifierComponent`. Being planted and
  being drunk both go through it, so nothing multiplies the spread a second time.
- They turn at 90 degrees a second (`WGTripodRulesSystem.Update`) and only fire within 30 degrees of where they face. Anything
  else that would turn them at once is refused.
- A shove counts when it is tried (`DisarmAttemptEvent`), and so does a xeno's tackle (`CMDisarmEvent`). So does a heavy blow that lands. Either ends it, and the next try has
  to wait 10 seconds. Losing the gun, falling, being pulled or pushed off the spot, floating or logging out end it too.
- The client draws an anchor over them. Examining them says it as well.
- An offer to one friend with a long gun of their own goes through `PlayerAsk`. While it rests there (`WGRestedGunComponent`)
  the gun kicks half as much and the friend can't walk. Each of the two is checked by itself every tick.
- A machine gun is anything that comes from `BaseWeaponLightMachineGun` or `BaseWeaponHeavyMachineGun`. An Oni keeps half of its
  slowdown (`WGHeavyGunnerComponent`).

## Open hands

With both hands empty a punch does 11 where it did 5.5, the Oni's own tenth included, and a bare guard costs the same as one with a weapon. A grip on
somebody counts as empty. Gloves that are a weapon don't.


### Schools

`WGHandSchoolsComponent` holds the round of modes the attack mode key goes through with both hands empty: Plain Hands and two of
Mountain, River and Bell (`open_hands.yml`). A player picks theirs as traits, two points in a category of their own. What is
left open is filled with Mountain and River. With anything in either hand only Plain Hands is left.

- Right-click with bare hands shoves. Only a mode with `bareHanded` winds up a heavy blow on that key
  (`WGMeleeCombatSystem.FistsWindUp`, read by the client's melee system).
- A change of stance takes a second. Until then there is no ring, no heavy blow and nothing else the school gives.
- Mountain pushes someone back 2 tiles on their feet, guard or no guard, and does no damage. A shove on the Oni fails, and they
  can't dodge. A xeno's tackle still works on them.
- River catches the arm when the Oni parries a light blow: the attacker is held, and turned past to the other side if there is
  room. Its heavy blow throws whoever is held, the way the Oni faces, for 20 stamina. It does nothing without somebody held.
- Bell's heavy blow winds up in a second, takes twice what a guard usually pays and can't be deflected. It does half damage to a body. Light punches
  are the same in every school.
- `WGStanceOverlay` draws the ring on the floor: corners, a wave or a bell's mouth.

`WGPersonMoveSystem` moves people for every part of this module. It settles where they stop before they leave: short of the
first solid thing on three lines a body wide, and short of the last floor before space, a chasm or lava. Whoever slides past
that spot is put back on it. For 6 seconds nobody can move them again, by any of these moves (`WGMovedAsideComponent`, on the one
who was moved). `WGMoveRulesSystem` says who can be moved, on the server and on clients. Its
`MayLayHandsOn` comes first and is what a sweep, a trip and two palms ask too: an ordinary shove and an ordinary blow by that
Oni on that person would both have to go through. So nothing works by a pacified Oni, or on someone whose stance or suit refuses
shoves. Someone cuffed can be shoved, so they can be swept and tripped too. Moving someone has more rules: nobody cuffed, asleep, critical, Downed or
carried, nobody in someone else's grip, and nobody at all by a pacified Oni. A catch counts as a move too, and only the same
Oni's throw can follow it. Nobody is moved in zero gravity, out of a seat, or at more than 1.5 times the Oni's weight. Someone who isn't
in a fight (`WGMeleeCombatSystem.IsFighting`) is pushed one tile at most and never thrown.

## Kata

Three moves in order, each within 4 seconds of the last, with both hands empty. The third becomes something else. A character
knows three of four, picked as traits like the schools.

| Kata | Steps | End |
|---|---|---|
| Put Away | light, light, heavy key | into the open locker or crate behind them, which shuts and opens again from the inside after a second |
| Change Places | light, dodge, light | the two swap spots |
| Hang Up the Coat | parry, light, heavy key | on the wall behind them for 3 seconds; they can shoot and guard, and each press of a movement key takes 0.25 seconds off |
| Sweep | heavy, light, dodge | everyone standing within 1.25 tiles without a guard up sits down for a second |

- `WGMeleeCombatSystem.Kata.cs` reports landed blows, parries and dodges to `WGKataSystem`. That runs on the server and on the
  client that made the move, so the dots over the head light up at once. `WGKataMovesSystem` does the end on the server.
- The last step costs 15 stamina and does no damage. If it can't be done here, the key or the blow does what it always does.
- A parry, a dodge that slips the blow, 4 seconds or a move on someone else clears the steps.
- Put Away and Hang Up the Coat need the target within 1.5 tiles, with a clear way.
- It only ends on someone in a fight or holding a weapon, never twice in 30 seconds with the same kata, and the first three
  also wait out the 6 seconds after any other move that puts people somewhere else.

## Two palms

A tap of the guard key with both hands empty, in the last fifth of a heavy blow's windup, catches the weapon. `GuardKey` raises
`WGGuardTapEvent` before it raises guard, and `WGTwoPalmsSystem` takes the key if there is a blade to catch. Otherwise it is an
ordinary guard, which a feint catches as it always does.

- Both are locked (`WGPalmLockComponent`) for up to 3 seconds and pull by clicking. A pull is worth more with more stamina left. A
  lead of 8 pulls ends it early. Someone without a player pulls five times a second.
- Leaving combat mode or lying down loses the pull. Neither can dodge, guard or wind up meanwhile.
- Won, the weapon goes to the Oni's hand, and a second tap within 2 seconds tosses it 2 tiles behind them. Lost, or parted by
  anyone's blow, it stays where it is. It costs 15 stamina and has a wait of 10 seconds.
- Guns, fists and weapons that can't be taken off their owner can't be caught. A weapon that does heat burns each palm for 5.

## Drunken school

While `WGSakeStateComponent.Drunk` holds, `WGHandSchoolsSystem.SetDrunk` adds `WGMeleeModeDrunk` to the round.

- Its heavy blow is an ordinary punch that lands 42 degrees to one side. The telegraph shows a wedge on both sides, and only the
  real one has the rings. The side comes from the moment the windup began (`SplitOffset`), so the client and server agree.
- Dodges drift by 25 degrees. A dodge standing still is a fall: 15 stamina, a second on the floor, and blows miss for 0.7
  seconds. A click from there trips whoever is closest, unless they guard. It counts as a Sweep for the 30 seconds.

## Horns first

The Horns First action: a second with the head down, then up to 7 tiles straight ahead for 30 stamina, once every 20 seconds.

- The lane is settled when the head goes down, and everyone sees exactly that lane (`WGChargeLaneOverlay`). It ends short of
  space, chasms and lava. The Oni can't turn, strike or shoot until it is over.
- Only someone whose middle is within the painted lane, with nothing in between, is hit. A pacified Oni can't charge.
- The first person in combat mode in the lane takes 12 Blunt and is sent ahead of the horns to the end, on their feet. A dodge
  slips it. Someone who isn't fighting is moved one tile to the side.
- With something solid at the end the horns are stuck (`WGHornsStuckComponent`): 3 seconds in place and exposed. Someone behind
  the Oni can hold them 2 seconds longer, once, with a click of an empty hand or a shove.

## Stand behind me

`WGGuardianComponent` lets a raised guard cover the nearest person behind it, up to 1.25 tiles from middle to middle. A blow
that person's own guard doesn't meet is stopped by the Oni's, if the Oni faces the attacker.

- People only, no animals, and nobody who traded a blow, a shot or a shove with the Oni in the last minute (`WGGrudgeSystem`).
- It pays what `MeleeCombat` charges for a blow on the Oni (`GuardCost` and `HoldGuard`). One sweep that reaches both costs once.
- No parry comes of it. When the guard breaks, both are exposed and the blow lands.
- It stops melee only. Shots and thrown things are up to a shield.

## Breath

`WGOniBreathComponent` counts the breaths an Oni has gathered, up to 3. Other feats use two calls on `WGOniBreathSystem` and
nothing else: `Count(uid)`, and `TrySpend(uid, count)`, which takes all of them or none. Both are safe for any body.
`WGOniBreathChangedEvent` is raised on the Oni whenever the number changes.

- The Sit Still action (`WGSittingStillSystem`) puts combat mode off and gathers one every 8 seconds. A hit, a shove, a tackle
  or a step ends it and the breath under way is lost. None comes while the Oni is drunk at all.
- They fade 10 minutes after the last was gathered. A flame over the shoulders shows each one.
- Let a Breath Go, once every 6 seconds: on their feet, no hit breaks the next heavy blow within 8 seconds. On the floor, a
  knockdown is over. It does nothing for a body that is stunned or too hurt to stand.
- Thunder Clap, with empty hands: puts out burning people, things and tiles within 3 tiles and clears smoke, not through walls.
  Foam stays.
- Whoever stays put beside a sitting Oni for a minute, out of combat mode, stops shaking and stuttering and gets 10 comfort. It
  does the same person good again after 10 minutes, whether or not the Oni got up in between.
- `Tools/_WG/RaceOni/signs.py` draws the flame, the ripples and the kata dots.

## Club and war bow

Both are in the construction menu for an Oni only (`WGOniArmsComponent`). Only an Oni can take them in both hands.

| | Made from | Blunt in two hands |
|---|---|---|
| Wooden kanabo | 4 planks | 15.4 |
| Banded kanabo | the wooden one and 5 steel | 22 |
| Studded kanabo | the banded one and 2 plasteel | 29.7 |

- That is what an Oni hits for, with the tenth they do more in melee. In anyone else's single hand each does 12. They swing 0.75 times a second and reach 1.75. They go on the back or in a deposit box and in no other bag.
- The war bow takes 15 planks and 5 cloth, shoots once every 1.7 seconds and has no spread. It gives an arrow 1.6 times its
  damage for that one shot (`WGWarArrowComponent`).
- Nothing takes them apart again, and they sell for less than what goes into them.

## Shared gourd

A trinket in the loadout of every Oni. Sake in the gourd turns into `WGGourdSake`, which is as strong as before.

- An Oni who is drunk (`WGDrugPhase.Heavy` or more) and has had gourd sake since they were last sober gets a painkiller dose of
  20. It has the analgesic's own key, so a pill and the sake are one dose. A longer dose from a pill is left alone.
- While drunk their spread factor is doubled and a swing costs a quarter more. Then they catch no breath in a fight for 3 minutes.
- The gourd counts how long its sake has been left (`WGSakeGourdComponent.Age`). Topping it up makes it younger. Age changes
  the description and the comfort of a cup.
- A cup for someone else goes through `PlayerAsk`. Both stay within 3 tiles, out of combat mode and unhurt for a minute.
  Then they feel it for 30 minutes when the other goes down, through `DownedFriend`. One host has up to 4 guests at a time. Each
  can leave with a verb on themselves, and all of it is tied to the players.

## Call them out

Arm wrestling with whoever is beside the Oni. The other has 15 seconds to accept (`PlayerAsk`). `WGArmWrestlingSystem` plays the
game on the server from nothing but whether each player is pushing, and the client runs the same steps ahead of it. The band
is the same for both.

- It takes 20 seconds and 30 stamina each. Combat mode, a hit, a shove or a step away calls it off, and nobody wins.
- Closing the window gives up. The winner gets a line in chat and 5 comfort.
- Two players who finished a game can't have another for 10 minutes, whoever won. That is only said when the other's face is
  bare. Letting go before it starts calls it off and wins nobody anything.

## Feast

The Call a Feast action beside a table, for 3 minutes and once every 30 per player. A home-cooked dish finished within 4
tiles of the table, with nothing in the way, lasts half as long again and gives the comfort of a shared meal.

- It counts once the host has finished two dishes. Dishes that guests finished before that are made good then.
- Up to 6 guests. More dishes don't add up: each lasts until 1.5 times its own time after it was finished.
- The host then walks at 90% speed for 5 minutes. It ends when the table goes, or when the host leaves or can't go on.
- Only dishes with `WGMealComponent` count, so packaged food doesn't, and neither do soups and cups.

## Feats for the crew

`WGOniFeatComponent` is on everyone who takes part in one of these, on either side. It keeps them from fighting, shooting,
throwing and using things, optionally from walking, and lets them click one partner. `WGOniFeatSystem` runs on both sides, and a
body is only ever in one feat. The client draws its sign over the head (`WGOniFeatSignSystem`). The components of all five are on
`WGOniFeatBody` (`feats.yml`), a parent of `WGOniBody`.

### Hold on (`HoldOn`)

An action takes hold of the deck in a second. Up to three people click the Oni and hang on, and let go with their alert.

- `WGHoldOnSystem.TryEndure` is asked by whatever moves people on a deck: crashes, FTL jumps, planet hops, hard landings and
  space wind. The first of a group that a jolt reaches pays for all: 15 stamina a person, the Oni counted, else a breath.
- The admin ship smite doesn't ask. It throws them like anyone else.
- A crash is paid for a second at a time and wind for five. A bump too light to knock anyone down is free.
- Damage is never stopped, and nothing else that moves people asks.

### The ring (`Ring`)

A call draws the ring (3 seconds) and asks through `PlayerAsk`, with one alert for each forfeit. Then come the bows, the bell and
up to 90 seconds.

- `WGMeleeCombatSystem.TryBoutBlow` takes a blow that got past every defence, before the melee system does anything with it, if it
  comes from the opponent with bare hands or a `WGOniTrainingWeapon`. It costs what a guard would pay. Nothing else is touched.
- `DamageChangedEvent` with anybody's name on it, an outsider's shove, grip, push or stamina damage, a stun that didn't follow from the
  opponent's own blow or shove, sleep, or anything else in hand calls it off.
- A call that nobody answers can't be repeated on the same person for a minute. Others only see a call that was heard.
- The blows of the two stay harmless for 2 seconds after it is decided, and not at all after it is called off.
- An Oni against anyone else is `Handicapped`: light blows only, no shove, no school and no kata.
- The wait of 10 minutes is kept by player, and only told to a caller whose opponent shows their own face.
- `WGOniForfeitSystem` has what is owed. A title goes through the rules of `JobContractor` titles and
  `wg.custom_items.blocked_words`, is logged, and can be taken off by its wearer (alert) or an admin (right-click). A title and the
  mark of a refusal don't show on someone who hides who they are.

### Throw me (`ThrowMe`)

`WGOniThrowSystem` asks, lifts and aims. `WGOniFlightSystem` works out the way and flies it.

- The client sends where the right mouse button points. The server works out the landing every tick and shows it to everyone.
- The way stops short of anything a flying body can't pass, and ends on a tile with a floor, room and no chasm or lava. Whoever comes
  down within 2 tiles of it, with nothing in between, is put on it.
- Someone who carries a person or a crate can't be lifted. What they drag stays behind.
- In the air the body loses `MidImpassable` and `LowImpassable` from its masks, never more, and gets them back on landing or when
  `WGOniFlownComponent` goes.
- Over any tile without a floor, or to a deck without gravity, the friend is asked again, with a word on their suit and air.

### The door comes too (`TornDoor`)

The airlock never leaves. It gets `WGOniDoorlessComponent`, which cancels `BeforeDoorClosedEvent`, and stays anchored with its name,
access and wires. So ship records and saves are unchanged. The component isn't saved, and neither is `WGOniTornDoor`: a ship that is
stored and called back has its door.

- What a crowbar can't open can't be torn out (`WGHoldDoorSystem.Refusal`). Nor can docking ports, doors wider than a tile,
  anything with godmode or `NoDeconstruct`, and anything on a grid with `GridGodMode`, `GridRaider` or `ProtectedGrid`. Wrecks and
  rocks (`GCAbleObject`) carry the last one too and are fair game. Both ends are logged.
- The torn door fits only its own frame, is worth nothing and leaves nothing behind when it breaks. Steel makes a new one, and then
  the old one fits nowhere.
- `WGOniDoorBearerSystem` moves damage that comes from the front 90 degrees into the door, all of it, without the share an Oni's skin
  would have stopped. Damage with no direction, such as a blast
  or burning ground, passes it by. Stamina damage from shots, batons and thrown things goes the same way, at half a point of damage each.
- On the floor it faces one edge of its tile. `WGOniTornDoorRulesSystem` lets thrown things over, and the shots of whoever is right
  behind it.

### Across the gap (`Span`)

An Oni on the edge of one grid takes hold of the nearest free tile of another. A `WGOniArms` rope from the Tether module joins
them: it does nothing until the hulls part, then pulls with less than a small shuttle's engines.

- It ends when either ship thrusts, turns under power or jumps, when they pass each other faster than 1.5 tiles a second, when the
  gap grows by 0.8 tiles, after 45 seconds, or when the stamina is gone.
- Handing across moves a person by `SetCoordinates`, so both legs of the way are checked for a body first, at the start and at the end.
- At 3 stamina a second a rested Oni lasts about 40 seconds, so the stamina runs out before the 45 second limit does.
- Of the two hulls the lighter can weigh 2500 at most. Neither can be a protected station or depot; a wreck can.
- Both hulls can't be held again by any Oni for 30 seconds (`WGOniLooseHullComponent`).
- Nobody crosses who didn't click for themselves: not in someone's arms, on their back, or in or on what they drag.
<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceOni/Breath/WGLetBreathGoSystem.cs`](Breath/WGLetBreathGoSystem.cs)
- [`Content.Server/_WG/RaceOni/Breath/WGSittingStillSystem.cs`](Breath/WGSittingStillSystem.cs)
- [`Content.Server/_WG/RaceOni/Challenge/WGArmWrestleSystem.cs`](Challenge/WGArmWrestleSystem.cs)
- [`Content.Server/_WG/RaceOni/DrunkenSchool/WGDrunkenSchoolSystem.cs`](DrunkenSchool/WGDrunkenSchoolSystem.cs)
- [`Content.Server/_WG/RaceOni/Feast/WGFeastSystem.cs`](Feast/WGFeastSystem.cs)
- [`Content.Server/_WG/RaceOni/HoldDoor/WGDoorComingDownComponent.cs`](HoldDoor/WGDoorComingDownComponent.cs)
- [`Content.Server/_WG/RaceOni/HoldDoor/WGHoldDoorSystem.cs`](HoldDoor/WGHoldDoorSystem.cs)
- [`Content.Server/_WG/RaceOni/HoldOn/AtmosphereSystem.HoldOn.cs`](HoldOn/AtmosphereSystem.HoldOn.cs)
- [`Content.Server/_WG/RaceOni/HoldOn/ShuttleSystem.HoldOn.cs`](HoldOn/ShuttleSystem.HoldOn.cs)
- [`Content.Server/_WG/RaceOni/HoldOn/WGHoldOnSystem.cs`](HoldOn/WGHoldOnSystem.cs)
- [`Content.Server/_WG/RaceOni/HoldOn/WGOniAnchoredComponent.cs`](HoldOn/WGOniAnchoredComponent.cs)
- [`Content.Server/_WG/RaceOni/Horns/WGHornsSystem.cs`](Horns/WGHornsSystem.cs)
- [`Content.Server/_WG/RaceOni/Kata/WGKataMovesSystem.cs`](Kata/WGKataMovesSystem.cs)
- [`Content.Server/_WG/RaceOni/OneArm/CarryingSystem.OneArm.cs`](OneArm/CarryingSystem.OneArm.cs)
- [`Content.Server/_WG/RaceOni/OneArm/WGOneArmCarrySystem.cs`](OneArm/WGOneArmCarrySystem.cs)
- [`Content.Server/_WG/RaceOni/OneArm/WGOnOneArmComponent.cs`](OneArm/WGOnOneArmComponent.cs)
- [`Content.Server/_WG/RaceOni/OpenHands/WGPersonMoveSystem.cs`](OpenHands/WGPersonMoveSystem.cs)
- [`Content.Server/_WG/RaceOni/OpenHands/WGSchoolMovesSystem.cs`](OpenHands/WGSchoolMovesSystem.cs)
- [`Content.Server/_WG/RaceOni/Ring/WGOniForfeitComponents.cs`](Ring/WGOniForfeitComponents.cs)
- [`Content.Server/_WG/RaceOni/Ring/WGOniForfeitSystem.cs`](Ring/WGOniForfeitSystem.cs)
- [`Content.Server/_WG/RaceOni/Ring/WGOniRingSystem.cs`](Ring/WGOniRingSystem.cs)
- [`Content.Server/_WG/RaceOni/SharedGourd/WGGourdComponents.cs`](SharedGourd/WGGourdComponents.cs)
- [`Content.Server/_WG/RaceOni/SharedGourd/WGSakeSystem.cs`](SharedGourd/WGSakeSystem.cs)
- [`Content.Server/_WG/RaceOni/SharedGourd/WGSharedGourdSystem.cs`](SharedGourd/WGSharedGourdSystem.cs)
- [`Content.Server/_WG/RaceOni/ShoulderLoad/WGShoulderLoadSystem.cs`](ShoulderLoad/WGShoulderLoadSystem.cs)
- [`Content.Server/_WG/RaceOni/ShoulderLoad/WGShoulderLoadSystem.Drops.cs`](ShoulderLoad/WGShoulderLoadSystem.Drops.cs)
- [`Content.Server/_WG/RaceOni/Span/WGOniSpanComponents.cs`](Span/WGOniSpanComponents.cs)
- [`Content.Server/_WG/RaceOni/Span/WGOniSpanSystem.cs`](Span/WGOniSpanSystem.cs)
- [`Content.Server/_WG/RaceOni/StandBehind/WGGrudgeSystem.cs`](StandBehind/WGGrudgeSystem.cs)
- [`Content.Server/_WG/RaceOni/ThrowMe/WGOniFlightSystem.cs`](ThrowMe/WGOniFlightSystem.cs)
- [`Content.Server/_WG/RaceOni/ThrowMe/WGOniThrowSystem.cs`](ThrowMe/WGOniThrowSystem.cs)
- [`Content.Server/_WG/RaceOni/TornDoor/WGOniDoorBearerSystem.cs`](TornDoor/WGOniDoorBearerSystem.cs)
- [`Content.Server/_WG/RaceOni/TornDoor/WGOniTearDoorSystem.cs`](TornDoor/WGOniTearDoorSystem.cs)
- [`Content.Server/_WG/RaceOni/Tripod/WGTripodSystem.cs`](Tripod/WGTripodSystem.cs)
- [`Content.Server/_WG/RaceOni/TwoPalms/WGTwoPalmsSystem.cs`](TwoPalms/WGTwoPalmsSystem.cs)
- [`Content.Server/_WG/RaceOni/Weapons/WGOniClubWorkSystem.cs`](Weapons/WGOniClubWorkSystem.cs)
- [`Content.Server/_WG/RaceOni/Weapons/WGWarBowSystem.cs`](Weapons/WGWarBowSystem.cs)
- [`Content.Server/_WG/RaceOni/WGOniStrengthSystem.cs`](WGOniStrengthSystem.cs)

### Shared

- [`Content.Shared/_WG/RaceOni/Aim/WGOniAimComponent.cs`](../../../Content.Shared/_WG/RaceOni/Aim/WGOniAimComponent.cs)
- [`Content.Shared/_WG/RaceOni/Aim/WGOniAimSystem.cs`](../../../Content.Shared/_WG/RaceOni/Aim/WGOniAimSystem.cs)
- [`Content.Shared/_WG/RaceOni/Breath/WGMeleeCombatSystem.Steady.cs`](../../../Content.Shared/_WG/RaceOni/Breath/WGMeleeCombatSystem.Steady.cs)
- [`Content.Shared/_WG/RaceOni/Breath/WGOniBreathComponent.cs`](../../../Content.Shared/_WG/RaceOni/Breath/WGOniBreathComponent.cs)
- [`Content.Shared/_WG/RaceOni/Breath/WGOniBreathSystem.cs`](../../../Content.Shared/_WG/RaceOni/Breath/WGOniBreathSystem.cs)
- [`Content.Shared/_WG/RaceOni/Breath/WGSittingRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/Breath/WGSittingRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/Challenge/WGArmWrestlerComponent.cs`](../../../Content.Shared/_WG/RaceOni/Challenge/WGArmWrestlerComponent.cs)
- [`Content.Shared/_WG/RaceOni/Challenge/WGArmWrestlingComponent.cs`](../../../Content.Shared/_WG/RaceOni/Challenge/WGArmWrestlingComponent.cs)
- [`Content.Shared/_WG/RaceOni/Challenge/WGArmWrestlingSystem.cs`](../../../Content.Shared/_WG/RaceOni/Challenge/WGArmWrestlingSystem.cs)
- [`Content.Shared/_WG/RaceOni/DrunkenSchool/WGFellFlatComponent.cs`](../../../Content.Shared/_WG/RaceOni/DrunkenSchool/WGFellFlatComponent.cs)
- [`Content.Shared/_WG/RaceOni/DrunkenSchool/WGMeleeCombatSystem.Sway.cs`](../../../Content.Shared/_WG/RaceOni/DrunkenSchool/WGMeleeCombatSystem.Sway.cs)
- [`Content.Shared/_WG/RaceOni/Feast/WGFeastHostComponent.cs`](../../../Content.Shared/_WG/RaceOni/Feast/WGFeastHostComponent.cs)
- [`Content.Shared/_WG/RaceOni/Feast/WGStuffedSystem.cs`](../../../Content.Shared/_WG/RaceOni/Feast/WGStuffedSystem.cs)
- [`Content.Shared/_WG/RaceOni/Feats/WGOniFeatComponent.cs`](../../../Content.Shared/_WG/RaceOni/Feats/WGOniFeatComponent.cs)
- [`Content.Shared/_WG/RaceOni/Feats/WGOniFeatSystem.cs`](../../../Content.Shared/_WG/RaceOni/Feats/WGOniFeatSystem.cs)
- [`Content.Shared/_WG/RaceOni/HoldDoor/WGDoorHolderComponent.cs`](../../../Content.Shared/_WG/RaceOni/HoldDoor/WGDoorHolderComponent.cs)
- [`Content.Shared/_WG/RaceOni/HoldDoor/WGHeldDoorComponent.cs`](../../../Content.Shared/_WG/RaceOni/HoldDoor/WGHeldDoorComponent.cs)
- [`Content.Shared/_WG/RaceOni/HoldDoor/WGHeldDoorSystem.cs`](../../../Content.Shared/_WG/RaceOni/HoldDoor/WGHeldDoorSystem.cs)
- [`Content.Shared/_WG/RaceOni/HoldDoor/WGHoldingDoorComponent.cs`](../../../Content.Shared/_WG/RaceOni/HoldDoor/WGHoldingDoorComponent.cs)
- [`Content.Shared/_WG/RaceOni/HoldDoor/WGRaiseDoorDoAfterEvent.cs`](../../../Content.Shared/_WG/RaceOni/HoldDoor/WGRaiseDoorDoAfterEvent.cs)
- [`Content.Shared/_WG/RaceOni/HoldOn/WGOniAnchorComponent.cs`](../../../Content.Shared/_WG/RaceOni/HoldOn/WGOniAnchorComponent.cs)
- [`Content.Shared/_WG/RaceOni/Horns/WGHornsComponents.cs`](../../../Content.Shared/_WG/RaceOni/Horns/WGHornsComponents.cs)
- [`Content.Shared/_WG/RaceOni/Horns/WGHornsRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/Horns/WGHornsRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/Kata/WGHungUpRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/Kata/WGHungUpRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/Kata/WGKataComponents.cs`](../../../Content.Shared/_WG/RaceOni/Kata/WGKataComponents.cs)
- [`Content.Shared/_WG/RaceOni/Kata/WGKataSystem.cs`](../../../Content.Shared/_WG/RaceOni/Kata/WGKataSystem.cs)
- [`Content.Shared/_WG/RaceOni/Kata/WGMeleeCombatSystem.Kata.cs`](../../../Content.Shared/_WG/RaceOni/Kata/WGMeleeCombatSystem.Kata.cs)
- [`Content.Shared/_WG/RaceOni/OneArm/WGOneArmCarrierComponent.cs`](../../../Content.Shared/_WG/RaceOni/OneArm/WGOneArmCarrierComponent.cs)
- [`Content.Shared/_WG/RaceOni/OpenHands/WGHandSchoolsComponent.cs`](../../../Content.Shared/_WG/RaceOni/OpenHands/WGHandSchoolsComponent.cs)
- [`Content.Shared/_WG/RaceOni/OpenHands/WGHandSchoolsSystem.cs`](../../../Content.Shared/_WG/RaceOni/OpenHands/WGHandSchoolsSystem.cs)
- [`Content.Shared/_WG/RaceOni/OpenHands/WGMeleeCombatSystem.OpenHands.cs`](../../../Content.Shared/_WG/RaceOni/OpenHands/WGMeleeCombatSystem.OpenHands.cs)
- [`Content.Shared/_WG/RaceOni/OpenHands/WGMovedAsideComponent.cs`](../../../Content.Shared/_WG/RaceOni/OpenHands/WGMovedAsideComponent.cs)
- [`Content.Shared/_WG/RaceOni/OpenHands/WGMoveRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/OpenHands/WGMoveRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/OpenHands/WGOpenHandsComponent.cs`](../../../Content.Shared/_WG/RaceOni/OpenHands/WGOpenHandsComponent.cs)
- [`Content.Shared/_WG/RaceOni/OpenHands/WGOpenHandsSystem.cs`](../../../Content.Shared/_WG/RaceOni/OpenHands/WGOpenHandsSystem.cs)
- [`Content.Shared/_WG/RaceOni/Ring/WGMeleeCombatSystem.Ring.cs`](../../../Content.Shared/_WG/RaceOni/Ring/WGMeleeCombatSystem.Ring.cs)
- [`Content.Shared/_WG/RaceOni/Ring/WGOniRingComponents.cs`](../../../Content.Shared/_WG/RaceOni/Ring/WGOniRingComponents.cs)
- [`Content.Shared/_WG/RaceOni/Ring/WGOniRingRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/Ring/WGOniRingRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/SharedGourd/WGGourdSakeEffect.cs`](../../../Content.Shared/_WG/RaceOni/SharedGourd/WGGourdSakeEffect.cs)
- [`Content.Shared/_WG/RaceOni/SharedGourd/WGSakeRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/SharedGourd/WGSakeRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/SharedGourd/WGSakeStateComponent.cs`](../../../Content.Shared/_WG/RaceOni/SharedGourd/WGSakeStateComponent.cs)
- [`Content.Shared/_WG/RaceOni/ShoulderLoad/WGLeavingThroughPortalEvent.cs`](../../../Content.Shared/_WG/RaceOni/ShoulderLoad/WGLeavingThroughPortalEvent.cs)
- [`Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderedComponent.cs`](../../../Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderedComponent.cs)
- [`Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderingComponent.cs`](../../../Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderingComponent.cs)
- [`Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderLiftDoAfterEvent.cs`](../../../Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderLiftDoAfterEvent.cs)
- [`Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderLifterComponent.cs`](../../../Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderLifterComponent.cs)
- [`Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/ShoulderLoad/WGShoulderRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/Span/WGOniSpannerComponent.cs`](../../../Content.Shared/_WG/RaceOni/Span/WGOniSpannerComponent.cs)
- [`Content.Shared/_WG/RaceOni/StandBehind/WGGuardianComponent.cs`](../../../Content.Shared/_WG/RaceOni/StandBehind/WGGuardianComponent.cs)
- [`Content.Shared/_WG/RaceOni/StandBehind/WGMeleeCombatSystem.Cover.cs`](../../../Content.Shared/_WG/RaceOni/StandBehind/WGMeleeCombatSystem.Cover.cs)
- [`Content.Shared/_WG/RaceOni/ThrowMe/WGOniFlightRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/ThrowMe/WGOniFlightRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/ThrowMe/WGOniThrowComponents.cs`](../../../Content.Shared/_WG/RaceOni/ThrowMe/WGOniThrowComponents.cs)
- [`Content.Shared/_WG/RaceOni/TornDoor/WGOniTornDoorComponents.cs`](../../../Content.Shared/_WG/RaceOni/TornDoor/WGOniTornDoorComponents.cs)
- [`Content.Shared/_WG/RaceOni/TornDoor/WGOniTornDoorRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/TornDoor/WGOniTornDoorRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/Tripod/WGPlantedComponent.cs`](../../../Content.Shared/_WG/RaceOni/Tripod/WGPlantedComponent.cs)
- [`Content.Shared/_WG/RaceOni/Tripod/WGTripodComponent.cs`](../../../Content.Shared/_WG/RaceOni/Tripod/WGTripodComponent.cs)
- [`Content.Shared/_WG/RaceOni/Tripod/WGTripodEvents.cs`](../../../Content.Shared/_WG/RaceOni/Tripod/WGTripodEvents.cs)
- [`Content.Shared/_WG/RaceOni/Tripod/WGTripodRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/Tripod/WGTripodRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/TwoPalms/WGPalmLockRulesSystem.cs`](../../../Content.Shared/_WG/RaceOni/TwoPalms/WGPalmLockRulesSystem.cs)
- [`Content.Shared/_WG/RaceOni/TwoPalms/WGTwoPalmsComponents.cs`](../../../Content.Shared/_WG/RaceOni/TwoPalms/WGTwoPalmsComponents.cs)
- [`Content.Shared/_WG/RaceOni/Weapons/WGOniWeaponComponents.cs`](../../../Content.Shared/_WG/RaceOni/Weapons/WGOniWeaponComponents.cs)
- [`Content.Shared/_WG/RaceOni/Weapons/WGOniWeaponSystem.cs`](../../../Content.Shared/_WG/RaceOni/Weapons/WGOniWeaponSystem.cs)
- [`Content.Shared/_WG/RaceOni/WGBothHandsSystem.cs`](../../../Content.Shared/_WG/RaceOni/WGBothHandsSystem.cs)

### Client

- [`Content.Client/_WG/RaceOni/MeleeWeaponSystem.Fists.cs`](../../../Content.Client/_WG/RaceOni/MeleeWeaponSystem.Fists.cs)
- [`Content.Client/_WG/RaceOni/WGArmWrestleUiSystem.cs`](../../../Content.Client/_WG/RaceOni/WGArmWrestleUiSystem.cs)
- [`Content.Client/_WG/RaceOni/WGArmWrestleWindow.cs`](../../../Content.Client/_WG/RaceOni/WGArmWrestleWindow.cs)
- [`Content.Client/_WG/RaceOni/WGChargeLaneOverlay.cs`](../../../Content.Client/_WG/RaceOni/WGChargeLaneOverlay.cs)
- [`Content.Client/_WG/RaceOni/WGFloorInk.cs`](../../../Content.Client/_WG/RaceOni/WGFloorInk.cs)
- [`Content.Client/_WG/RaceOni/WGKataVisualsSystem.cs`](../../../Content.Client/_WG/RaceOni/WGKataVisualsSystem.cs)
- [`Content.Client/_WG/RaceOni/WGOniBreathVisualsSystem.cs`](../../../Content.Client/_WG/RaceOni/WGOniBreathVisualsSystem.cs)
- [`Content.Client/_WG/RaceOni/WGOniClickSystem.cs`](../../../Content.Client/_WG/RaceOni/WGOniClickSystem.cs)
- [`Content.Client/_WG/RaceOni/WGOniFeatSignSystem.cs`](../../../Content.Client/_WG/RaceOni/WGOniFeatSignSystem.cs)
- [`Content.Client/_WG/RaceOni/WGOniLiftedVisualsSystem.cs`](../../../Content.Client/_WG/RaceOni/WGOniLiftedVisualsSystem.cs)
- [`Content.Client/_WG/RaceOni/WGOniRingOverlay.cs`](../../../Content.Client/_WG/RaceOni/WGOniRingOverlay.cs)
- [`Content.Client/_WG/RaceOni/WGOniRingOverlaySystem.cs`](../../../Content.Client/_WG/RaceOni/WGOniRingOverlaySystem.cs)
- [`Content.Client/_WG/RaceOni/WGOniThrowInputSystem.cs`](../../../Content.Client/_WG/RaceOni/WGOniThrowInputSystem.cs)
- [`Content.Client/_WG/RaceOni/WGOniThrowOverlay.cs`](../../../Content.Client/_WG/RaceOni/WGOniThrowOverlay.cs)
- [`Content.Client/_WG/RaceOni/WGOniTornDoorVisualsSystem.cs`](../../../Content.Client/_WG/RaceOni/WGOniTornDoorVisualsSystem.cs)
- [`Content.Client/_WG/RaceOni/WGPalmLockOverlay.cs`](../../../Content.Client/_WG/RaceOni/WGPalmLockOverlay.cs)
- [`Content.Client/_WG/RaceOni/WGShoulderedVisualsSystem.cs`](../../../Content.Client/_WG/RaceOni/WGShoulderedVisualsSystem.cs)
- [`Content.Client/_WG/RaceOni/WGStanceOverlay.cs`](../../../Content.Client/_WG/RaceOni/WGStanceOverlay.cs)
- [`Content.Client/_WG/RaceOni/WGTripodVisualsSystem.cs`](../../../Content.Client/_WG/RaceOni/WGTripodVisualsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceOni/ArmWrestleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/ArmWrestleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/BreathTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/BreathTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/DrunkenSchoolTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/DrunkenSchoolTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/FeastTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/FeastTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/HandSchoolsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/HandSchoolsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/HoldDoorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/HoldDoorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/HoldOnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/HoldOnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/HornsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/HornsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/KataTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/KataTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/OneArmCarryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/OneArmCarryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/OniClientTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/OniClientTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/OniTestClient.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/OniTestClient.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/OniTestFloor.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/OniTestFloor.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/OniWeaponsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/OniWeaponsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/OpenHandsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/OpenHandsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/OrbitEntryTest.HoldOn.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/OrbitEntryTest.HoldOn.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/RingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/RingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/SharedGourdTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/SharedGourdTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/ShoulderLoadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/ShoulderLoadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/SpanTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/SpanTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/StandBehindTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/StandBehindTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/ThrowMeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/ThrowMeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/TornDoorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/TornDoorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/TripodTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/TripodTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceOni/TwoPalmsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceOni/TwoPalmsTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceOni/body.yml`](../../../Resources/Prototypes/_WG/RaceOni/body.yml)
- [`Resources/Prototypes/_WG/RaceOni/breath.yml`](../../../Resources/Prototypes/_WG/RaceOni/breath.yml)
- [`Resources/Prototypes/_WG/RaceOni/challenge.yml`](../../../Resources/Prototypes/_WG/RaceOni/challenge.yml)
- [`Resources/Prototypes/_WG/RaceOni/feast.yml`](../../../Resources/Prototypes/_WG/RaceOni/feast.yml)
- [`Resources/Prototypes/_WG/RaceOni/feats.yml`](../../../Resources/Prototypes/_WG/RaceOni/feats.yml)
- [`Resources/Prototypes/_WG/RaceOni/gourd.yml`](../../../Resources/Prototypes/_WG/RaceOni/gourd.yml)
- [`Resources/Prototypes/_WG/RaceOni/hold_on.yml`](../../../Resources/Prototypes/_WG/RaceOni/hold_on.yml)
- [`Resources/Prototypes/_WG/RaceOni/horns.yml`](../../../Resources/Prototypes/_WG/RaceOni/horns.yml)
- [`Resources/Prototypes/_WG/RaceOni/open_hands.yml`](../../../Resources/Prototypes/_WG/RaceOni/open_hands.yml)
- [`Resources/Prototypes/_WG/RaceOni/ring.yml`](../../../Resources/Prototypes/_WG/RaceOni/ring.yml)
- [`Resources/Prototypes/_WG/RaceOni/span.yml`](../../../Resources/Prototypes/_WG/RaceOni/span.yml)
- [`Resources/Prototypes/_WG/RaceOni/throw_me.yml`](../../../Resources/Prototypes/_WG/RaceOni/throw_me.yml)
- [`Resources/Prototypes/_WG/RaceOni/torn_door.yml`](../../../Resources/Prototypes/_WG/RaceOni/torn_door.yml)
- [`Resources/Prototypes/_WG/RaceOni/traits.yml`](../../../Resources/Prototypes/_WG/RaceOni/traits.yml)
- [`Resources/Prototypes/_WG/RaceOni/tripod.yml`](../../../Resources/Prototypes/_WG/RaceOni/tripod.yml)
- [`Resources/Prototypes/_WG/RaceOni/weapons.yml`](../../../Resources/Prototypes/_WG/RaceOni/weapons.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceOni/breath.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/breath.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/challenge.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/challenge.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/drunken-school.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/drunken-school.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/feast.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/feast.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/general.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/general.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/gourd.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/gourd.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/hold-door.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/hold-door.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/hold-on.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/hold-on.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/horns.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/horns.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/kata.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/kata.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/one-arm.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/one-arm.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/open-hands.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/open-hands.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/ring.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/ring.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/shoulder-load.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/shoulder-load.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/span.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/span.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/throw-me.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/throw-me.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/torn-door.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/torn-door.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/tripod.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/tripod.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/two-palms.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/two-palms.ftl)
- [`Resources/Locale/en-US/_WG/RaceOni/weapons.ftl`](../../../Resources/Locale/en-US/_WG/RaceOni/weapons.ftl)

### Textures

- [`Resources/Textures/_WG/RaceOni/signs.rsi/`](../../../Resources/Textures/_WG/RaceOni/signs.rsi/)

### Tools

- [`Tools/_WG/RaceOni/signs.py`](../../../Tools/_WG/RaceOni/signs.py)

## Non-modular edits

- [`Content.Client/Weapons/Melee/MeleeWeaponSystem.cs`](../../../Content.Client/Weapons/Melee/MeleeWeaponSystem.cs)
  - the last step of a kata takes the key
  - some fists wind up a heavy blow instead
- [`Content.Server/_EE/Carrying/CarryingSystem.cs`](../../_EE/Carrying/CarryingSystem.cs): a carry on one arm by choice is slower
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.HighPressureDelta.cs`](../../Atmos/EntitySystems/AtmosphereSystem.HighPressureDelta.cs): an Oni with a grip on the deck holds their group against the wind
- [`Content.Server/Shuttles/Systems/ShuttleSystem.FasterThanLight.cs`](../../Shuttles/Systems/ShuttleSystem.FasterThanLight.cs): an Oni's group keeps its feet
- [`Content.Server/Shuttles/Systems/ShuttleSystem.Impact.cs`](../../Shuttles/Systems/ShuttleSystem.Impact.cs)
  - an Oni with a grip on the deck keeps their group in place
  - hurt by the crash, but not thrown
- [`Content.Shared/Teleportation/Systems/SharedPortalSystem.cs`](../../../Content.Shared/Teleportation/Systems/SharedPortalSystem.cs): a crate on a shoulder stays behind
- [`Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs`](../../../Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs): blows in a ring leave no wounds
- [`Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml): a gourd of sake for Oni
- [`Resources/Prototypes/Entities/Clothing/Hands/gloves.yml`](../../../Resources/Prototypes/Entities/Clothing/Hands/gloves.yml): can be taken into a ring
- [`Resources/Prototypes/Loadouts/loadout_groups.yml`](../../../Resources/Prototypes/Loadouts/loadout_groups.yml): a gourd of sake for Oni
- [`Resources/Prototypes/Nyanotrasen/Entities/Mobs/Species/oni.yml`](../../../Resources/Prototypes/Nyanotrasen/Entities/Mobs/Species/oni.yml): carrying crates and people, holding doors
- [`Resources/Prototypes/Nyanotrasen/Entities/Objects/Weapons/Melee/blunt.yml`](../../../Resources/Prototypes/Nyanotrasen/Entities/Objects/Weapons/Melee/blunt.yml): can be taken into a ring

<!-- WOLFGATE-GENERATED END -->
