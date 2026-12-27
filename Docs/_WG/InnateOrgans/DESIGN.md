# Innate organs: design

For whoever implements this. Read `AGENTS.md` first; everything here follows its rules. The module is `InnateOrgans`.
Status: all five steps are built (2026-12-22), awaiting playtests. "As built" lists where the code differs from the
proposal below it.

## As built

- **Building:** a call in `SharedHumanoidAppearanceSystem.LoadProfile` covers every way a profile reaches a body. A
  spawning player also gets them earlier, in `StationSpawningSystem`, so the starting gear suits the new lungs.
- **Plasma lungs** (asked for by the owner, 2026-12-22) have a metabolizer type of their own, `WGPlasma`, and breathe out CO2,
  so they don't fill a ship with plasma. The -2 points are an implementation choice.
- **Nitrogen and plasma lungs are exclusive** (owner, 2026-12-22): oxygen poisons both, as it does a Vox. This made the proposed
  milder nitrogen lungs the same as the anaerobic ones, so they are one option. Suffocating shows the alert of the gas they need.
- **Holding breath** (owner, 2026-12-22) lets these lungs' owners eat without a mask, instead of slow poison healing like a Vox's.
- **Gills** (asked for by the owner, 2026-12-24) breathe air too, as a Feroxi's do, so they need no water to start in. They cost
  only 1 point, because few shifts go below the surface, and give none of a Feroxi's swimming speed or stamina.
- **Starting tank:** `BreathingGearSystem` gives every organic nitrogen or plasma breather, Vox and slimes included, one double
  emergency tank at hand. It takes the one in the survival box if there is one, and turns internals on where the air
  can't be breathed. EVA tank dispensers hold 10 double plasma tanks: limited, because plasma burns and sells.
- **Private interactions** (owner, 2026-12-22): six organs for them are free and have a limit of their own, so nobody has to
  choose between them and useful ones. The limit of 3 and all amounts are implementation choices. The Intimacy module's
  README describes them.
- **Grants:** `InnateOrganSystem.Grants.cs` does what this document calls `InnateOrganGrantSystem`. It also takes components back when an
  organ is deleted, because a rebuilt body deletes its organs without raising an event.
- **Small stomach** and moved organs have no organ of their own: the option changes or moves the body's own, so the
  species' diet stays.
- **Moved organs** cost 1 point outside the torso, for any of the heart, lungs, liver, stomach and kidneys. The brain and
  eyes don't move. This price is an implementation choice, not an owner decision.
- **Night eyes** use the Moyo's existing `WGMoyoAbyssalSight` for the longer flashes.
- **Wings:** `wings.yml` lists the markings that count, because marking categories and names don't tell wings apart reliably.
- **Hardsuits** are what has the `Hardsuit` tag. Soft EVA suits don't, so they don't stop flight.
- **Native flyers:** a Moth, Harpy or Avali with the Synthetic biotype has no flight muscles, so it only flies with wing actuators.
- **Unarmed** means with no weapon at all. Gloves that are weapons themselves, such as boxing gloves, don't strike.
- **Severed arms** drop their hand separately, so a gland in a hand comes back only when the hand is reattached.

## Goal

A player chooses, for free and without staff approval, organs that change what their character's body can do. The
organs named here are examples. The system must take a new one as YAML when existing components cover what it does.

Not goals:

- **Player-written functions.** Players pick from authored options and their allowed settings, never raw components,
  reagents or numbers. Anything else can't be balanced or validated.
- **Another upgrade path.** Augments and BioAugments stay the bought upgrades, with their own rules.
- **Replacing species.** Voice, languages, damage modifiers and Biotype stay with the species.
- **Payment.** Picks cost points, never thalers or real money.

## Decided

- Organs have **their own point budget**, separate from trait points (project owner, 2026-12-22).
- **6 points, up to 4 refunded, 2 active organs**, until playtests say otherwise (2026-12-22).
- **Nobody flies in a hardsuit**, including Moth, Harpy and Avali, who can today (2026-12-22).
- **Synthetics get modules** equivalent to the flesh organs (2026-12-23). Before that they got none (2026-12-22).
- **Traits that are really organs become organs** (2026-12-23): the spinneret, the two liver traits, platelets, repair drones
  the two radiation traits and Hemophagia (a tumor for a heart). A pick may cost less than the trait did, as the organ budget is 6.
