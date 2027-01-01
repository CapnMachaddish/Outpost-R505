# BodyRig

Custom bodies: a player builds their character's body from parts of any number, shape and size, on a 32 or 64
pixel canvas, and clothing drawn for humans is refitted to it with displacement maps generated from the body.
`Docs/_WG/BodyRig/DESIGN.md` is the design.

Players build them in the character studio (`CharacterStudio`), from the **Custom body** button of the creator's Body
card. A new body starts with the species parts, eyes and markings in the character's colours. Hair, facial hair and
underwear stay separate. Other species markings can be added as decoration in the studio. The **Underwear** section
of the Markings tab controls the garments drawn over a body. `BodyRigSystem.Underwear.cs` uses clothing maps or
the manual anchors saved on the body. See the Underwear module for fitting and older bodies. Each part has four facings
of art, a kind (what it is in play), a color it is multiplied by (the wearer's skin or eyes, or one of its own), a side, a parent, the human part whose clothing it wears in each slot
and a layer per facing.
A limb hangs from what it is drawn on and is lost with it. A **body segment** is for a large part that isn't a limb: it
is hit, hurt and cut off by itself, has no organs, and takes the limbs on it along. Clothing hangs over it, and is
wrapped around it if the garment has legs: coats and skirts end where it begins. Limbs that wear the same human limb's
clothing each wear all of it. The torso and the head go only on decoration and on segments without abilities, which
nothing then cuts or tears off. Injuries of whatever carries the body slow it, and of whatever holds an item slow work
with it. Flames burn in the shape of the body. A side has at most four limbs of a kind, and a body four tails and segments, so each can be aimed at. The autodoc treats every limb, and a synthetic is given limbs of a chassis.
**Reattach limb** surgery, done on the part a limb hung from with the limb in hand, puts back any limb of a custom body
that was lost: a segment, a tail, one of several legs of a side. It goes where it was, and another limb of that kind and
side takes the place of one that is gone, abilities, name and art included. The surgery's button and its refusal name
the limbs that are missing. The biofabricator and the robotics fabricator make tails and segments; what hung from a lost
segment is put back on it limb by limb. A head goes back on by its own surgery.
Any kind but decoration, the torso and the head can be given abilities: **Holds** makes it a hand, **Moves** a leg
(a tail to walk on), at most four of each. A body that nothing carries is slower (`wg.body_rig.legless_speed`). Any part can have a gear mount (`GearMounts`). Anchors move, turn, flip and hide rigid items, hair, held items, mounted gear and anatomy, per facing and per frame.
A layer turned off the square is drawn through the `WGBodyRigInset` shader, which keeps its samples half a texel inside
its own frame: its quad's edge otherwise drew the next frame in its sheet as a stray line. Layers with a shader of
their own keep it, and veiled layers never get it, as a veiled layer would copy the shared instance.
They also draw items larger or smaller, from 50% to 200% in steps of 25, in every facing and frame alike: helmets of
any kind follow the head's. Hair and anatomy keep their size, and what can be a weapon (held items, the back, suit
storage, the belt) is never made smaller.
Anatomy can be on any part, shown from any side and drawn in front of or behind its part; a body that says nothing of it
has it where its shape suggests (`BodyRigAnatomy`). Saving stores the body
under its hash in the player's library (`wg.body_rig.library_limit`), for one character or for all of them, and the
profile names the hash it wears. Saving an entry again doesn't count towards `wg.body_rig.daily_limit`, and of what it
replaced only the last ten bodies stay stored until the cleanup.

