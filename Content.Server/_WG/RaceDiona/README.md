# RaceDiona

What Dionae can do that other races can't. Each part is a component on `MobDiona`, so a clone and a reformed stranger have
them too. `WGDionaBodySystem` holds what they share: whether the body is free to act, and whether it stands in bright light,
which is the light that makes sap come back faster.

A nymph that leaves a Diona by any of these ways has the colour of its skin (`WGNymphColourComponent`, set by `WGDionaBodySystem.Colour`), as
it was at that moment. The nymph's picture is drawn in the default skin, so that is what the client divides by. A wild nymph stays brown.

## The council

A Diona opens a seat for its stomach and one for its lungs, and ghosts take them from the ghost role list (`WGCouncilSystem`).

- A seat is an entity in a container in the body (`WGCouncilSeat`), so its mind sees and hears from there. It touches nothing and opens nothing.
- What it says stays inside the head (`CheckTargetedSpeechEvent`), or comes out of the mouth under its own name and voice, if the body can speak.
  It doesn't hear the body's radio. The Diona can also speak to its council alone, hush a seat for five minutes or empty it.
  A hushed mind is heard nowhere, also not from a nymph it walks (`CheckTargetedSpeechEvent.WgSilenced`).
- No seat opens within five minutes of being hurt, and nobody who died in the last 30 minutes gets one. A body that dies after its player
  has left it counts as that player's death.
- A seat can be set to walk its nymph: `WGNymphSentEvent` then puts that mind in it and leaves the Diona in its body.
- When the body dies, comes apart or goes into cryosleep (`WGCryoStoringEvent`), its seats are emptied, and the minds in them are ghosts again.
- Both windows answer only to the entity they are on (`IsOwn`, and `BoundUserInterfaceMessageAttempt` for opening them). They follow the usual
  interaction rules, so the body's window doesn't work in cuffs or while stunned. The owner's own action to take a lent body back always does.

### Handing the body over

- **For a time** both minds only visit (`MindSystem.Visit`): the owner a seat of their own, the borrower the body. The body stays the owner's, and with
  it the job, the goals, play time and whatever goes by mind. `EndLoan` puts both back, whatever ends it: the time, either of them, a lost connection of
  either, a ghost command, an admin, a body that is failing, the round's end, or a mind moved for any other reason.
- **For good** the two minds trade places, after both have confirmed. If the new one leaves the body as a ghost, it goes back to the one who gave it.
- It can't be done in cuffs, down, within five minutes of being hurt, out in a nymph, by an antagonist, or to someone who died in the last 30 minutes or is
  banned from the body's job. Its own player can always have it back.
- A body that isn't the master's own can only be offered to its owner, and the owner's seat can be hushed but not emptied.
- `WGBorrowedBodyComponent` marks a body that its owner doesn't play, and a clone made of it. `WGBorrowedBodySystem` then takes the bank account
  off it (which also closes the shift end panel), shuts the consoles in `WGCouncilComponent.Personal` and PDAs, and keeps it out of cryosleep.
  Signing, answering for a ship, trading with a trader, and saving items and flags to a profile are refused where they happen. The owner's paid
  augments are saved to the owner, and can't be cut out meanwhile (`WGOperationAttemptEvent`). Whoever plays the body can't take off the ID card, the PDA or any bag
  with one or a deposit box in it. Others strip it as usual. The ID card still opens doors, and still flies the owner's ship.
- Nobody becomes an antagonist in a lent body or in a seat (`IsHandedOver`).
- Its nymphs go with the body. A borrower can send, pluck and throw them, and can't give one up. When the body is given for good, extra
  nymphs that are out come home to the new one (`WGCrowdSystem.PassOn`).
- Consent is the stricter of all its players (`Strictest`): the owner, whoever's mind it has and whoever is in it. That also holds while the owner
  borrows it back. One who has left the server consents to nothing, and so does a borrowed body nobody is in. It is worked out again
  whenever one of them changes a setting, leaves or comes back.

## Become the room

A Diona stands still and lets vines run out of it, a tile a second, up to 40 within 5 tiles. Its hands reach what they touch.

- Reach is `InRangeOverrideEvent`, answered by the shared `WGRoomReachSystem` for whoever has `WGRoomComponent` and nobody else, so clicks,
  verbs, windows and do-afters all follow it. The target has to lie on a vine tile, in sight, and with no wall,
  door or window in between. A button on the far face of a wall counts as behind it, and a seat with someone in it is out of reach.