- **Antagonists and mercenaries use organs under the same limits as everyone** (2026-12-22).
- Players choose **where an organ goes**, not only which one (asked for by the owner, 2026-12-22). "Placement" is the
  proposal for it.
- Work happens on `feature/innate-organs`, cut from `main`.

Everything else here is a proposal.

## What already exists

| Need | What there is | What is missing |
|---|---|---|
| Organs in any part | `SharedBodySystem.TryCreateOrganSlot` and `InsertOrgan`; `GenitalOrganSystem` builds organs from a profile this way | Hosts other than the torso |
| Organ gives an ability | `OrganComponent.OnAdd`, applied by `OrganEffectSystem` | Safe removal, see "Grants" |
| Breathing | The lung's `metabolizerTypes`, matched by `OrganType` conditions in `gases.yml` | A choice, and matching survival gear |
| Flight | `CEZFlyer` and `CEControllableFlight`, on Moth, Harpy and Avali mobs | A link to wings: it belongs to the species |
| Venom | `MeleeChemicalInjector` (weapons), `FaunaMeleeProc` (mobs) | A player version with a reservoir and a warning |
| Silk | `SericultureComponent`, paid for in hunger | An organ that grants it |
| Limbs that can be lost | `BodyRig` tails and segments, with severing and reattaching | Organs inside them |
| Organ damage | `WolfmedOrgan` and `OrganDamage`, which raise `OrganFunctionChangedEvent` | Values for the new organs |

## Player rules

### Points

- A character has **6 points**. Drawback organs give back at most **4** more, so no build spends more than 10.
- At most **2 active organs**, meaning organs with an action button. This stops a build that is all abilities.
- The species' own organs are free. Giving one up refunds nothing, or species with costly organs would be the best
  start for every build.
- A drawback must matter in an ordinary shift. An organ nobody would miss is not worth points.

All three limits are cvars: `wg.innate_organs.budget`, `.max_refund` and `.max_active`.

### First list

Costs are starting values for playtests.

| Organ | Kind | Goes in | Points | What it does | Limit |
|---|---|---|---|---|---|
| Nitrogen lungs | Replaces lungs | Torso | -1 | Breathes nitrogen, unharmed by CO2 | Oxygen is toxic, so station air needs a mask |
| Verdant lungs | Replaces lungs | Torso | 2 | Breathes oxygen and CO2 | None beyond the cost |
| Plasma lungs | Replaces lungs | Torso | -2 | Breathes plasma, unharmed by it | Oxygen is toxic and only plasma keeps them alive, so a mask and tank everywhere |
| Gills | Replaces lungs | Torso | 1 | Breathes water as well as air | Useless away from water |
| Small stomach | Replaces stomach | Torso | -1 | Holds half as much | Eats little and often |
| Thin blood | Changes liver | Torso | -2 | None | Wounds take 2.5 times as long to clot |
| Cold blood | Changes heart | Torso | -1 | None | No shivering, so cold air slows them |
| Glass bones | Changes kidneys | Torso | -2 | None | Hits count as 1.5 times as hard for breaking bones |
| Noisy servos | Added (synthetics) | Leg | -1 | None | Loud steps whatever the shoes |
| Leaky pump | Changes pump (synthetics) | Torso | -2 | None | Loses 3 u of hydraulic fluid a minute and makes none; stops at 45% |
| Hungry cell | Changes rad collector (synthetics) | Torso | -2 | None | Cell drains 50% faster |
| Producer gland | Added, active | Any part | 2 | Spins silk, or makes milk or honey, as picked | Costs hunger |
| Night eyes | Replaces eyes | Head | 3 | Toggled night vision | Lamp light glares and widens shots, sudden light whites out, flashes last longer |
| Sonar dome | Replaces eyes, active | Head | 3 | Outlines by click and by noise within 14 metres, whatever the light | Blind to colour, faces, paper and screens; others hear it, needs air, loud gunfire deafens |
| Venom gland | Added, active | Any part | 4 | Readies a venomous strike | Small reservoir, visible warning |
| Echo ears | Added, active | Head | 3 | Shows creatures within 9 metres through walls | Others hear it, needs air, loud gunfire deafens |
| Claws | Added | Arm or hand | 2 | The claws of a Reptilian | Worse aim and melee weapon damage as they grow |
| Glow skin, light strips | Added | Torso | 1 | Lights the body up in a picked colour | Can't be dimmed when hurt |
| Flight muscles | Added, active | Torso or segment, needs wings | 5 | Flies between levels | Stamina, wounds, hardsuits |