The body is its wearer's own from the spawn on. The server reads a player's bodies when they connect and when they
save a character, and a spawn waits for one that isn't there yet, with a message in chat. So the limbs are fitted while
the profile loads, before clothes, traits and augments. A humanoid that spawns with no player to wait for it (an admin's
spawn, a scenario's crew) has its species' body until its own is read, and then gets its profile again.

The shape counts in play:

- A body larger than a human is hit in a larger circle than its species, up to 0.65 tiles, and still goes through doors;
  a smaller one is a smaller target, down to three quarters of its species' circle. Its mass ranges from half to just under three times the baseline. The
  largest it gets counts: standing, walking, in a loop or in a pose kept while moving. Only shots and swings go by the
  larger circle. Doors, fire, lockers, step triggers, mines and the reach of hands go by the species' one; code that
  looks for bodies by their fixtures asks `BodyRigShapeSystem.Room.cs` where they are.
- A large body eats, drinks, breathes from its tank and burns jetpack fuel (or a modsuit's ion charge) faster, by half of
  what it is larger, and is harder to shove. A small one is cheaper to keep (but breathes as any) and easier to shove, and is slowed more by
  what it wears and holds: up to a fifth more for the smallest drawn bodies. All use `BodyRigShapeComponent.Metrics`. CharacterSize applies both profile sliders to ordinary and custom bodies.
- Each hand after the second takes one of the torso's implant slots. What no longer fits stays on the character, as for a
  limb the body lacks. The studio's summary says what the size and the hands come to.
- A large limb takes more before it comes off and is hit more often. A small one is hit less often but takes as much as a
  human's (`BodyRigSize.LimbSize` sets the aim, `BodyRigSize.Toughness` what it takes). The arms, hands, legs and
  feet of a body together take no more than a human's (but none less than a quarter of what it would). Tails and segments
  come on top: they weaken no other limb and none weakens them (`BodyRigShapeSystem.LimbShare`). CharacterSize then
  multiplies all of them by the size toughness. The torso and the head take what they always do.
- Armour protects no part that is drawn bare of its garment. A tail or a segment is protected by what it is drawn in:
  wrapped in cloth it needs armour that covers legs too. Every other part goes by its kind.
- Held items, bags and suit storage are always seen from some side, and stay on the canvas, whatever anchors and frames
  say (`BodyRigPlace.Of`).
- A body has no slot for what it has nothing to wear on: hats and helmets without a head, an armband without an arm of
  that side. What it spawned with there goes in its bag or its hands. A suit's own helmet still goes on.
- A body drawn without a head has one to think, see and breathe with, so masks, glasses and headsets stay. It
  is in the torso: what is aimed at either hits it one time in five, and the torso's armour protects it. Nothing takes it
  off. It needs no helmet in a vacuum. Surgery still reaches it.

Players read all of this before they wear a body: in the studio's **Body stats**, and beside the creator's preview, where
only what differs from a human is listed. Both show `BodyRigShapeSystem.Stats`, which asks the same code the game goes by;
a new rule gets a line there and its strings under `wg-body-rig-stat` in `body-rig.ftl`.

`wg.body_rig.shape_stats` turns off the first three and what a limb's size does. Pixels less than half opaque count for
nothing.

What a body may cost in points is `wg.body_rig.budget` (0: anything), and what hands, legs and the large canvas cost is
`Resources/Prototypes/_WG/BodyRig/costs.yml`, all zero until somebody sets it. An encoded body is at most `wg.body_rig.max_size_kib` (1024 KiB; refusals say how
large it is) when it is saved, and
its loops take at most 128 sheets. A client is sent at most 16 MB of bodies at once and 250 KB a second after that; what
it doesn't get it asks for again. It keeps 192 MB of baked bodies and 128 MB of poses, at most 64 MB of each for one body,
and bakes one body a frame.

A body can have a walking animation, up to `wg.body_rig.max_frames` frames (8; 0 turns animations off) which the player makes
in the studio: in each, parts are moved or drawn again. Clients play it while the character walks or runs, with
clothing refitted to each frame. It can have a run of its own, and a stride, with which its feet keep pace with the ground. Nothing is animated unless its player made frames. A talking animation is made the same
way and plays while clients hear the character say something out loud and it doesn't walk.

It can also have poses, up to `wg.body_rig.max_poses` (8; 0 turns them off), which the player makes and names as they like.
In game each is an action with its number on the button: it leads into the pose from wherever the body is, and back out when used
again. A pose starts from standing or from another pose, and its frames play backwards on the way out. A body that moves leaves a
pose by the same way, quickly, unless its player set it to be kept while moving. Falling and passing out end it at once. A pose that is
kept can have a walk and a run of its own, which play while its wearer moves. Their frames count toward the same limits.

Parts can have loops, up to `wg.body_rig.max_loops` for a body (6; 0 turns them off): frames that change only that part
and what hangs from it, such as a tail, ears or eyes. Each plays always, while its wearer stands or moves, or with an
action button like a pose's. One that starts over can wait a random time between plays, up to five minutes, or start
with each play of another loop. A part that wears clothing can't have one, unless it is drawn behind or in front. The
species' own wag action does nothing on a custom body.

Items can be fitted to a body more closely than by moving, turning and flipping them, per facing and in a pose another way
than standing (`BodyRigFit`). An item can be hidden, or shown again in a pose; go over or under a named part; show another
side of its art; and go in a box, by what shows of it, so that a small and a large one sit in the same spot, or by where a
hand grips it, which for cases and bags is the handle. It can be turned by its own long side, so that swords and rifles lie
alike. Satchels, duffel
bags, tanks, long weapons, cloaks and scarves can each have a place of their own in their slot, and so can large weapons in a hand and weapons held in
both. A part can wear the cloth of
another side of a garment, turned by quarters, and another way in a pose. A frame can turn all that sits on a part. Cloaks can hang over the back and split around a tail, with the hem running up along the slit; what counts as a cloak is told
from its art. Guns and melee weapons held on a custom body are shown whole: the gaps a human's hands leave in their art are closed, but for
where the body's own hand is. What can be a weapon is never drawn smaller than it is, hidden from every side
or put under parts with less than a third of it showing. A place for weapons alone hides them only in the facings where the
slot hides all items.

Accounts listed in `wg.body_rig.raised_accounts` may have more animation than others (`BodyRigCaps.Raised`): 16 frames
an animation, 16 loops, 192 frames of walks, talk and poses, 96 of loops, 512 redrawn parts, 192 loop sheets and
4096 KiB. All else is as for everybody. The list has user ids or names with commas between them; ids are safer, and only
players signed in to their account count. It isn't sent to clients: each is only told its own limits, and the server looks
again at every save. Anybody can see such a body, but it can't be shared, and only a listed account's characters wear it. One that is only larger
can't be shared either; its size isn't looked at again as it is worn.
Off the list, an account keeps its saved bodies, and its characters spawn with their species' body until it is back.

A library also holds parts (`wg.body_rig.part_limit`): a limb with all that hangs from it, to add to bodies. They are
stored as bodies without a torso, which no character can wear. A player can share bodies and parts with everyone on
the server (`wg.body_rig.sharing`); others see them with the player's name, newest first, and open or keep copies.

Admins have **Remove custom body** and **Block custom body** verbs on a wearer, `bodyrigblock <hash>`, and the admin
library: `bodyriglibrary`, or **Manage...** in the studio's library. It lists what players share, all that is in
anyone's library, and what was removed or blocked, searched by name, player or hash. The one picked is shown from all
four sides and part by part, and can be

- removed from the shared library: no copy of it is shared, and nobody can share it again until it is let back in.
  Those who have it keep it;
- blocked: it comes off every character, is no longer shared and is refused from then on. Unblocked, it is for its
  owners to share again;
- answered for by its player: they share nothing any more, until they are let to again.

A part added to a body is in that body, which is stored by itself: blocking the part leaves such bodies as they are.
What was edited is another part too, so a player who keeps at it is better stopped from sharing. Uploads, what is
shared and what admins do are logged. `wg.body_rig.enabled` turns the feature off; the other `wg.body_rig.*` cvars set
the limits.

Entry points:

- Shared: `BodyRigData` (the body), `BodyRigRules` (validation, shared by client and server), `BodyRigCodec` (the
  stored form), `BodyRigAnimation` and `BodyRigPose` (frames, and a body put in one), `BodyRigLoops` (which parts loop, and the runs of parts they are drawn in), `BodyRigPoseSystem` (the actions of poses and loops, and what is held or playing), `BodyRigBaker` (composites, part masks and clothing maps; grown from `build_map` in
  `Tools/_WG/BodyRig/rig.py`), `BodyRigHuman` (the human reference), `BodyRigSize` (what a body's
  size and make-up come to), `BodyRigShapeSystem` (refuses closed slots, and what a body needs, carries and withstands), `BodyRigSurgerySystem` and
  `BodyRigSocketsComponent` (the reattach surgery and the places it fills).
- Server: `BodyRigSystem` (library, uploads, art requests, admin), `BodyRigSystem.Limbs` (limbs added or removed to
  match the body and hung from what they are drawn on, what abilities give and take back, `RequiredLegs`, wound tiers
  per part), `BodyRigSystem.Reattach` (where lost limbs go back), `BodyRigSystem.Aim` (the zones each limb is hit in), `BodyRigSystem.Swap` (other
  limbs in place of its own, as augments put in after the fit), `BodyRigSystem.Load` (`Apply`, by which a profile's body
  gets on a humanoid, and the bodies at hand), `GameTicker.BodyRig` (the spawn that waits), `BodyRigSystem.Shape` (the
  hit circle, weight, what limbs take, closed slots), `BodyRigSystem.Admin` and
  `BodyRigAdminEui` (the admin library), `ServerDbBase.BodyRig`.
  The limbs are named as the body's parts are, and `LimbTargeting` tells them apart when several share a zone.
- Client: `BodyRigSystem` (fetches and bakes bodies, packed by `BodyRigArt` and made into RSIs by `WGMadeSprites`, module `MadeSprites`), `.Template` (the body a
  custom one starts from), `.Rsi` (reads sprites' pixels, packed ones too), `.Sprite` (hides the
  species' body and draws the composites, wounds and anchors), `.Clothing` (maps and anchors for worn and held
  items), `.Motion` (plays a body's walk, talk and poses), `.Flow` (which frame a body shows, and which it may next), `.Doll` (the same for a doll that is told how far it goes), `.Frames` (makes frames on another thread, in the order they are wanted, and lets go of them), `.Wrap` (which garments are long enough to wrap, and the maps that put their cloth around parts) and `.Library`, which also keeps the studio's unsaved bodies for its dolls.

`Tools/_WG/BodyRig/rig.py` and `bodies.py` are the offline experiment the design rests on; `wounds.py` makes the
tiling wound textures.

    python Tools/_WG/BodyRig/bodies.py --repo . --out <folder>/bodies
    python Tools/_WG/BodyRig/rig.py --repo . --bodies <folder>/bodies --out <folder>/out
    python Tools/_WG/BodyRig/wounds.py

The first two need Pillow, numpy and scipy; give them a folder outside the repo. `bodies.py` writes placeholder
test bodies cut from existing sprites. `rig.py` writes maps for them in the game's format and pictures of real
outfits on every body, and asserts that every garment comes out unchanged on the human.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/BodyRig/BarotraumaSystem.BodyRig.cs`](BarotraumaSystem.BodyRig.cs)
- [`Content.Server/_WG/BodyRig/BodyRigAdminEui.cs`](BodyRigAdminEui.cs)
- [`Content.Server/_WG/BodyRig/BodyRigBlockCommand.cs`](BodyRigBlockCommand.cs)
- [`Content.Server/_WG/BodyRig/BodyRigLibraryCommand.cs`](BodyRigLibraryCommand.cs)
- [`Content.Server/_WG/BodyRig/BodyRigLimbsComponent.cs`](BodyRigLimbsComponent.cs)
- [`Content.Server/_WG/BodyRig/BodyRigPixels.cs`](BodyRigPixels.cs)
- [`Content.Server/_WG/BodyRig/BodyRigPresentEvent.cs`](BodyRigPresentEvent.cs)
- [`Content.Server/_WG/BodyRig/BodyRigRaisedComponent.cs`](BodyRigRaisedComponent.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSaveResult.cs`](BodyRigSaveResult.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Admin.cs`](BodyRigSystem.Admin.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Aim.cs`](BodyRigSystem.Aim.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.cs`](BodyRigSystem.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Limbs.cs`](BodyRigSystem.Limbs.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Load.cs`](BodyRigSystem.Load.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Raised.cs`](BodyRigSystem.Raised.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Reattach.cs`](BodyRigSystem.Reattach.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Shape.cs`](BodyRigSystem.Shape.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Species.cs`](BodyRigSystem.Species.cs)
- [`Content.Server/_WG/BodyRig/BodyRigSystem.Swap.cs`](BodyRigSystem.Swap.cs)
- [`Content.Server/_WG/BodyRig/GameTicker.BodyRig.cs`](GameTicker.BodyRig.cs)
- [`Content.Server/_WG/BodyRig/ServerDbBase.BodyRig.cs`](ServerDbBase.BodyRig.cs)
- [`Content.Server/_WG/BodyRig/ServerDbBase.BodyRigAdmin.cs`](ServerDbBase.BodyRigAdmin.cs)
- [`Content.Server/_WG/BodyRig/ServerDbManager.BodyRig.cs`](ServerDbManager.BodyRig.cs)

### Shared

- [`Content.Shared/_WG/BodyRig/BodyRigAdmin.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigAdmin.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigAnatomy.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigAnatomy.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigAnimation.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigAnimation.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigApplyEvent.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigApplyEvent.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigBaker.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigBaker.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigBodyEvents.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigBodyEvents.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigCaps.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigCaps.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigCarry.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigCarry.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigClothSides.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigClothSides.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigCodec.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigCodec.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigCostPrototype.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigCostPrototype.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigCVars.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigCVars.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigData.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigData.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigDistance.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigDistance.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigDrape.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigDrape.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigFabric.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigFabric.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigFire.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigFire.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigFit.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigFit.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigFlow.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigFlow.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigGrip.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigGrip.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigHuman.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigHuman.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigLoops.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigLoops.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigMessages.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigMessages.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigPose.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigPose.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigPosesComponent.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigPosesComponent.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigPoseSystem.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigPoseSystem.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigRules.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigRules.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigSeat.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigSeat.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigSeveredComponent.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigSeveredComponent.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigShapeComponent.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigShapeComponent.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigShapeSystem.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigShapeSystem.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigShapeSystem.Room.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigShapeSystem.Room.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigShapeSystem.Stats.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigShapeSystem.Stats.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigSize.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigSize.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigSlant.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigSlant.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigSocketsComponent.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigSocketsComponent.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigSurgeryComponents.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigSurgeryComponents.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigSurgerySystem.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigSurgerySystem.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigSwatch.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigSwatch.cs)
- [`Content.Shared/_WG/BodyRig/BodyRigWoundsComponent.cs`](../../../Content.Shared/_WG/BodyRig/BodyRigWoundsComponent.cs)
- [`Content.Shared/_WG/BodyRig/FractureEffectSystem.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/FractureEffectSystem.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/HandsComponent.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/HandsComponent.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/HumanoidAppearanceComponent.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/HumanoidAppearanceComponent.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/HumanoidCharacterProfile.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/HumanoidCharacterProfile.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/HungerSystem.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/HungerSystem.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/SharedBodySystem.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/SharedBodySystem.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/SharedCuffableSystem.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/SharedCuffableSystem.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/SharedHumanoidAppearanceSystem.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/SharedHumanoidAppearanceSystem.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/SharedMechSystem.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/SharedMechSystem.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/SharedSurgerySystem.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/SharedSurgerySystem.BodyRig.cs)
- [`Content.Shared/_WG/BodyRig/WoundDamageRoutingSystem.BodyRig.cs`](../../../Content.Shared/_WG/BodyRig/WoundDamageRoutingSystem.BodyRig.cs)

### Client

- [`Content.Client/_WG/BodyRig/Admin/BodyRigAdminEui.cs`](../../../Content.Client/_WG/BodyRig/Admin/BodyRigAdminEui.cs)
- [`Content.Client/_WG/BodyRig/Admin/BodyRigAdminWindow.cs`](../../../Content.Client/_WG/BodyRig/Admin/BodyRigAdminWindow.cs)
- [`Content.Client/_WG/BodyRig/BodyRigArt.cs`](../../../Content.Client/_WG/BodyRig/BodyRigArt.cs)
- [`Content.Client/_WG/BodyRig/BodyRigPixels.cs`](../../../Content.Client/_WG/BodyRig/BodyRigPixels.cs)
- [`Content.Client/_WG/BodyRig/BodyRigResources.cs`](../../../Content.Client/_WG/BodyRig/BodyRigResources.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSpriteView.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSpriteView.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Anatomy.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Anatomy.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Clothing.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Clothing.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Copies.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Copies.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Doll.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Doll.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Drape.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Drape.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Edge.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Edge.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Errors.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Errors.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Fire.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Fire.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Fit.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Fit.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Flow.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Flow.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Frames.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Frames.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Grip.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Grip.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Library.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Library.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Loops.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Loops.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Make.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Make.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Masks.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Masks.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Motion.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Motion.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Overlays.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Overlays.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Rsi.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Rsi.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Severed.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Severed.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Slant.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Slant.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Sprite.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Sprite.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Talk.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Talk.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Template.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Template.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Underwear.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Underwear.cs)
- [`Content.Client/_WG/BodyRig/BodyRigSystem.Wrap.cs`](../../../Content.Client/_WG/BodyRig/BodyRigSystem.Wrap.cs)
- [`Content.Client/_WG/BodyRig/ClickMapManager.BodyRig.cs`](../../../Content.Client/_WG/BodyRig/ClickMapManager.BodyRig.cs)
- [`Content.Client/_WG/BodyRig/HandsSystem.BodyRig.cs`](../../../Content.Client/_WG/BodyRig/HandsSystem.BodyRig.cs)
- [`Content.Client/_WG/BodyRig/HumanoidProfileEditor.BodyRig.cs`](../../../Content.Client/_WG/BodyRig/HumanoidProfileEditor.BodyRig.cs)
- [`Content.Client/_WG/BodyRig/UI/BodyRigStatsPanel.cs`](../../../Content.Client/_WG/BodyRig/UI/BodyRigStatsPanel.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigAnatomyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigAnatomyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigExtremeBodiesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigExtremeBodiesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigEyewearTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigEyewearTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigFlowPlayTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigFlowPlayTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigFrontLayerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigFrontLayerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigItemFitHeldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigItemFitHeldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigItemFitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigItemFitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigLibraryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigLibraryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigLimbsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigLimbsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigLoopsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigLoopsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigMotionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigMotionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigOddBodiesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigOddBodiesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigRaceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigRaceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigRaisedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigRaisedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigReattachTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigReattachTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigSegmentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigSegmentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigShapeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigShapeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigSpawnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigSpawnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigSplitTailTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigSplitTailTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigStatsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigStatsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigUnderwearTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigUnderwearTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigUninitializedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BodyRig/BodyRigUninitializedTest.cs)

### Unit tests

- [`Content.Tests/_WG/BodyRig/BodyRigAnimationTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigAnimationTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigBakerTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigBakerTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigCapsTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigCapsTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigDrapeTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigDrapeTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigEntryTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigEntryTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigFabricTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigFabricTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigFlowTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigFlowTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigGripTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigGripTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigItemFitTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigItemFitTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigLoopTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigLoopTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigRulesTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigRulesTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigSeatTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigSeatTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigSizeTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigSizeTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigSlantTest.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigSlantTest.cs)
- [`Content.Tests/_WG/BodyRig/BodyRigTestPixels.cs`](../../../Content.Tests/_WG/BodyRig/BodyRigTestPixels.cs)

### Prototypes

- [`Resources/Prototypes/_WG/BodyRig/costs.yml`](../../../Resources/Prototypes/_WG/BodyRig/costs.yml)
- [`Resources/Prototypes/_WG/BodyRig/parts.yml`](../../../Resources/Prototypes/_WG/BodyRig/parts.yml)
- [`Resources/Prototypes/_WG/BodyRig/poses.yml`](../../../Resources/Prototypes/_WG/BodyRig/poses.yml)
- [`Resources/Prototypes/_WG/BodyRig/recipes.yml`](../../../Resources/Prototypes/_WG/BodyRig/recipes.yml)
- [`Resources/Prototypes/_WG/BodyRig/shaders.yml`](../../../Resources/Prototypes/_WG/BodyRig/shaders.yml)
- [`Resources/Prototypes/_WG/BodyRig/surgery.yml`](../../../Resources/Prototypes/_WG/BodyRig/surgery.yml)

### Localization

- [`Resources/Locale/en-US/_WG/BodyRig/body-rig.ftl`](../../../Resources/Locale/en-US/_WG/BodyRig/body-rig.ftl)

### Textures

- [`Resources/Textures/_WG/BodyRig/fire.swsl`](../../../Resources/Textures/_WG/BodyRig/fire.swsl)
- [`Resources/Textures/_WG/BodyRig/inset.swsl`](../../../Resources/Textures/_WG/BodyRig/inset.swsl)
- [`Resources/Textures/_WG/BodyRig/mask.swsl`](../../../Resources/Textures/_WG/BodyRig/mask.swsl)
- [`Resources/Textures/_WG/BodyRig/mask_unshaded.swsl`](../../../Resources/Textures/_WG/BodyRig/mask_unshaded.swsl)
- [`Resources/Textures/_WG/BodyRig/plain_maps.rsi/`](../../../Resources/Textures/_WG/BodyRig/plain_maps.rsi/)
- [`Resources/Textures/_WG/BodyRig/poses.rsi/`](../../../Resources/Textures/_WG/BodyRig/poses.rsi/)
- [`Resources/Textures/_WG/BodyRig/wounds.rsi/`](../../../Resources/Textures/_WG/BodyRig/wounds.rsi/)

### Tools

- [`Tools/_WG/BodyRig/bodies.py`](../../../Tools/_WG/BodyRig/bodies.py)
- [`Tools/_WG/BodyRig/rig.py`](../../../Tools/_WG/BodyRig/rig.py)
- [`Tools/_WG/BodyRig/wounds.py`](../../../Tools/_WG/BodyRig/wounds.py)

### Docs

- [`Docs/_WG/BodyRig/DESIGN.md`](../../../Docs/_WG/BodyRig/DESIGN.md)

## Non-modular edits

- [`Content.Client/_Shitmed/Medical/Surgery/SurgeryBui.cs`](../../../Content.Client/_Shitmed/Medical/Surgery/SurgeryBui.cs): reattaching names the limbs that are missing
- [`Content.Client/Administration/Systems/KillSignSystem.cs`](../../../Content.Client/Administration/Systems/KillSignSystem.cs): a custom body's canvas is larger than what is drawn on it
- [`Content.Client/Clickable/ClickableSystem.cs`](../../../Content.Client/Clickable/ClickableSystem.cs): what is refitted to a custom body isn't drawn where its art has it
- [`Content.Client/Clickable/ClickMapManager.cs`](../../../Content.Client/Clickable/ClickMapManager.cs): a state may be another RSI's
- [`Content.Client/Clothing/ClientClothingSystem.cs`](../../../Content.Client/Clothing/ClientClothingSystem.cs)
  - clothing refitted to a custom body is drawn as for a human
  - was inventory.SpeciesId
  - refitted clothing that has only the species' art is drawn with that
  - a custom body's own maps, none for rigid slots
  - refitted clothing is drawn as for a human
- [`Content.Client/ContextMenu/UI/ContextMenuElement.xaml`](../../../Content.Client/ContextMenu/UI/ContextMenuElement.xaml)
  - the bodyRig xmlns, for the sprite view below
  - a view that places a custom body's hair and items for the facing it shows, with its xmlns
- [`Content.Client/DoAfter/DoAfterOverlay.cs`](../../../Content.Client/DoAfter/DoAfterOverlay.cs): a custom body's canvas is larger than what is drawn on it
- [`Content.Client/Examine/ExamineSystem.cs`](../../../Content.Client/Examine/ExamineSystem.cs): places a custom body's hair and items for the facing it shows
- [`Content.Client/Hands/Systems/HandsSystem.cs`](../../../Content.Client/Hands/Systems/HandsSystem.cs)
  - a side's layers may be another hand's; a hand takes its own off as it goes
  - each hand has its own layers, as several may be on a side
  - a custom body's middle hand holds items as a right one, as they have no art for it
  - hands on one side don't draw over each other's items
  - those are for its species' hands, which a custom body doesn't have
  - what a lost hand held is no longer drawn, whatever part it was
- [`Content.Client/Holopad/HolopadSystem.cs`](../../../Content.Client/Holopad/HolopadSystem.cs)
  - what a custom body wears at anchors is copied as it is from the front
  - the flames fitted to a custom body keep their map too
- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs)
  - a custom body takes the species' place
  - a custom body replaces the species' layers just rebuilt
  - the doll has the profile's custom body
  - whether underwear shows on it
- [`Content.Client/Interaction/DragDropSystem.cs`](../../../Content.Client/Interaction/DragDropSystem.cs): what a custom body wears at anchors is where it is in the facing copied
- [`Content.Client/Lobby/LobbyUIController.cs`](../../../Content.Client/Lobby/LobbyUIController.cs): its own bodies go to every character
- [`Content.Client/Lobby/UI/CharacterPickerButton.xaml`](../../../Content.Client/Lobby/UI/CharacterPickerButton.xaml): a view that places what a custom body wears at anchors (xmlns:bodyRig above)
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml)
  - opens the custom body builder (HumanoidProfileEditor.BodyRig.cs)
  - says that a custom body shows none of these; outside the scroll area it pushes the preview out of the window
  - what the custom body changes in play (HumanoidProfileEditor.BodyRig.cs)
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - a custom body's anchors follow the preview's facing
  - a species has a size of its own