- It handles things and nobody: a person, dead or alive, and whatever is on them stays out of reach, and so does everything in combat mode,
  or with something sticky or an emag in hand. Access rules stay as they are. It can pat people, which is a verb of its own.
- It can't walk, climb, sit down, drag or get into anything. Being moved, downed or cuffed makes all of it wither.
- Vines cover walls, closed doors and windows and don't run through them, nor past a windoor or a window on the edge of a tile. They need a floor.
- Each tile holds a unit of sap, which comes back when it is pulled in (ten seconds). A tile that is lost costs its sap and 1 damage.
  Fire and weed killer run along the vines to the body. Three hits on the body end it.
- Things it picks up and puts down across the room are seen sliding there. It feels every step on its vines, without a name.
- On a ship with a deed that isn't its own, an owner aboard has to agree.

## Lend an arm

A Diona with two arms offers one to someone who lost theirs. They read what it can do to them and agree through `PlayerAsk`, and in
ten seconds it is on their stump.

- The arm is one entity all along: on the Diona, on its wearer (`WGArmWearer`), or inside the `WGArmNymph` that carries it home. So its
  look and its wounds stay with it, and there is never a second one. Only the Diona's own wood with nothing fitted in it can be lent, and nothing
  is fitted in it on loan. The body system drops the hand of any arm that comes off, so `PutTogether` puts it back. At the end of the round it goes straight home.
- It goes only where an arm was before (`WGSyntheticLimbSystem.TryFindSocket`), so custom bodies work too.
- Six tricks share a ten second wait: wave, point at whoever is nearest to the wearer, thumbs up, tap, hold on for five seconds and
  let go. They work on the same ship or world. The last two are refused for 30 seconds after the wearer was hurt, and a hurt ends a hold.
  Everyone near reads that the arm did it. Each use is in the admin log.