Nitrogen and verdant lungs reuse the `Vox` and `Plant` metabolizer types. A lung only handles the `Gas` group, so
swapping it doesn't change how the character reacts to medicine or food. Don't offer Thaven lungs: they breathe every gas.

### Placement

An added organ can go in **any body part** unless its option says otherwise: a venom gland in the tail, a foot or the third arm
of a custom body. The place costs nothing extra, because it decides how the organ is used, what blocks it and how it is lost.
For a gland that strikes:

| Placed in | Used as | Blocked by | Lost when |
|---|---|---|---|
| Head | Bite | Mask or closed helmet | The head comes off |
| Arm or hand | Claw | Gloves | That arm or hand comes off |
| Leg or foot | Kick | Shoes | That leg or foot comes off |
| Tail or segment | Sting | Hardsuit | It comes off |
| Torso | Skin: poisons whoever hits the character unarmed | Any outer clothing | Cut out by surgery |

- This table belongs to body part kinds, not to venom, so the next gland that strikes uses it without new code.
- A species tail that is only a marking isn't a body part. The gland then sits in the torso and still stings. It can't be
  cut off with the tail, but a hit to the torso can damage it.
- A **Random** button puts the picked organs in random parts that suit them. The result is saved, not rolled each round.
- The brain never moves. Lungs, heart, stomach, liver, kidneys and eyes stay put until step 5: heart surgery, for one,
  requires the torso, and every surgery and armour rule for the others needs the same check first.

### Venom

1. The action readies a strike for 5 seconds. Everyone nearby sees a popup and hears a sound.
2. The next unarmed hit in that time injects 5u. A miss keeps it ready; running out of time wastes nothing.
3. The reservoir holds 15u and refills 1u every 20 seconds, using hunger. It stops refilling below `Okay` hunger.
4. Armour blocks the injection by the same rules as `MeleeChemicalInjector`. A raised hand shield blocks it too.

The player picks the venom from a short authored list. There are five: slow (damage), numbing (slowdown), cramping
(stamina), dream (hallucinations) and hush (no voice). None stuns, and only the slow one does damage.
Don't reuse `CazadorVenom`: it deals 3 Poison and 3.5 Airloss per tick and was tuned for a wild animal.

### Wings

- Flight needs wings that show: a `Wings` marking, or a part of a custom body the player has marked as a wing.
- A hardsuit blocks take-off for every winged flyer, native or picked. Putting one on in the air ends the flight. Jetpacks are
  a separate system and still work. This is a nerf to three species, so it goes in the changelog.
- Damaging the flight muscles until they fail, or removing them, ends the flight at once and the character falls.
- Avali's values are the baseline (`flightSpeed: 0.35`, `hoverStaminaDrain: 4`, a 2 second take-off).

## Data

### Options

```yaml
- type: wgOrganOption
  id: WGVenomGland
  name: wg-organ-venom-gland
  description: wg-organ-venom-gland-desc
  organ: WGOrganVenomGland     # the organ entity
  slot: wg_innate_venom        # an existing slot (lungs) replaces that organ; a new one adds to it
  hosts: []                    # body part kinds it may go in; empty means any
  delivery: Strike             # uses the "Placement" table
  cost: 4
  active: true
  exclusive: Gland             # one per group
  biotypes: [ Organic ]
  settings:
  - id: venom
    options: [ WGVenomSlow, WGVenomNumb ]
```

An organ slot id must not contain another organ's slot id, or be contained in one. `OnBodyPartInserted` matches slots with
`Contains`, so `wg_innate_lungs` would accept ordinary lungs. A test checks every option.

### Profile

