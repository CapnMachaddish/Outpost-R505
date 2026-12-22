# BloodChemistry

Every blood has a chemistry: the chemical that rebuilds it and a natural condition under which the body regenerates it
faster. A species' blood sets its chemistry, and players can pick another on the Body card of the character creator
(`Content.Client/_WG/BloodChemistry/BloodChemistryPicker.cs`, under the blood colour). A health analyzer names the
patient's blood and, while it is low, what restores it. The guidebook page is
`Resources/ServerInfo/_WG/BloodChemistry/BloodChemistry.xml`.

A chemistry is a `wgBloodChemistry` prototype (`Resources/Prototypes/_WG/BloodChemistry/chemistries.yml`): its blood
`reagent` (and `otherReagents` that share it), the species it is native to, whether it is `pickable` or `locked`, its
`restoration` chemicals with the primary first, and its natural `routes`. `WGBloodChemistrySystem.GetChemistry` finds a
body's chemistry from its `BloodstreamComponent.BloodReagent`, so species and mob prototypes are not edited; blood no
chemistry names (zombie blood, a machine's hydraulic fluid) has none. One chemistry is the `fallback`, native to every
species no other lists. The system logs an error at load for a reagent, restoration chemical or species two chemistries
claim.

There are no blood groups (the 2026-09-27 decision in `Docs/_WG/Wolfmed/DECISIONS.md`): the chemistry decides what
rebuilds blood and which donor blood a body takes. The pack (entity, tag and stack `Bloodpack`) is the universal globin
pack; by hand, on the drip and in the pod it gives the body's own blood as before. Saline, dexalin,
dexalin plus and iron poison a body whose blood is `AvaliBlood` (the `WGBloodReagent` condition), whatever heart
metabolises them and whatever its species; Vox and Resomi share the chemistry but not the reagent, so none of the four
harms them. A Moyo still takes nothing but deep-blue.

**Transfusion.** `WGBloodChemistrySystem.Transfuse` (`WGBloodChemistrySystem.Transfusion.cs`) takes what a needle puts
straight into the blood out of a solution, up to what fits, and leaves the rest for the chemical stream. The drip's
`InjectSolution` and the syringe (`InjectorSystem.TryInject`) call it. A hypospray also transfuses the globin in
each successful dose through `WGHyposprayInjectedEvent`, even in a dead patient. Donor blood in a hypospray
and the pod's beakers follow their usual rules. Transfusion skips a hemophage (who takes globin and blood as
blood meals), a Moyo, a body with no chemistry and one packs don't treat. `WGUniversalGlobin`
becomes the body's own blood a unit for a unit, and in the chemical stream converts the same way as it metabolises
(Medicine, `ModifyBloodLevel` equal to its rate). Matched donor blood, the chemistry's `reagent` or `otherReagents`,
goes in as volume and heals `DonorBloodlossHealPerUnit` (0.3) Bloodloss a unit through `WolfmedDamageableSystem`, as
deep-blue does. Another chemistry's blood becomes `WGAgglutinatedBlood` in the chemical stream: Poison, 3 Poison and a
unit of blood destroyed (`WGDestroyBlood`) per unit. Matching is on reagent id; a chemistry with `donor: false`
(Gluten, whose reagent is sugar) is neither. `WGGlobinPackSystem` pours one pack into an open refillable container as
globin, the pack's `Healing.ModifyBloodLevel` in units, only if it all fits; it runs before `HealingSystem` on
AfterInteract, and the plasma reserve takes a pack used on a suit on InteractUsing, before either. The recipe is
`reactions.yml`.

**Restoration chemicals.** Each one carries a `ModifyBloodLevel` in its own reagent prototype, gated by the
`WGRestoresBlood` condition, which passes when the reagent being metabolised is in the body's chemistry's `restoration`
list. With `restores: false` it passes for every other body, which is how copper, sulfur, ammonia, liquid nitrogen and
Amoxla spare the bodies they restore and still hurt the rest. Iron and copper were gated by organ type before; a Human
who picks Haemocyanin is restored by copper, not iron. Each is `worksOnTheDead`, as saline
and universal globin are, so a corpse can be refilled before the shock. The standard amount is 0.4 a tick. Ammonoglobin (Vox, Resomi
and Avali, whose `AvaliBlood` shares the chemistry) takes Amoxla at 3 and ammonia at 0.2.