- The wearer can slap it, which stops it for five minutes. Either of them ends the loan from the right-click menu.
- However it comes off (a surgeon, weed killer, its wearer's end or cryosleep), it turns into a nymph on the next look. That walks home from
  within 15 tiles, or can be carried, and becomes the arm again.
- Fire hurts the arm a second time. If the arm or its nymph is destroyed, a new one grows in 20 minutes of bright light. If the Diona dies
  or is gone, the arm withers after ten minutes.

## Four seasons

A Diona turns its body to spring, summer, autumn or winter from its own right-click menu: 30 seconds of standing still, and
then the season is kept for ten minutes. One that never turns stays as it was made, and Default in the same menu turns a body back
to that, with the same wait before and after.

- `WGSeasonsComponent` holds the season and nothing worked out from it. Armour (`armour`, two damage modifier sets), pace and the
  rest are looked up from the season each time, and the body's own colours are kept beside the season's. A clone copies all of it.
- Spring: anyone can ask to tap the Diona, through `PlayerAsk`. A tap costs 20 sap and gives `WGPressedSap`, which closes the
  worst bleeding wound on living flesh. An artery is past it. Nobody is tapped below half their sap.
- Summer: in bright light what living costs in food and water comes back, up to twice the usual rate, and it walks 10% faster. That
  covers one extra nymph's appetite. With two or three it still gets hungrier. Heat hurts 75% more, not 50%.
- Autumn: every five minutes a heap of leaves (`WGLeafHeap`) falls, unless one lies there already. It is basic fertilizer, or ten
  minutes on a bonfire (`WGBonfireKindling`). Crops within 3 tiles grow a quarter faster (`WGFarmingSystem.Hasten`). It gains twice the
  fire stacks (`WGFireStacksGainedEvent`).
- Winter: it loses no warmth and cold damage does nothing, and heat hurts 20% more. It is 20% slower and bears no fruit. Roots, beds,
  rest, sap coming back and a lost nymph growing back do nothing for it (`WGNaturalMendAttemptEvent`). Clotting still slows a bleed.

## The root road

On a world, a Diona sets cuttings of itself in open soil: ten seconds, 30 sap and 80 thirst (20 units of water) each. A cutting
grows into a `WGRootTree` in ten minutes, also while nobody is near, and a player has four of both together.

- `IsOpenGround` is the one rule for planting and for coming up: the world's own soft ground, dry, unroofed, under no hull, with
  nothing solid or harmful on the tile. A cutting also keeps 8 tiles from any ship and from every site that came with the world.
- From the right-click menu of one tree its owner picks another on the same world. They sink for 15 seconds, then the far tree
  shakes and creaks for 5, and then they stand beside it. Any hit stops it, and it can't start within 30 seconds of one.
- During the shaking the player is a viewer at the far tree, which wakes the ground there (`WGDormancySystem.Viewers`) before
  they arrive.
- What they wear and carry comes along. Someone riding on them, or a creature or body anywhere in what they carry, refuses it, and
  whatever they drag is let go.
- The road rests for 3 minutes, kept by player.
- Grown trees show on their world's radars and signal list. Anyone can cut or burn one.
- Knock makes a tree listen for 15 seconds, to the one who knocked and nobody else, within 2.5 tiles. The words go to the owner's chat
  alone, as text, so no microphone near them can pass them on. A language they don't know stays unknown.

## Send one out

From its own right-click menu a Diona lets its stomach or its lungs climb down as a nymph, after ten seconds of standing still, one
at a time. The player goes along as a visitor (`MindSystem.Visit`), so their mind never leaves the body.

- The body stands where it was, awake, and can be hurt, cuffed, stripped, dragged and treated. Any hit of 1 damage or more, a
  stun, a knockdown, cuffs, a pull, a seat, a container or being carried brings the player back, and so do the body's death and its end. After a
  hit it can't look away for ten seconds.
- They can open their own eyes at any time and leave the nymph waiting. It has no will of its own, and it can't reform. Its reach
  is 150 tiles on the same map or on any layer of the same world.
- The nymph speaks and understands what its Diona does. It chirps once a minute while someone looks through it. It carries one
  small thing, which is never an ID card, a PDA, a body part or anything with someone in it.
- Without the stomach the Diona can't eat or drink. Without the lungs all stamina damage is doubled.
- At 30 damage it is dead. The Diona is stunned for five seconds, and that part grows back over 20 minutes of bright light. A
  nymph that climbs back in hurt is as hurt if it is sent out within ten minutes.
- The organ in the body stands for the nymph that is out. If the body comes apart, `TakesPlaceOf` drops the organ's nymph and puts
  the one that is out among its siblings, so it can be gathered. One that was lost and is still growing counts as grown, so
  there are always three.

## Something in the machine

A nymph that was sent out climbs into a vending machine, a jukebox, an arcade cabinet, a toilet or a disposal unit
(`WGNymphMachineSystem.IsHollow`), in five seconds that everyone near can see.

- It speaks under the machine's name with a mark that something rustles inside (`TransformSpeakerNameEvent`), so mutes and logs work
  as for any other speech. Every interaction of its own is cancelled in there: no stock, no buttons, no settings.
- It can rattle the machine every five seconds, push out what it carried in, and climb out where it climbed in.
- Anyone with an empty hand shakes it out in two seconds, and it lies dazed for three.
- In a toilet or a disposal unit it lies in the unit's own container, so ejecting, unanchoring and flushing move it like the
  rubbish. It can't get into one that is about to flush. Other machines hold it in a container of ours.
- `EntGotRemovedFromContainerMessage` ends it whatever the way out was. A machine that is destroyed drops the nymph first.

## Throw a nymph

A Diona plucks its stomach, its lungs or an extra nymph in one second, tells it to fetch or to cling, and it is thrown
(`WGThrownNymphSystem`).

- In a hand it is an item, `WGHeldNymph`, with the animal itself in a container inside. The part is out as with Send one out, so
  what its absence and its loss cost is kept in one place (`LetOut`, `Lose`). The item watches where it is: in any container it
  stays an item, and on the ground the animal gets out and the item is gone. Once its Diona is gone or has come apart it gets out
  of anything, or off a leg, to where it can be gathered. A deposit box hands it back, as it isn't saved.
- It acts once a thrown item has stopped sliding, or as soon as it hits a person. Most throws at a person slide to
  their feet without a hit, so whoever stands where it stops counts as hit too. The order counts whoever threw it, up to 6 tiles.
- Fetch: the nearest small loose thing within a tile, or the hat of the person it was thrown at. `IsSoftHat` refuses all that armours,
  seals, hides the face or guards the eyes. IDs, PDAs, weapons and anything with a creature in it are refused as well.
- Cling: 15 seconds in a container on the person that shows its contents, so it is drawn over them and over a cloak. They are 25%
  slower. Anyone pulls it off in a second and has it in hand. Fire, a locker, death and cryosleep end it too.
- One trick a minute for each Diona, and three minutes before the same person can have one on the leg again, whoever threw it.
- Homeward it walks for two minutes at most (`WGNymphErrandComponent`), hands over what it has and climbs in. Killed, grabbed or
  deleted on the way, it drops what it carries.
- Giving it up kills it, for a Diona whose nymph is in a bag it can't reach.

## Three nymphs in a coat

After the body has come apart, the head uses an action on a long coat on the floor, with two others within two tiles, and five
seconds later they walk off as one short stranger (`WGNymphCoatSystem`). The two wait where they are meanwhile (`WGWaitingForCoat`). `coats` on `WGCoatWearer` lists the coats, and whatever
is made from one counts too.

- The stack is a mob of its own, `WGNymphCoat`, with the three nymphs whole in a container. The head's player only visits it, so
  their mind never leaves the head nymph and the wait for a new body runs on.
- The others are the Diona's own that nobody plays, or ones whose player agreed through `PlayerAsk`. That yes is the player's, for
  thirty seconds. A second press goes on without whoever hasn't answered.
- The picture is three nymphs one above the other, then the coat's and the hat's own worn pictures from its two inventory slots.
- It is named after the coat's prototype, so a name written on the coat is never borrowed. The feet show in the details range, a
  health analyzer reads the head nymph (`WGScanTargetEvent`), and anyone can open the coat in three seconds.
- One hand without a body part, for things up to Normal, handed over or picked up. It throws nothing, and injectors, hyposprays,
  implanters and cuffs don't work in it. It has no `Stripping`, so it can't go through anyone's pockets. The pockets are emptied first and stay shut. An ID in the hand works as
  held IDs do.
- A nymph speaks only its own tongue. The coat speaks the common one as well, and whatever the Diona knew. So do the two below,
  under a voice from the belt or the hem, and their chirping accent is put aside until they are out.
- The head can let ghosts take the two below. They are sent back to being ghosts when it ends, because a played nymph can't be
  gathered.
- It ends on a shove (the attempt), a thrown thing, damage, a stun, a knockdown (slips, jumps and crashes), fire, any
  container, the coat coming off, a nymph dying, the player leaving, and its own deletion. All of these go through `ComeApart`, in
  the next tick or at once on deletion: items, coat and nymphs come out, and the damage is split three ways.

## The gestalt grows

In bright light, neither hungry nor thirsty, a Diona buds an extra nymph every 25 minutes, or every 15 while rooted, up to three.
A character starts the shift with one (`PlayerSpawnCompleteEvent`), once a round for each player and character slot. Clones, reformed bodies and whoever
wakes from cryosleep get none.
The ones outside its body count as well. Each makes it 5% slower, 8% larger and half again as hungry.

- `WGCrowdComponent.Extras` is the count in the body. An extra outside is a `WGSpareNymph`, and going in or out turns one into the
  other. They belong to the mind, so a gathered Diona can take its old ones in.
- Size is always worked out from `OwnHeight` and `OwnWidth`. A clone copies those, starts with no extras and goes back to them.
- Posts are given from its own right-click menu, in five seconds. One branch is a third hand (`WGBranchHand`: one pair of cuffs binds
  it with the rest). Bark takes 35 damage of blows, cuts and shots that someone deals, and drops off stunned. It
  stays that worn, in the body or out of it, until ten minutes after its last hit, and broken bark is no bark before then.
- A nurse is sent to someone who bleeds (`WGNurseNymphSystem`). It sits in a container on them, clamps every wound that bleeds for
  ten minutes, puts back how each was dressed, walks home and climbs in. A nurse gives nothing to the dead.
- Being on fire shakes every extra loose. One lying outside is taken back in by hand.
- When the body comes apart its extras are siblings of the other three, so one can stand in for a lost one.

## The ship takes root

A Diona plants one heart root in a ship that has a deed, on its own ship or once an owner aboard agrees (the PlayerAsk module).
From there living wood spreads under the floors, a tile every 45 seconds and 80 at most, toward where the Diona last led it.

- `WGHeartRootComponent.Tiles` is the whole record: every tile covered, and whether a wall stood there. One timer for each heart
  looks at them every 5 seconds. Times are counted in seconds, so a heart asleep in cold storage or in a saved ship goes on from where it was.
- A covered tile that is open to space gets a floor back in 40 seconds, and a root wall in 90 more if a wall stood there. The wait
  after a hit is 30 seconds. It never lays a tile that wasn't covered, one under another grid, or one a broken-off section belongs on.
- A wall taken down unhurt isn't grown back. A real wall takes a root wall's place, so repair tools and the drydock ignore root walls.
- Once a minute each lit tile turns up to 0.02 moles of carbon dioxide into oxygen.
- It drinks 20 units of water in ten minutes and needs light on a third of its tiles. Short of either it stops, and after ten minutes
  it dies back from the edge. A piece of hull that broke off has no deed, so a heart there starves.
- Blows, fire, weed killer and a welder clear it. Its Diona can pull it up and keep it off a tile. Wood that lost its heart
  withers within 5 minutes, counted on the grid (`WGRootedShipComponent`), and a grown floor leaves lattice.
- A sale takes all of it out first. Root walls, mats and hearts have no price and drop nothing, and no repair record holds them.

## Gather the nymphs

A Diona whose body comes apart leaves three nymphs, and the player goes on as the head. After the ten minutes the head could
always reform into a stranger. With both of its other nymphs alive, on the floor, in plain reach and within 2 tiles it gets its
own body back instead, and the two are used up.

- The body is recorded in `BeforeGibbedEvent`, before gibbing strips it, and grown again by `GeneticCloningSystem.Grow`, as a
  clone is. Name, look, voice, traits, company, account and records come back as a clone's do. What it carried does not, and
  whatever the nymphs wore is dropped. A zombie's body is not recorded.
- `WGGestaltNymphComponent.Body` is what siblings have in common, so another Diona's nymphs never count.
- Only the mind that was in the body can bring it back. Anyone else who gets into the head reforms as a stranger.
- A nymph someone else plays is never used up, and without it the Diona can't come back as itself. The player in it can leave it, or reform into a stranger of their own after ten minutes.
- It is refused while the old body exists, which it does after a surgeon cuts the brain out, and while a clone of the same mind
  lives, in a pod or out of it. While a gathered body lives, no pod clones its owner (`WGGrownBodyComponent`, in `Cloning`).
- If two siblings live but aren't ready, the first press of Reform only says so and costs nothing. A second within 15 seconds goes
  ahead as a stranger. If something changes during the ten seconds of reforming, it fails and the wait starts over, as when the
  nymph is hurt.
- `Needed` counts siblings, not organs, so a body with more nymphs could spare one.

## Take root

An action that takes five seconds in soil, on soft planet ground or in an empty planter, in bright light. What counts as soil
on a ship is the `soil` list of tiles.

- Rooted, it can't walk (`WGRootedMovementSystem`), sit down or climb by itself. Every ten seconds in the light it mends 1 point of
  Blunt or Slash damage in all, never while it bleeds, and gains a little food and water up to a limit below full. A planter
  pays for all of it with its own water and nutrients, and does nothing without both.
- A planter with a Diona in it takes no seeds and no second Diona. If something is planted in it all the same, the Diona comes loose.
- Anyone can pour clean water over it from a bucket or any open container.
- Fire does it double harm (`WGFireDamageEvent`), and so does weed killer that is splashed or sprayed on it.
- Pulling free takes ten seconds and can't be stopped by cuffs, stuns or blows.
- Roots hold against nothing. A shift of 0.3 tiles, a pull, a knockdown, going down, a jump of the ship, or the soil or the planter
  going tears them loose at once.

## Bear fruit

A Diona swallows a packet of seeds by using it on itself, and after 20 minutes in bright light has two or three fruit to pick. It
costs 66 hunger and 120 thirst, spread over the time, and stops growing rather than starve or parch it.

- `crops` on `WGFruitBearer` lists the seeds that take: plain food crops. A seed from a plant that mutated is refused.
- One graft at a time. It stays through a disconnect, and is lost to fire, to death and with the body.
- Others can only pick after the Diona allowed it from the right-click menu. That holds for the player who allowed it, not for
  anyone else in the body.
- The fruit has no seeds to extract or cut out, sells for nothing, and counts for no bounty and no farm order
  (`WGBorneFruitComponent`). Its slices are the same, cut by hand or on a prep board. A dish made with it is an ordinary dish.
- Ripe fruit is drawn in the branches, one spot for each (`WGHangingFruitComponent`, `WGHangingFruitVisualsSystem`). A helmet or anything else that hides
  the head or the top of it hides them. On a custom body they go by its hair anchor.
- Others can't read of it or pick it on someone whose identity is hidden.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceDiona/PointingSystem.WGLentArm.cs`](PointingSystem.WGLentArm.cs)
- [`Content.Server/_WG/RaceDiona/WGBorrowedBodySystem.cs`](WGBorrowedBodySystem.cs)
- [`Content.Server/_WG/RaceDiona/WGCouncilComponents.cs`](WGCouncilComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGCouncilSystem.cs`](WGCouncilSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGCouncilSystem.Handover.cs`](WGCouncilSystem.Handover.cs)
- [`Content.Server/_WG/RaceDiona/WGCrowdSystem.cs`](WGCrowdSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGDionaBodySystem.cs`](WGDionaBodySystem.cs)
- [`Content.Server/_WG/RaceDiona/WGFruitComponents.cs`](WGFruitComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGFruitSystem.cs`](WGFruitSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGGestaltComponents.cs`](WGGestaltComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGGestaltSystem.cs`](WGGestaltSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGHeartRootComponents.cs`](WGHeartRootComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGHeartRootSystem.cs`](WGHeartRootSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGHeartRootSystem.Harm.cs`](WGHeartRootSystem.Harm.cs)
- [`Content.Server/_WG/RaceDiona/WGLendArmSystem.cs`](WGLendArmSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGLendArmSystem.Tricks.cs`](WGLendArmSystem.Tricks.cs)
- [`Content.Server/_WG/RaceDiona/WGLentArmComponents.cs`](WGLentArmComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGNurseNymphSystem.cs`](WGNurseNymphSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGNymphCoatComponents.cs`](WGNymphCoatComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGNymphCoatSystem.cs`](WGNymphCoatSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGNymphMachineComponents.cs`](WGNymphMachineComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGNymphMachineSystem.cs`](WGNymphMachineSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGRoomComponents.cs`](WGRoomComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGRoomSystem.cs`](WGRoomSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGRootedPlanterSystem.cs`](WGRootedPlanterSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGRootRoadComponents.cs`](WGRootRoadComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGRootRoadSystem.cs`](WGRootRoadSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGSeasonGiftComponents.cs`](WGSeasonGiftComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGSeasonGiftSystem.cs`](WGSeasonGiftSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGSeasonSystem.cs`](WGSeasonSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGSentNymphComponents.cs`](WGSentNymphComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGSentNymphSystem.cs`](WGSentNymphSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGSpareNymphComponents.cs`](WGSpareNymphComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGTakeRootComponent.cs`](WGTakeRootComponent.cs)
- [`Content.Server/_WG/RaceDiona/WGTakeRootSystem.cs`](WGTakeRootSystem.cs)
- [`Content.Server/_WG/RaceDiona/WGThrownNymphServerComponents.cs`](WGThrownNymphServerComponents.cs)
- [`Content.Server/_WG/RaceDiona/WGThrownNymphSystem.cs`](WGThrownNymphSystem.cs)

### Shared

- [`Content.Shared/_WG/RaceDiona/WGBorrowedBodyComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGBorrowedBodyComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGCouncilUi.cs`](../../../Content.Shared/_WG/RaceDiona/WGCouncilUi.cs)
- [`Content.Shared/_WG/RaceDiona/WGCrowdComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGCrowdComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGGestaltNymphComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGGestaltNymphComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGHangingFruitComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGHangingFruitComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGLentArmEvents.cs`](../../../Content.Shared/_WG/RaceDiona/WGLentArmEvents.cs)
- [`Content.Shared/_WG/RaceDiona/WGNymphCoatEvents.cs`](../../../Content.Shared/_WG/RaceDiona/WGNymphCoatEvents.cs)
- [`Content.Shared/_WG/RaceDiona/WGNymphColourComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGNymphColourComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGNymphMachineEvents.cs`](../../../Content.Shared/_WG/RaceDiona/WGNymphMachineEvents.cs)
- [`Content.Shared/_WG/RaceDiona/WGOperationAttemptEvent.cs`](../../../Content.Shared/_WG/RaceDiona/WGOperationAttemptEvent.cs)
- [`Content.Shared/_WG/RaceDiona/WGPickFruitDoAfterEvent.cs`](../../../Content.Shared/_WG/RaceDiona/WGPickFruitDoAfterEvent.cs)
- [`Content.Shared/_WG/RaceDiona/WGReformEvents.cs`](../../../Content.Shared/_WG/RaceDiona/WGReformEvents.cs)
- [`Content.Shared/_WG/RaceDiona/WGRoomComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGRoomComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGRoomReachSystem.cs`](../../../Content.Shared/_WG/RaceDiona/WGRoomReachSystem.cs)
- [`Content.Shared/_WG/RaceDiona/WGRootedComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGRootedComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGRootedMovementSystem.cs`](../../../Content.Shared/_WG/RaceDiona/WGRootedMovementSystem.cs)
- [`Content.Shared/_WG/RaceDiona/WGRootEvents.cs`](../../../Content.Shared/_WG/RaceDiona/WGRootEvents.cs)
- [`Content.Shared/_WG/RaceDiona/WGRootRoadEvents.cs`](../../../Content.Shared/_WG/RaceDiona/WGRootRoadEvents.cs)
- [`Content.Shared/_WG/RaceDiona/WGRootWallComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGRootWallComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGSeasonsComponent.cs`](../../../Content.Shared/_WG/RaceDiona/WGSeasonsComponent.cs)
- [`Content.Shared/_WG/RaceDiona/WGSeasonSpeedSystem.cs`](../../../Content.Shared/_WG/RaceDiona/WGSeasonSpeedSystem.cs)
- [`Content.Shared/_WG/RaceDiona/WGSentNymphEvents.cs`](../../../Content.Shared/_WG/RaceDiona/WGSentNymphEvents.cs)
- [`Content.Shared/_WG/RaceDiona/WGThrownNymphComponents.cs`](../../../Content.Shared/_WG/RaceDiona/WGThrownNymphComponents.cs)

### Client

- [`Content.Client/_WG/RaceDiona/WGCouncilBoundUserInterface.cs`](../../../Content.Client/_WG/RaceDiona/WGCouncilBoundUserInterface.cs)
- [`Content.Client/_WG/RaceDiona/WGCouncilWindow.cs`](../../../Content.Client/_WG/RaceDiona/WGCouncilWindow.cs)
- [`Content.Client/_WG/RaceDiona/WGHangingFruitVisualsSystem.cs`](../../../Content.Client/_WG/RaceDiona/WGHangingFruitVisualsSystem.cs)
- [`Content.Client/_WG/RaceDiona/WGNymphColourSystem.cs`](../../../Content.Client/_WG/RaceDiona/WGNymphColourSystem.cs)
- [`Content.Client/_WG/RaceDiona/WGNymphLoadVisualsSystem.cs`](../../../Content.Client/_WG/RaceDiona/WGNymphLoadVisualsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceDiona/BearFruitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/BearFruitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/BecomeRoomTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/BecomeRoomTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/CouncilTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/CouncilTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/CrowdTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/CrowdTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/DionaTestKit.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/DionaTestKit.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/GatherNymphsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/GatherNymphsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/HangingFruitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/HangingFruitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/HeartRootTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/HeartRootTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/LendArmTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/LendArmTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/NymphCoatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/NymphCoatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/NymphColourTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/NymphColourTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/NymphMachineTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/NymphMachineTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/RootRoadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/RootRoadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/SeasonsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/SeasonsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/SendNymphTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/SendNymphTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/TakeRootTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/TakeRootTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDiona/ThrowNymphTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDiona/ThrowNymphTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceDiona/council.yml`](../../../Resources/Prototypes/_WG/RaceDiona/council.yml)
- [`Resources/Prototypes/_WG/RaceDiona/crowd.yml`](../../../Resources/Prototypes/_WG/RaceDiona/crowd.yml)
- [`Resources/Prototypes/_WG/RaceDiona/heart_root.yml`](../../../Resources/Prototypes/_WG/RaceDiona/heart_root.yml)
- [`Resources/Prototypes/_WG/RaceDiona/lent_arm.yml`](../../../Resources/Prototypes/_WG/RaceDiona/lent_arm.yml)
- [`Resources/Prototypes/_WG/RaceDiona/nymph_coat.yml`](../../../Resources/Prototypes/_WG/RaceDiona/nymph_coat.yml)
- [`Resources/Prototypes/_WG/RaceDiona/nymph_machine.yml`](../../../Resources/Prototypes/_WG/RaceDiona/nymph_machine.yml)
- [`Resources/Prototypes/_WG/RaceDiona/room.yml`](../../../Resources/Prototypes/_WG/RaceDiona/room.yml)
- [`Resources/Prototypes/_WG/RaceDiona/root_road.yml`](../../../Resources/Prototypes/_WG/RaceDiona/root_road.yml)
- [`Resources/Prototypes/_WG/RaceDiona/roots.yml`](../../../Resources/Prototypes/_WG/RaceDiona/roots.yml)
- [`Resources/Prototypes/_WG/RaceDiona/seasons.yml`](../../../Resources/Prototypes/_WG/RaceDiona/seasons.yml)
- [`Resources/Prototypes/_WG/RaceDiona/sent_nymph.yml`](../../../Resources/Prototypes/_WG/RaceDiona/sent_nymph.yml)
- [`Resources/Prototypes/_WG/RaceDiona/thrown_nymph.yml`](../../../Resources/Prototypes/_WG/RaceDiona/thrown_nymph.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceDiona/council.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/council.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/crowd.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/crowd.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/fruit.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/fruit.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/heart-root.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/heart-root.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/lent-arm.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/lent-arm.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/nymph-coat.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/nymph-coat.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/nymph-machine.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/nymph-machine.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/nymphs.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/nymphs.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/room.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/room.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/root-road.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/root-road.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/roots.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/roots.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/seasons.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/seasons.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/sent-nymph.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/sent-nymph.ftl)
- [`Resources/Locale/en-US/_WG/RaceDiona/thrown-nymph.ftl`](../../../Resources/Locale/en-US/_WG/RaceDiona/thrown-nymph.ftl)

## Non-modular edits

- [`Content.Server/_Common/Consent/ConsentSystem.cs`](../../_Common/Consent/ConsentSystem.cs)
  - a body lent to another player consents only to what both of them do
  - the stricter of both players on a lent body
- [`Content.Server/_Mono/Cloning/GeneticCloningSystem.cs`](../../_Mono/Cloning/GeneticCloningSystem.cs): a Diona that gathered its nymphs has a body, wherever its player is now
- [`Content.Server/_Mono/Persistence/PersistentProfileSystem.Flags.cs`](../../_Mono/Persistence/PersistentProfileSystem.Flags.cs): what is on a body lent to someone isn't saved to the character of who has it
- [`Content.Server/_NF/CryoSleep/CryoSleepSystem.cs`](../../_NF/CryoSleep/CryoSleepSystem.cs)
  - minds in its own seats are put out when it is stored
  - whoever sits in a Diona's body is put out of it before it is stored
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs)
  - asked about a body that goes into cryosleep
  - a mind in this body's own seat is put out when it is stored