- [`Content.Client/RoundEnd/RoundEndSummaryWindow.cs`](../../../Content.Client/RoundEnd/RoundEndSummaryWindow.cs): places a custom body's hair and items for the facing it shows
- [`Content.Client/Toggleable/ToggleableVisualsSystem.cs`](../../../Content.Client/Toggleable/ToggleableVisualsSystem.cs): clothing refitted to a custom body is drawn as for a human
- [`Content.Client/UserInterface/Controls/SlotControl.cs`](../../../Content.Client/UserInterface/Controls/SlotControl.cs): what somebody held wears at anchors is drawn for the facing shown
- [`Content.Client/UserInterface/Systems/Character/Windows/CharacterWindow.xaml`](../../../Content.Client/UserInterface/Systems/Character/Windows/CharacterWindow.xaml)
  - the bodyRig xmlns, for the sprite view below
  - a view that places a custom body's hair and items for the facing it shows, with its xmlns
- [`Content.IntegrationTests/PoolManager.Cvars.cs`](../../../Content.IntegrationTests/PoolManager.Cvars.cs): tests count ticks until a frame shows, which another thread doesn't keep to; its own tests turn it on
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - player-made bodies and each player's library of them
  - a library entry points at its body, which outlives it
  - hash of the character's custom body; empty for the species' own.
  - whether underwear markings are drawn over the custom body.