**Natural routes.** `BloodstreamSystem.Update` calls `WGBloodChemistrySystem.NaturalRegen` from its regeneration step,
so a route only costs anything for a living body short of blood, once per bloodstream update. Each route whose condition
holds adds its `amount` times Wolfmed's `BloodRegenFactor`, on top of the baseline regeneration. The route types
(`WGBloodRoute.cs`): Fed and Hydrated (a full stomach or full hydration, above the Okay a mob spawns at, and they spend hunger or thirst), Diet (reagents in the bloodstream or the stomach,
nothing consumed), Light, Dark, Temperature, Radiation, Sleep and Rest. Light and Dark read a shadekin's own light
state, else `ShadekinSystem.GetLightExposure`; open, unroofed ground on a map whose light cycle is in its day counts as
lit. `speciesRequirements` holds conditions a listed species must also meet for its routes to run: an Avali only
regenerates from its diet while its body is at or below 259.15 K (-14 C), colder than the 261 K it rests at. A hemophage has no
regeneration step, so it gets no route.

**Picking.** The profile stores `BloodChemistry` (null for the species' own) in the `blood_chemistry` profile column.
`WGBloodChemistryRules` gives a species' native chemistry and what it is offered: pickable chemistries that don't
blacklist it, and nothing at all when its native one is locked (slime people, Diona, Gingerbread, and Moyo, whose
deep-blue the Moyo module owns). Validation also
drops the pick for a Synthetic character and for one with a `nativeBloodOnly` trait (Hemophagia, whose tumor needs
ordinary `Blood`). The creator hides the dropdown for a Synthetic character; an organic one with nothing to pick still
sees their species' blood, with the dropdown disabled and a line naming the trait or species that fixes it. On profile load the system changes the mob's blood reagent with `BloodstreamSystem.ChangeBloodReagent`
and records the pick and the native reagent in `WGBloodChemistryComponent`; it runs before `WGBloodColourSystem`, which
records the reagent its colour was set for. A null pick on a mob without the component changes nothing, so the default
profile every humanoid loads as it spawns is a no-op.

**Blood meals.** What a blood does to something that drinks it is a `wgBloodMeal` prototype
(`Resources/Prototypes/_WG/BloodChemistry/meals.yml`): the reagents it covers, how much of the volume fills the
drinker (`fill`, `cap`, and `thin`, false only for universal globin, which fills fully by any route), `nausea`,
whether a living donor's blood `satiates`, whether it is `refused`, a `taste` line,
and a boon and a cost, each a list of effects run once a second plus components granted while it lasts. `always`
effects run on every intake, scaled by the volume (deep-blue and zombie blood poison). Every chemistry's blood belongs
to exactly one meal; `WGBloodMealAnimal` and `WGBloodMealUnknown` are found by ID. `WGBloodMealSystem` looks meals up
(`GetMeal`) and runs one active meal per drinker (`Begin`, `End`, `TryGetActive`): the boon and the cost each have
their own end, a granted component the drinker already had is left alone, and nothing ticks on a dead body. The
system itself decides nothing about who drinks; the hemophage trait (`Content.Server/_WG/MeridianTraits`) is the
caller, and reads `WGBloodMealDrainModifierComponent` for the meals that change its hunger.

All amounts, costs and temperature bounds are first values for playtest. A chemistry id is saved on profiles, so
renaming one needs an entry in `Content.Shared/_WG/Prototypes/WGLegacyPrototypeIds.cs`.

## Credits

A C# re-implementation of Meridian Rift's blood types and Unusual Biochemistry quirk, without the A, B, AB, O and
rhesus groups, their compatibility tables or transfusion rejection. The source code is AGPL-3.0; no assets were ported.

- tgstation's `/datum/blood_type`, with a restoration chemical on each type:
  [tgstation #90593](https://github.com/tgstation/tgstation/pull/90593) by Bloop (vinylspiders).
- The restoration hook, the right chemical in a body short of blood turning into blood:
  [tgstation #91054](https://github.com/tgstation/tgstation/pull/91054) by SmArtKar.
- The Unusual Biochemistry quirk, with Haemocyanin, Chlorocruorin, Hemerythrin, Pinnaglobin and Exotic (here
  Melanocruorin) and the manganese reagent: [NovaSector #5195](https://github.com/NovaSector/NovaSector/pull/5195) by
  Bloop (vinylspiders).

- The universal globin pack sprite (`Resources/Textures/_WG/BloodChemistry/globin_pack.rsi`) is the wallening
  blood pack from DeltaV's `medical.rsi`, recoloured magenta: CC-BY-SA-3.0, credited in its `meta.json`.

Coboglobin, Haemovanadin, Cryoglobin, the natural routes and the chemistries of the species bloods are Wolfgate's.
The species bloods are named for what restores them (Argentaglobin for silver, Auroglobin for gold, Sulfoglobin for
sulfur, Ammonoglobin for ammonia) or for what they are (Cytoplasm, Phytoglobin, Gluten). Only the chemistries carry
these names; the blood reagents keep their own.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/BloodChemistry/EntityEffects/WGBloodReagent.cs`](EntityEffects/WGBloodReagent.cs)
- [`Content.Server/_WG/BloodChemistry/EntityEffects/WGDestroyBlood.cs`](EntityEffects/WGDestroyBlood.cs)
- [`Content.Server/_WG/BloodChemistry/EntityEffects/WGLightExposure.cs`](EntityEffects/WGLightExposure.cs)
- [`Content.Server/_WG/BloodChemistry/EntityEffects/WGResting.cs`](EntityEffects/WGResting.cs)
- [`Content.Server/_WG/BloodChemistry/EntityEffects/WGRestoresBlood.cs`](EntityEffects/WGRestoresBlood.cs)
- [`Content.Server/_WG/BloodChemistry/HealthAnalyzerSystem.BloodChemistry.cs`](HealthAnalyzerSystem.BloodChemistry.cs)
- [`Content.Server/_WG/BloodChemistry/WGBloodChemistryComponent.cs`](WGBloodChemistryComponent.cs)
- [`Content.Server/_WG/BloodChemistry/WGBloodChemistrySystem.cs`](WGBloodChemistrySystem.cs)
- [`Content.Server/_WG/BloodChemistry/WGBloodChemistrySystem.Routes.cs`](WGBloodChemistrySystem.Routes.cs)
- [`Content.Server/_WG/BloodChemistry/WGBloodChemistrySystem.Transfusion.cs`](WGBloodChemistrySystem.Transfusion.cs)
- [`Content.Server/_WG/BloodChemistry/WGBloodMealActiveComponent.cs`](WGBloodMealActiveComponent.cs)
- [`Content.Server/_WG/BloodChemistry/WGBloodMealDrainModifierComponent.cs`](WGBloodMealDrainModifierComponent.cs)
- [`Content.Server/_WG/BloodChemistry/WGBloodMealInsulationComponent.cs`](WGBloodMealInsulationComponent.cs)
- [`Content.Server/_WG/BloodChemistry/WGBloodMealSystem.cs`](WGBloodMealSystem.cs)
- [`Content.Server/_WG/BloodChemistry/WGGlobinPackComponent.cs`](WGGlobinPackComponent.cs)
- [`Content.Server/_WG/BloodChemistry/WGGlobinPackSystem.cs`](WGGlobinPackSystem.cs)

### Shared

- [`Content.Shared/_WG/BloodChemistry/HumanoidCharacterProfile.BloodChemistry.cs`](../../../Content.Shared/_WG/BloodChemistry/HumanoidCharacterProfile.BloodChemistry.cs)
- [`Content.Shared/_WG/BloodChemistry/TraitPrototype.BloodChemistry.cs`](../../../Content.Shared/_WG/BloodChemistry/TraitPrototype.BloodChemistry.cs)
- [`Content.Shared/_WG/BloodChemistry/WGBloodChemistryPrototype.cs`](../../../Content.Shared/_WG/BloodChemistry/WGBloodChemistryPrototype.cs)
- [`Content.Shared/_WG/BloodChemistry/WGBloodChemistryRules.cs`](../../../Content.Shared/_WG/BloodChemistry/WGBloodChemistryRules.cs)
- [`Content.Shared/_WG/BloodChemistry/WGBloodChemistryText.cs`](../../../Content.Shared/_WG/BloodChemistry/WGBloodChemistryText.cs)
- [`Content.Shared/_WG/BloodChemistry/WGBloodMealPrototype.cs`](../../../Content.Shared/_WG/BloodChemistry/WGBloodMealPrototype.cs)
- [`Content.Shared/_WG/BloodChemistry/WGBloodRoute.cs`](../../../Content.Shared/_WG/BloodChemistry/WGBloodRoute.cs)

### Client

- [`Content.Client/_WG/BloodChemistry/BloodChemistryPicker.cs`](../../../Content.Client/_WG/BloodChemistry/BloodChemistryPicker.cs)
- [`Content.Client/_WG/BloodChemistry/HumanoidProfileEditor.BloodChemistry.cs`](../../../Content.Client/_WG/BloodChemistry/HumanoidProfileEditor.BloodChemistry.cs)
- [`Content.Client/_WG/BloodChemistry/WGBloodChemistryScanRow.cs`](../../../Content.Client/_WG/BloodChemistry/WGBloodChemistryScanRow.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryApplyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryApplyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryProfileTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryProfileTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryPrototypeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryPrototypeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryRestorationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryRestorationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryRouteTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryRouteTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryTransfusionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodChemistryTransfusionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodMealPrototypeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BloodChemistry/BloodMealPrototypeTest.cs)

### Unit tests

- [`Content.Tests/_WG/BloodChemistry/WGBloodRouteRadiationTest.cs`](../../../Content.Tests/_WG/BloodChemistry/WGBloodRouteRadiationTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/BloodChemistry/chemistries.yml`](../../../Resources/Prototypes/_WG/BloodChemistry/chemistries.yml)
- [`Resources/Prototypes/_WG/BloodChemistry/guidebook.yml`](../../../Resources/Prototypes/_WG/BloodChemistry/guidebook.yml)
- [`Resources/Prototypes/_WG/BloodChemistry/jugs.yml`](../../../Resources/Prototypes/_WG/BloodChemistry/jugs.yml)
- [`Resources/Prototypes/_WG/BloodChemistry/meals.yml`](../../../Resources/Prototypes/_WG/BloodChemistry/meals.yml)
- [`Resources/Prototypes/_WG/BloodChemistry/reactions.yml`](../../../Resources/Prototypes/_WG/BloodChemistry/reactions.yml)
- [`Resources/Prototypes/_WG/BloodChemistry/reagents.yml`](../../../Resources/Prototypes/_WG/BloodChemistry/reagents.yml)

### Localization

- [`Resources/Locale/en-US/_WG/BloodChemistry/analyzer.ftl`](../../../Resources/Locale/en-US/_WG/BloodChemistry/analyzer.ftl)
- [`Resources/Locale/en-US/_WG/BloodChemistry/blood-chemistry.ftl`](../../../Resources/Locale/en-US/_WG/BloodChemistry/blood-chemistry.ftl)
- [`Resources/Locale/en-US/_WG/BloodChemistry/editor.ftl`](../../../Resources/Locale/en-US/_WG/BloodChemistry/editor.ftl)
- [`Resources/Locale/en-US/_WG/BloodChemistry/effects.ftl`](../../../Resources/Locale/en-US/_WG/BloodChemistry/effects.ftl)
- [`Resources/Locale/en-US/_WG/BloodChemistry/meals.ftl`](../../../Resources/Locale/en-US/_WG/BloodChemistry/meals.ftl)
- [`Resources/Locale/en-US/_WG/BloodChemistry/reagents.ftl`](../../../Resources/Locale/en-US/_WG/BloodChemistry/reagents.ftl)
- [`Resources/Locale/en-US/_WG/BloodChemistry/text.ftl`](../../../Resources/Locale/en-US/_WG/BloodChemistry/text.ftl)
- [`Resources/Locale/en-US/_WG/BloodChemistry/transfusion.ftl`](../../../Resources/Locale/en-US/_WG/BloodChemistry/transfusion.ftl)

### Textures

- [`Resources/Textures/_WG/BloodChemistry/globin_pack.rsi/`](../../../Resources/Textures/_WG/BloodChemistry/globin_pack.rsi/)

### Guidebook

- [`Resources/ServerInfo/_WG/BloodChemistry/BloodChemistry.md`](../../../Resources/ServerInfo/_WG/BloodChemistry/BloodChemistry.md)

## Non-modular edits

- [`Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml`](../../../Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml)
  - xmlns:bloodChemistry on the window tag is the blood chemistry row's namespace.
  - a column, so the blood's treatment lines share the readings box.
  - the blood's chemistry as one of the readings, shown when it has one.
  - what restores the blood, under the readings while it is low, and the column's end.
- [`Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml.cs`](../../../Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml.cs): the blood chemistry, with its treatment while blood is low
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): blood chemistry dropdown, filled in by HumanoidProfileEditor.BloodChemistry.cs
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - a trait can need the species' own blood
  - after the traits the species rules out are dropped
  - the new species has its own chemistry and choices
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs): the wgBloodChemistry prototype id, null for the species' own.
- [`Content.Server/Body/Systems/BloodstreamSystem.cs`](../../Body/Systems/BloodstreamSystem.cs)
  - natural blood routes
  - the body's chemistry adds its natural route
- [`Content.Server/Chemistry/EntitySystems/InjectorSystem.cs`](../../Chemistry/EntitySystems/InjectorSystem.cs)
  - globin and donor blood go into the blood, the rest on to the chemical stream
  - the amount injected, counted before the transfusion takes its share
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
- [`Content.Server/Medical/HealthAnalyzerSystem.cs`](../../Medical/HealthAnalyzerSystem.cs): the body's blood chemistry
- [`Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs`](../../../Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs): the body's blood chemistry, null when its blood has none
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): after the biotype and traits, which can rule a pick out
- [`Resources/Prototypes/_Mono/Entities/Structures/Machines/CrocusVendors/crocus_vendors.yml`](../../../Resources/Prototypes/_Mono/Entities/Structures/Machines/CrocusVendors/crocus_vendors.yml): the pack's new name
- [`Resources/Prototypes/Catalog/ReagentDispensers/chemical.yml`](../../../Resources/Prototypes/Catalog/ReagentDispensers/chemical.yml): the three restoration elements the base chemicals can't make
- [`Resources/Prototypes/Entities/Objects/Specific/Medical/healing.yml`](../../../Resources/Prototypes/Entities/Objects/Specific/Medical/healing.yml)
  - the pack holds universal globin, a real fluid
  - the magenta globin pack
  - one pack pours into an open container as universal globin