`HumanoidCharacterProfile.InnateOrgans` is an immutable list of picks. A pick is the option ID, its host (kind, side and which
one of that side) and its settings. It holds no costs or components.

It is saved as versioned JSON in a new `profile.innate_organs` column, as `GenitalProfileJson` does. The migration is
`WolfgateInnateOrgans`, for both SQLite and Postgres. Never regenerate it once a server may have run it; add another.
A renamed option needs an entry in `WGLegacyPrototypeIds`.

### Validation

An organ in a limb needs that limb to take organ damage. The chances in `_Onyx/Wounds/wounds.yml` cover the head, torso, arms,
hands, legs and feet, but not `Tail` or `Segment`, so an organ there could never be injured. Add both in step 2. The limb chances
are only 1% to 2% a hit, set when limbs held no organs, so check in playtests that a gland can really be shot out.

`InnateOrganRules.EnsureValid` is shared, runs in the profile's `EnsureValid`, and is used by the studio too. In order:

1. Drop unknown options, wrong biotypes, blacklisted species and unknown settings.
2. Drop a second pick for the same slot or `exclusive` group. A cybernetic augment in that slot wins.
3. Move a pick whose host is gone to the first valid host. Drop it if there is none.
4. Over the active limit or the budget, drop the most expensive pick until it fits.

The studio shows each problem before saving, so a player never finds out from a missing organ.

## In play

### Building the organs

`InnateOrganSystem.Apply(mob, profile)` runs after `_bodyRig.Apply` in `StationSpawningSystem.SpawnPlayerMob`. The body has
its final biotype and limbs by then, and nothing is equipped yet. It is one marked line, as those two calls are.

- Other paths load a profile without that call: admin and event spawns through `LoadProfile`. Both
  `(BodyComponent, ProfileLoadFinishedEvent)` and `(HumanoidAppearanceComponent, ProfileLoadFinishedEvent)` are taken, so
  those need a second marked call beside `_biotype.Apply` in `SharedHumanoidAppearanceSystem`.
- `Apply` does nothing the second time. `WGInnateOrgansComponent` on the mob records what was built, so a later profile load
  doesn't grow back an organ that was cut out.
- `BodyRigSystem.FitLimbs` can delete and rebuild limbs. On `BodyRigPresentEvent`, organs lost to a refit are rebuilt, and
  organs lost in play are not.

### Grants

**Don't use `OnAdd` for these organs.** It has two faults that matter here:

1. **It survives amputation.** When a limb comes off, `RecursiveBodyUpdate` raises `OrganRemovedFromBodyEvent` for the organs in
   it, but not the `OrganEnableChangedEvent` that takes `OnAdd` components away. A character whose tail was cut off would
   keep its venom. Today's organs sit in the torso and head, so this rarely shows.
2. **It doesn't know who gave what.** Removal deletes the component by type, even if the species or another organ also gave
   it. A Moth that lost added flight muscles would lose its own flight.

Instead, `WGInnateOrganComponent` lists the components it grants, and `InnateOrganGrantSystem` has one method, `Refresh(organ)`,
that is safe to call repeatedly. An organ grants only while it is in a body, enabled and working. These events call it, all
on `WGInnateOrganComponent`, a new component with no other subscribers:

| Event | When |
|---|---|
| `OrganAddedToBodyEvent` | Inserted, or its limb is reattached |
| `OrganRemovedFromBodyEvent` | Cut out, or its limb is severed |
| `OrganEnableChangedEvent` | Damage makes it fail or recover |
| `OrganComponentsModifyEvent` | A body rebuild by `Biotype` or `Augments`, which raises only this |

`WGOrganGrantsComponent` on the body records which organs gave each component. A component that was there before is recorded
as native and never removed. Otherwise it goes when its last source goes.

Changing state lives on the organ. The venom reservoir is a solution on the gland, so a transplanted gland keeps what it holds.

### Flight

- `CEZFlightSystem` adds the flight actions on `MapInit` of `CEControllableFlight` and gives up if `CEZFlyer` isn't there yet.
  Grant `CEZFlyer` first.
- Its removal handler only removes the actions. Call `DeactivateFlight` before taking the components away, or the
  character is left weightless.