- [`Content.Server/_NF/StationEvents/EventSystems/LinkedLifecycleGridSystem.cs`](../../_NF/StationEvents/EventSystems/LinkedLifecycleGridSystem.cs): a mind in a Diona's seat goes where the body goes, not out of it
- [`Content.Server/Administration/Commands/AGhostCommand.cs`](../../Administration/Commands/AGhostCommand.cs): a mind out in something else, such as a nymph, leaves it first, or the visit is refused
- [`Content.Server/Antag/AntagSelectionSystem.cs`](../../Antag/AntagSelectionSystem.cs): nobody is made an antagonist in a body that is lent, or in a seat inside one
- [`Content.Server/Bed/BedSystem.cs`](../../Bed/BedSystem.cs): a Diona in winter doesn't mend in a bed
- [`Content.Server/Body/Systems/BloodstreamSystem.cs`](../../Body/Systems/BloodstreamSystem.cs): a Diona's sap doesn't come back by itself in winter
- [`Content.Server/Botany/Systems/PlantHolderSystem.cs`](../../Botany/Systems/PlantHolderSystem.cs): a planter a Diona stands in has refused the seeds already
- [`Content.Server/Cargo/Systems/CargoSystem.Bounty.cs`](../../Cargo/Systems/CargoSystem.Bounty.cs): fruit a Diona bore is worth nothing
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs)
  - a hushed mind isn't heard inside the head or out of it
  - the line goes nowhere