- [`Resources/Prototypes/Guidebook/medical.yml`](../../../Resources/Prototypes/Guidebook/medical.yml): each blood, what restores it and how it regenerates
- [`Resources/Prototypes/Reagents/botany.yml`](../../../Resources/Prototypes/Reagents/botany.yml)
  - refills a corpse before the shock, as a pack does
  - restores the blood chemistries that name it; Food, which a diona's stomach takes up
  - ammonia doesn't burn the bodies it restores
  - ammonia restores Ammonoglobin at half rate, the slower alternative to Amoxla
- [`Resources/Prototypes/Reagents/elements.yml`](../../../Resources/Prototypes/Reagents/elements.yml)
  - refills a corpse before the shock, as a pack does
  - carbon restores the blood chemistries that name it
  - copper is harmless to the bodies it restores, not to arachnid organs
  - copper restores the blood chemistries that name it, not arachnid organs
  - gold restores the blood chemistries that name it
  - iodine restores the blood chemistries that name it
  - spares an arachnid whose picked blood iron restores
  - iron restores the blood chemistries that name it, not every non-arachnid
  - phosphorus restores the blood chemistries that name it
  - silver restores the blood chemistries that name it
  - sulfur doesn't burn the bodies it restores
  - sulfur restores the blood chemistries that name it; in Poison so it isn't cleared faster
  - sodium restores the blood chemistries that name it
- [`Resources/Prototypes/Reagents/gases.yml`](../../../Resources/Prototypes/Reagents/gases.yml)
  - refills a corpse before the shock, as a pack does
  - oxygen in the bloodstream restores the blood chemistries that name it; lungs only take Gas
  - liquid nitrogen doesn't chill the bodies it restores
  - nitrogen restores the blood chemistries that name it; in Poison so it isn't cleared faster
- [`Resources/Prototypes/Reagents/medicine.yml`](../../../Resources/Prototypes/Reagents/medicine.yml): refills a corpse before the shock, as a pack does
- [`Resources/Prototypes/Stacks/medical_stacks.yml`](../../../Resources/Prototypes/Stacks/medical_stacks.yml): the universal globin pack, its name and its magenta icon

<!-- WOLFGATE-GENERATED END -->