- `(CEZFlyerComponent, CEStartFlightAttemptEvent)` belongs to `WGOrbitFlightSystem`. Cancel take-off from
  `(WGInnateOrgansComponent, CEStartFlightAttemptEvent)`.
- The hardsuit rule must reach Moth, Harpy and Avali as soon as it ships, so it lands with their move to native organs.

### Survival gear

Survival boxes are issued by species, so a human with nitrogen lungs would be sent out with oxygen. Two places need changing:

- **Loadouts:** the breather groups in `survival.yml` and `_NF/Loadouts/loadout_effects.yml` use `SpeciesLoadoutEffect`. Replace it with
  a `WGBreathesLoadoutEffect` that reads the picked lungs first and falls back to the same species list.
- **Crash scenario:** `WGCrashScenarioSystem.MatchesBreather` looks for `SpeciesLoadoutEffect` in those groups by type. It must read the
  lungs in the body instead, or every survivor gets the wrong box.

`BiotypeGatesTest` and `CrashEquipmentTest` cover today's behaviour and must still pass.

### Surgery, death and trade

- Organs come out and go in by surgery. Each new slot needs a remove and an insert surgery, as the genital slots have.
- A transplanted organ works in its new body until the end of the round. It is never saved to that character.
- Cloning rebuilds the organs from the profile, as it regrows other organs.
- They have **no resale value**. They are free to choose, so a price would let players farm thalers from their own bodies.
- The health analyzer lists them, and examining shows the visible ones.

## The studio

The picker lives only in the character studio, as a sixth mode, **Organs** (Shift+6). It works on the species' own body, so nobody
has to draw a body to choose lungs. The creator's Body card gets an **Organs** button that opens it there.

- The canvas shows the body with a marker on each part that holds a pick. Clicking a part filters the list to what fits it, and
  dragging a marker to another part moves the organ. The card then says how it is used there and what blocks it.
- The list shows cards by group (breathing, senses, glands, movement, drawbacks): icon, cost, what it does and its limit. An option
  that can't be taken stays visible and says why.
- The top shows the points left and active organs used.
- **Tasks** lists problems, such as "Flight muscles need visible wings".
- **Body stats** adds what the picks change, including the gas the character needs.

On a custom body, a part's inspector gets a **Wing** checkbox. That changes the stored body format, so `BodyRigCodec`
must still read bodies saved without it.

## Build order

Each step is its own pull request and is playable alone.

1. **Lungs.** Options, profile, migration, validation, building, grants, survival gear, and the studio mode with a plain list. Lungs
   need no new ability code, so this step proves everything around them. Includes the small stomach.
2. **Glands.** Placement in any part, the strike table, the reservoir, venom, silk, surgeries, markers and the Random button.
3. **Wings.** Flight muscles, the Wing checkbox, hardsuits. Then Moth, Harpy and Avali get flight muscles as native organs,
   and `CEZFlyer` and `CEControllableFlight` leave their mob prototypes.
4. **More organs.** Night eyes and whatever playtests ask for. Night eyes come late because no component for longer flashes was
   found, so they need new code.
5. **Moving the standard organs.** Lungs in a tail, a heart in a segment. Losing that part is then as deadly as losing the organ,
   which the studio must say plainly.

## Tests

In `Content.Tests/_WG/InnateOrgans` (no server):

- Validation: budget, refund cap, active limit, exclusive groups, missing hosts, unknown IDs.
- Profile JSON: round trip, an empty column, broken JSON, an older version.

In `Content.IntegrationTests/Tests/_WG/InnateOrgans`:

- Each lung breathes its gas and suffocates without it, and the character is issued the matching box.
- **Severing the host takes the ability away; reattaching gives it back.**
- **Removing an organ keeps a component the species or another organ also gives.**
- Every kind of part can hold a gland, its organ can be injured there, and the clothing in the table blocks it.
- No winged flyer takes off in a hardsuit, and putting one on ends the flight. A jetpack still works.
- An organ that fails stops granting, and grants again once it recovers.
- A flyer who loses the muscles in the air falls and is not left weightless.
- A second profile load doesn't grow back a removed organ.
- Every option has a valid organ, slot, host and strings, and no slot id contains another.

Client and Shared code is added, so start a real client and check its log for `Sandbox violation`.