- [`Content.Server/Medical/HealthAnalyzerSystem.cs`](../../Medical/HealthAnalyzerSystem.cs): three nymphs in a coat are read as the nymph on top
- [`Content.Server/PDA/PdaSystem.cs`](../../PDA/PdaSystem.cs): it rings, and whoever has the body on loan doesn't read what came for its owner
- [`Content.Server/Species/Systems/NymphSystem.cs`](../../Species/Systems/NymphSystem.cs): the nymph remembers which body it came from
- [`Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.cs`](../../../Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.cs): a lent arm takes no new parts, and a lent body keeps what its owner paid for
- [`Content.Shared/Paper/PaperSystem.cs`](../../../Content.Shared/Paper/PaperSystem.cs): nobody signs with the name of a body that is lent to them
- [`Content.Shared/Species/Systems/ReformSystem.cs`](../../../Content.Shared/Species/Systems/ReformSystem.cs)
  - a nymph of a split Diona may be told to fetch the others first
  - with its own nymphs beside it, a Diona gets its own body back
- [`Resources/Prototypes/Body/Organs/diona.yml`](../../../Resources/Prototypes/Body/Organs/diona.yml)
  - can get into a long coat with two others
  - knows the body it came from
- [`Resources/Prototypes/Entities/Mobs/Player/diona.yml`](../../../Resources/Prototypes/Entities/Mobs/Player/diona.yml): what only a Diona can do

<!-- WOLFGATE-GENERATED END -->