- [`Content.Server/_Mono/Body/Systems/BodyRejuvenateSystem.cs`](../../_Mono/Body/Systems/BodyRejuvenateSystem.cs): a custom body fits its own limbs
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.cs`](../../Atmos/EntitySystems/AtmosphereSystem.cs)
- [`Content.Server/Atmos/EntitySystems/AtmosphereSystem.Hotspot.cs`](../../Atmos/EntitySystems/AtmosphereSystem.Hotspot.cs): a large body burns where it stands, not where it is hit
- [`Content.Server/Atmos/EntitySystems/BarotraumaSystem.cs`](../../Atmos/EntitySystems/BarotraumaSystem.cs): a body without a head needs no helmet
- [`Content.Server/Body/Systems/InternalsSystem.cs`](../../Body/Systems/InternalsSystem.cs): a large body takes larger breaths, but a small one burns as much oxygen as any
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs): its own bodies go to every character
- [`Content.Server/GameTicking/GameTicker.Spawning.cs`](../../GameTicking/GameTicker.Spawning.cs): a character spawns once its custom body is read
- [`Content.Server/GameTicking/Rules/AntagLoadProfileRuleSystem.cs`](../../GameTicking/Rules/AntagLoadProfileRuleSystem.cs): an account's raised limits hold for its antagonist too
- [`Content.Server/Hands/Systems/HandsSystem.cs`](../../Hands/Systems/HandsSystem.cs): only an arm that is off takes its hand along, so no other carrier that is keeps one from going on
- [`Content.Server/Movement/Systems/JetpackSystem.cs`](../../Movement/Systems/JetpackSystem.cs): a large body takes more to move
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs): its custom body is at hand when it spawns
- [`Content.Server/Station/Systems/StationSpawningSystem.cs`](../../Station/Systems/StationSpawningSystem.cs)
  - whose character it is, for one that spawns without a session: their account may allow its body more.\</param>
  - whose limits its custom body goes by
  - the body has its limbs before anything is put on it
- [`Content.Server/Weapons/Melee/MeleeWeaponSystem.cs`](../../Weapons/Melee/MeleeWeaponSystem.cs): a larger body is harder to shove
- [`Content.Shared/_Goobstation/DoAfter/DoAfterDelayMultiplierSystem.cs`](../../../Content.Shared/_Goobstation/DoAfter/DoAfterDelayMultiplierSystem.cs): each hand multiplies, so a custom body's many count together as two
- [`Content.Shared/_Onyx/Wounds/FractureEffectsSystem.cs`](../../../Content.Shared/_Onyx/Wounds/FractureEffectsSystem.cs)
  - a custom body may be carried by any part
  - a custom body has only the feet it was made with, and notes the ones it lost
  - a custom body's work is slowed by what holds the item, whatever and wherever that is
  - as a leg or an arm, for what serves as one
- [`Content.Shared/_Onyx/Wounds/WoundDamageRoutingSystem.cs`](../../../Content.Shared/_Onyx/Wounds/WoundDamageRoutingSystem.cs)
  - spare limbs don't shield a custom body's torso
  - the hand in use itself, as a custom body may have several on a side or one in the middle
- [`Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.cs`](../../../Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.cs): a custom body's part takes only the limbs it lost
- [`Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.Steps.cs`](../../../Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.Steps.cs)
  - nothing is worn on a tail or a segment, and no slots at all can't be asked for
  - a limb's own hand or foot goes on a custom body only where it lacks one
- [`Content.Shared/_Starlight/Movement/MovementHinderedByShoesSystem.cs`](../../../Content.Shared/_Starlight/Movement/MovementHinderedByShoesSystem.cs): shoes hinder a body of many legs no more than one of two
- [`Content.Shared/Body/Part/BodyPartType.cs`](../../../Content.Shared/Body/Part/BodyPartType.cs): a large part of a custom body that is neither a limb nor the torso
- [`Content.Shared/Body/Systems/SharedBodySystem.Body.cs`](../../../Content.Shared/Body/Systems/SharedBodySystem.Body.cs)
  - no gloves without hands, no shoes with nothing to stand on
  - whatever holds items takes gloves, whatever carries it shoes
- [`Content.Shared/Body/Systems/SharedBodySystem.Parts.cs`](../../../Content.Shared/Body/Systems/SharedBodySystem.Parts.cs)
  - its own hand, as a custom body may have several arms on a side
  - a custom body's gloves go with the last part that holds, its shoes with the last that carries
  - a single better leg doesn't count for two
- [`Content.Shared/Cuffs/SharedCuffableSystem.cs`](../../../Content.Shared/Cuffs/SharedCuffableSystem.cs)
  - one pair binds every hand of a custom body
  - no hands is not the same as all hands cuffed
- [`Content.Shared/Damage/Systems/DamageOnInteractSystem.cs`](../../../Content.Shared/Damage/Systems/DamageOnInteractSystem.cs)
  - the hand that touched it, as a custom body may have several on a side or one in the middle
  - the hand that touched it
- [`Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs`](../../../Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs): a custom body may be made without hands and still climbs out
- [`Content.Shared/Doors/Systems/SharedDoorSystem.cs`](../../../Content.Shared/Doors/Systems/SharedDoorSystem.cs): a large body is in the way where it moves, not where it is hit
- [`Content.Shared/Ensnaring/SharedEnsnareableSystem.cs`](../../../Content.Shared/Ensnaring/SharedEnsnareableSystem.cs): a custom body without hands still wriggles out
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs)
  - copies have the same custom body
  - and show the same underwear on it
  - the profile's custom body
  - whether underwear shows on it
  - a loaded body has all its parts
  - fits the limbs to the custom body before anything goes in them
- [`Content.Shared/Interaction/SharedInteractionSystem.cs`](../../../Content.Shared/Interaction/SharedInteractionSystem.cs): a large body reaches, and is reached, as far as any
- [`Content.Shared/Item/HeldSpeedModifierSystem.cs`](../../../Content.Shared/Item/HeldSpeedModifierSystem.cs): a small body carries less
- [`Content.Shared/Mech/EntitySystems/SharedMechSystem.cs`](../../../Content.Shared/Mech/EntitySystems/SharedMechSystem.cs): a mech takes every hand of a custom body
- [`Content.Shared/Nutrition/EntitySystems/HungerSystem.cs`](../../../Content.Shared/Nutrition/EntitySystems/HungerSystem.cs): a large body eats more
- [`Content.Shared/Nutrition/EntitySystems/ThirstSystem.cs`](../../../Content.Shared/Nutrition/EntitySystems/ThirstSystem.cs): a large body drinks more
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs)
- [`Content.Shared/StepTrigger/Systems/StepTriggerSystem.cs`](../../../Content.Shared/StepTrigger/Systems/StepTriggerSystem.cs): a large body steps where it moves, not where it is hit
- [`Content.Shared/Storage/EntitySystems/SharedEntityStorageSystem.cs`](../../../Content.Shared/Storage/EntitySystems/SharedEntityStorageSystem.cs)
  - a large body is shut in where it moves, not where it is hit
  - a large body fits where its movement fixture does
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/ipcs.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/ipcs.yml): limbs only custom bodies have
- [`Resources/Prototypes/_Shitmed/Entities/Surgery/surgeries.yml`](../../../Resources/Prototypes/_Shitmed/Entities/Surgery/surgeries.yml): what a custom body's torso or head is drawn on stays
- [`Resources/Prototypes/Recipes/Lathes/Packs/medical.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/medical.yml): limbs only custom bodies have

<!-- WOLFGATE-GENERATED END -->
