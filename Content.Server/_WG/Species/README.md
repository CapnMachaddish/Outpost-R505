# Species

Playable species ported from HardLight and Starlight, plus Wolfgate's own Canine. The module holds what they need
beyond the upstream species pipeline: markings (including scars and tattoos any species can use), voices and speech
emotes, languages, metabolizer types, the Skrell damage modifier set, typing indicators, silicon screams, meat, the
Rodentia squeeze under tables, Avali chemistry (amoxla, its auto-injector and the reagent rules that make saline,
dexalin and iron poison Avali while ammonia heals their airloss), and guidebook pages. Its marked edits add the
species to upstream marking, clothing and species prototypes, let Reptilians wear hair and facial hair, and make
explicit clothing layers pick their species states so Avali wear Avali hardsuits. The creator UI is in Humanoid.

Vulpkanin and Canine wear Starlight's Vulpkanin body (`Resources/Textures/_WG/Species/Mobs/Species/Vulpkanin`, written
by `Tools/_WG/LegStyle/port.py`; Canine keeps its own head) and start with Starlight's fox tail and ears. They stand
digitigrade by default; the LegStyle module holds both pairs of legs and the plantigrade option.

Eye markings have their own `Eyes` category, so left and right eyes no longer compete with face markings for the
head's points; no species limits it.

## Marking points

`MarkingSet.RaiseMinimums` gives every species at least 6 points for Head and 2 each for HeadTop, HeadSide and Tail,
if its marking points allow any there, so the species files keep their own numbers. A required default, such as fox
ears, only goes on when the category is empty, not beside the part picked instead of it.

## Mismatched parts

A per-character checkbox in the creator's Body card, saved with the profile, as on Nova Sector. With it on, the
character may wear every species' markings, hair and facial hair, and the skin takes any colour even where the species
limits it to skin tones (`MismatchedPartsRules.SkinColoration`, used by validation, `LoadProfile` and the creator's
skin picker). The species' point budgets still apply, and a
category the species has no points for gets one. Body parts only some species' sprites have (Resomi tail extras,
harpy arm extensions) stay with those species. Random profiles leave it off, and turning it off in the creator drops
whatever only the option allowed.

`MismatchedPartsRules` holds the rules. `MarkingSet.ForProfile` and `OpenPoints` open the budgets, and the
`EnsureSpecies` overload keeps other species' markings; validation, the body (`LoadProfile`), the creator doll and the
creator's marking picker all go through them. Hair and facial hair are saved outside the marking set, so a style the
species can't wear on its own is added as a forced marking after the normal hair path.
`HumanoidAppearanceComponent.MismatchedParts` lets the client draw and colour markings without a species layer.
Few sprites list a `Wings` layer, so the client adds one just above `HeadTop` where it is missing.

A species wears a hair category on its own when its marking points allow it, its sprite set has a layer for it that
takes markings, and it has at least one style; without the option, a species that can't is offered none. The barber
mirror doesn't know about the option yet, so it only offers the species' own hair.

## Chassis

An IPC's body parts are markings. They have their own `Chassis` category, so Head, Chest, Arms and Legs points are
left for ordinary markings; before, a wing or scar filed under Chest swapped the torso out. A chassis holds one part
per body part: `MarkingSet.EnsureChassis` (run from `EnsureDefault`) drops extras and puts the species' default on an
empty part, and the creator's picker swaps a part in place and puts the default back when one is taken off. The
Bishop and Hephaestus limbs other species can wear are chassis parts too, and cost them no points.

## Tests

`ShadekinNightVisionTest` covers Shadekin night vision, `AvaliChemistryTest` and `AvaliClothingTest` the Avali
reagent rules and hardsuits, and `EyeMarkingsTest` the eye markings beside a full head. `MismatchedPartsTest` covers
the option's rules, validation, the saved column, random profiles, and the hair, facial hair and another species'
marking on the bodies and creator dolls of every playable species; `MismatchedPartsBodyTest` a networked body and its
clone, and `MismatchedWingsTest` the two robotic wings on every playable species' body and doll. `HelmetHairTest`
puts a helmet on every species that grows hair. `ChassisMarkingsTest` covers the chassis rules on a body and draws every marking an IPC may pick on its doll
and its own sprite.

Feroxi never need to drink: their thirst has no decay, and `WGNeverThirstyComponent` (server `WGNeverThirstySystem`) tops
it back up to Okay after any drain, a Kelotane overdose included, before their dehydrated lungs can kick in.
`FeroxiThirstTest` covers both.

A lit emergency flare (`WGIgnitionLightComponent`, server `WGIgnitionLightSystem`) switches its server light on, so it
counts toward a Shadekin's light exposure; its drawn light stays client-side.

With a light sensitivity trait, covering eyewear takes one level off the light felt (`WGEyewearShadeSystem`), but never
makes a lit place dark. Eyewear counts if it has flash immunity or eye protection, or `WGSunglassesComponent` for
sunglasses that have neither. Clear glasses and plain HUDs don't count. `EyewearShadeTest` covers it.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Species/ShadekinRegenerationSystem.Wounds.cs`](ShadekinRegenerationSystem.Wounds.cs)
- [`Content.Server/_WG/Species/WGEyewearShadeSystem.cs`](WGEyewearShadeSystem.cs)
- [`Content.Server/_WG/Species/WGIgnitionLightSystem.cs`](WGIgnitionLightSystem.cs)
- [`Content.Server/_WG/Species/WGNeverThirstySystem.cs`](WGNeverThirstySystem.cs)

### Shared

- [`Content.Shared/_WG/Species/HumanoidAppearanceComponent.MismatchedParts.cs`](../../../Content.Shared/_WG/Species/HumanoidAppearanceComponent.MismatchedParts.cs)
- [`Content.Shared/_WG/Species/HumanoidCharacterProfile.MismatchedParts.cs`](../../../Content.Shared/_WG/Species/HumanoidCharacterProfile.MismatchedParts.cs)
- [`Content.Shared/_WG/Species/MarkingSet.Chassis.cs`](../../../Content.Shared/_WG/Species/MarkingSet.Chassis.cs)
- [`Content.Shared/_WG/Species/MarkingSet.Defaults.cs`](../../../Content.Shared/_WG/Species/MarkingSet.Defaults.cs)
- [`Content.Shared/_WG/Species/MarkingSet.Minimums.cs`](../../../Content.Shared/_WG/Species/MarkingSet.Minimums.cs)
- [`Content.Shared/_WG/Species/MarkingSet.MismatchedParts.cs`](../../../Content.Shared/_WG/Species/MarkingSet.MismatchedParts.cs)
- [`Content.Shared/_WG/Species/MismatchedPartsRules.cs`](../../../Content.Shared/_WG/Species/MismatchedPartsRules.cs)
- [`Content.Shared/_WG/Species/SharedHumanoidAppearanceSystem.MismatchedParts.cs`](../../../Content.Shared/_WG/Species/SharedHumanoidAppearanceSystem.MismatchedParts.cs)
- [`Content.Shared/_WG/Species/WGFlashDurationEvent.cs`](../../../Content.Shared/_WG/Species/WGFlashDurationEvent.cs)
- [`Content.Shared/_WG/Species/WGIgnitionLightComponent.cs`](../../../Content.Shared/_WG/Species/WGIgnitionLightComponent.cs)
- [`Content.Shared/_WG/Species/WGNeverThirstyComponent.cs`](../../../Content.Shared/_WG/Species/WGNeverThirstyComponent.cs)
- [`Content.Shared/_WG/Species/WGSpeciesNames.cs`](../../../Content.Shared/_WG/Species/WGSpeciesNames.cs)
- [`Content.Shared/_WG/Species/WGSunglassesComponent.cs`](../../../Content.Shared/_WG/Species/WGSunglassesComponent.cs)

### Client

- [`Content.Client/_WG/Species/ClientClothingSystem.SpeciesStates.cs`](../../../Content.Client/_WG/Species/ClientClothingSystem.SpeciesStates.cs)
- [`Content.Client/_WG/Species/HumanoidAppearanceSystem.MismatchedParts.cs`](../../../Content.Client/_WG/Species/HumanoidAppearanceSystem.MismatchedParts.cs)
- [`Content.Client/_WG/Species/HumanoidAppearanceSystem.Wings.cs`](../../../Content.Client/_WG/Species/HumanoidAppearanceSystem.Wings.cs)
- [`Content.Client/_WG/Species/HumanoidProfileEditor.MismatchedParts.cs`](../../../Content.Client/_WG/Species/HumanoidProfileEditor.MismatchedParts.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Species/AvaliChemistryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/AvaliChemistryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/AvaliClothingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/AvaliClothingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/ChassisMarkingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/ChassisMarkingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/EyeMarkingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/EyeMarkingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/EyewearShadeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/EyewearShadeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/FeroxiThirstTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/FeroxiThirstTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/HairColourTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/HairColourTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/HelmetHairTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/HelmetHairTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/MarkingMinimumsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/MarkingMinimumsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/MismatchedPartsBodyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/MismatchedPartsBodyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/MismatchedPartsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/MismatchedPartsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/MismatchedWingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/MismatchedWingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/NymphMindTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/NymphMindTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/OptionalDefaultMarkingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/OptionalDefaultMarkingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/ProtogenFaceMarkingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/ProtogenFaceMarkingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/RaceBalanceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/RaceBalanceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/ReptilianColdSlowdownTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/ReptilianColdSlowdownTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/ShadekinNightVisionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/ShadekinNightVisionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/SpeciesLoadoutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/SpeciesLoadoutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/SpeciesSettingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/SpeciesSettingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Species/WaggingTailLayersTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Species/WaggingTailLayersTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Species/canine.yml`](../../../Resources/Prototypes/_WG/Species/canine.yml)
- [`Resources/Prototypes/_WG/Species/Chemistry/medicine.yml`](../../../Resources/Prototypes/_WG/Species/Chemistry/medicine.yml)
- [`Resources/Prototypes/_WG/Species/Chemistry/metabolizer_types.yml`](../../../Resources/Prototypes/_WG/Species/Chemistry/metabolizer_types.yml)
- [`Resources/Prototypes/_WG/Species/Damage/modifier_sets.yml`](../../../Resources/Prototypes/_WG/Species/Damage/modifier_sets.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/felinid.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/felinid.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/feroxi.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/feroxi.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/harpy.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/harpy.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/reptilian.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/reptilian.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/scars.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/scars.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/synthliz.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/synthliz.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/tattoos.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Mobs/Customization/Markings/tattoos.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Mobs/Species/canine.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Mobs/Species/canine.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Objects/Consumable/Food/meat.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Objects/Consumable/Food/meat.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Objects/Devices/encoded_audio_implant.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Objects/Devices/encoded_audio_implant.yml)
- [`Resources/Prototypes/_WG/Species/Entities/Objects/Specific/Medical/hypospray.yml`](../../../Resources/Prototypes/_WG/Species/Entities/Objects/Specific/Medical/hypospray.yml)
- [`Resources/Prototypes/_WG/Species/Guidebook/species.yml`](../../../Resources/Prototypes/_WG/Species/Guidebook/species.yml)
- [`Resources/Prototypes/_WG/Species/Loadouts/loadout_effects.yml`](../../../Resources/Prototypes/_WG/Species/Loadouts/loadout_effects.yml)
- [`Resources/Prototypes/_WG/Species/Loadouts/survival.yml`](../../../Resources/Prototypes/_WG/Species/Loadouts/survival.yml)
- [`Resources/Prototypes/_WG/Species/Recipes/Lathes/med_assembler.yml`](../../../Resources/Prototypes/_WG/Species/Recipes/Lathes/med_assembler.yml)
- [`Resources/Prototypes/_WG/Species/Recipes/Reactions/medicine.yml`](../../../Resources/Prototypes/_WG/Species/Recipes/Reactions/medicine.yml)
- [`Resources/Prototypes/_WG/Species/SoundCollections/screams.yml`](../../../Resources/Prototypes/_WG/Species/SoundCollections/screams.yml)
- [`Resources/Prototypes/_WG/Species/tags.yml`](../../../Resources/Prototypes/_WG/Species/tags.yml)
- [`Resources/Prototypes/_WG/Species/typing_indicator.yml`](../../../Resources/Prototypes/_WG/Species/typing_indicator.yml)
- [`Resources/Prototypes/_WG/Species/Voice/speech_emote_sounds.yml`](../../../Resources/Prototypes/_WG/Species/Voice/speech_emote_sounds.yml)
- [`Resources/Prototypes/_WG/Species/Voice/speech_verbs.yml`](../../../Resources/Prototypes/_WG/Species/Voice/speech_verbs.yml)
- [`Resources/Prototypes/_WG/Species/vulpkanin.yml`](../../../Resources/Prototypes/_WG/Species/vulpkanin.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Species/abilities/crawl-under-objects.ftl`](../../../Resources/Locale/en-US/_WG/Species/abilities/crawl-under-objects.ftl)
- [`Resources/Locale/en-US/_WG/Species/chat/managers/chat-language.ftl`](../../../Resources/Locale/en-US/_WG/Species/chat/managers/chat-language.ftl)
- [`Resources/Locale/en-US/_WG/Species/chat/managers/chat-manager.ftl`](../../../Resources/Locale/en-US/_WG/Species/chat/managers/chat-manager.ftl)
- [`Resources/Locale/en-US/_WG/Species/language/implants.ftl`](../../../Resources/Locale/en-US/_WG/Species/language/implants.ftl)
- [`Resources/Locale/en-US/_WG/Species/language/languages.ftl`](../../../Resources/Locale/en-US/_WG/Species/language/languages.ftl)
- [`Resources/Locale/en-US/_WG/Species/languages.ftl`](../../../Resources/Locale/en-US/_WG/Species/languages.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/categories.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/categories.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/feroxi.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/feroxi.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/harpy.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/harpy.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/reptilian.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/reptilian.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/rodentia.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/rodentia.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/scars.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/scars.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/synthliz.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/synthliz.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/tattoos.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/tattoos.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/vox.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/vox.ftl)
- [`Resources/Locale/en-US/_WG/Species/markings/vulpkanin.ftl`](../../../Resources/Locale/en-US/_WG/Species/markings/vulpkanin.ftl)
- [`Resources/Locale/en-US/_WG/Species/metabolism/metabolizer-types.ftl`](../../../Resources/Locale/en-US/_WG/Species/metabolism/metabolizer-types.ftl)
- [`Resources/Locale/en-US/_WG/Species/mismatched-parts.ftl`](../../../Resources/Locale/en-US/_WG/Species/mismatched-parts.ftl)
- [`Resources/Locale/en-US/_WG/Species/reagents/meta/medicine.ftl`](../../../Resources/Locale/en-US/_WG/Species/reagents/meta/medicine.ftl)
- [`Resources/Locale/en-US/_WG/Species/reagents/meta/physical-desc.ftl`](../../../Resources/Locale/en-US/_WG/Species/reagents/meta/physical-desc.ftl)
- [`Resources/Locale/en-US/_WG/Species/reptilian.ftl`](../../../Resources/Locale/en-US/_WG/Species/reptilian.ftl)
- [`Resources/Locale/en-US/_WG/Species/shitmed-species.ftl`](../../../Resources/Locale/en-US/_WG/Species/shitmed-species.ftl)
- [`Resources/Locale/en-US/_WG/Species/species.ftl`](../../../Resources/Locale/en-US/_WG/Species/species.ftl)

### Textures

- [`Resources/Textures/_WG/Species/Effects/speech.rsi/`](../../../Resources/Textures/_WG/Species/Effects/speech.rsi/)
- [`Resources/Textures/_WG/Species/Mobs/Customization/synthliz.rsi/`](../../../Resources/Textures/_WG/Species/Mobs/Customization/synthliz.rsi/)
- [`Resources/Textures/_WG/Species/Mobs/Species/Canine/parts.rsi/`](../../../Resources/Textures/_WG/Species/Mobs/Species/Canine/parts.rsi/)
- [`Resources/Textures/_WG/Species/Mobs/Species/Vulpkanin/parts.rsi/`](../../../Resources/Textures/_WG/Species/Mobs/Species/Vulpkanin/parts.rsi/)
- [`Resources/Textures/_WG/Species/Objects/Specific/Medical/avalipen.rsi/`](../../../Resources/Textures/_WG/Species/Objects/Specific/Medical/avalipen.rsi/)

### Audio

- [`Resources/Audio/_WG/Species/Vulpkanin/attributions.yml`](../../../Resources/Audio/_WG/Species/Vulpkanin/attributions.yml)
- [`Resources/Audio/_WG/Species/Vulpkanin/vulp_scream1.ogg`](../../../Resources/Audio/_WG/Species/Vulpkanin/vulp_scream1.ogg)
- [`Resources/Audio/_WG/Species/Vulpkanin/vulp_scream2.ogg`](../../../Resources/Audio/_WG/Species/Vulpkanin/vulp_scream2.ogg)
- [`Resources/Audio/_WG/Species/Vulpkanin/vulp_scream3.ogg`](../../../Resources/Audio/_WG/Species/Vulpkanin/vulp_scream3.ogg)
- [`Resources/Audio/_WG/Species/Vulpkanin/vulp_scream4.ogg`](../../../Resources/Audio/_WG/Species/Vulpkanin/vulp_scream4.ogg)

### Guidebook

- [`Resources/ServerInfo/_WG/Species/Guidebook/Mobs/Canine.md`](../../../Resources/ServerInfo/_WG/Species/Guidebook/Mobs/Canine.md)

## Non-modular edits

- [`Content.Client/_CE/ZLevels/Core/CEClientZLevelsSystem.cs`](../../../Content.Client/_CE/ZLevels/Core/CEClientZLevelsSystem.cs): only touch the draw depth when the entity takes off or lands
- [`Content.Client/_DV/Abilities/CrawlUnderObjectsSystem.cs`](../../../Content.Client/_DV/Abilities/CrawlUnderObjectsSystem.cs)
  - unused, dropped when this system was reworked to use SpriteSystem
  - documents the sneak depth swap
  - was AppearanceSystem
  - reworked to the Entity\<T>/ref-event pattern and SpriteSystem.SetDrawDepth
- [`Content.Client/_Impstation/Thaven/Eui/MoodContainer.xaml`](../../../Content.Client/_Impstation/Thaven/Eui/MoodContainer.xaml): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/Eui/MoodContainer.xaml.cs`](../../../Content.Client/_Impstation/Thaven/Eui/MoodContainer.xaml.cs): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/Eui/ThavenMoodsEui.cs`](../../../Content.Client/_Impstation/Thaven/Eui/ThavenMoodsEui.cs): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/Eui/ThavenMoodUi.xaml`](../../../Content.Client/_Impstation/Thaven/Eui/ThavenMoodUi.xaml): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/Eui/ThavenMoodUi.xaml.cs`](../../../Content.Client/_Impstation/Thaven/Eui/ThavenMoodUi.xaml.cs)
  - add the row through SetMoods so its buttons are wired and a later rebuild keeps it.
  - copies edited titles and text back onto the tracked moods, so rebuilding the list keeps them
- [`Content.Client/_Impstation/Thaven/MoodDisplay.xaml`](../../../Content.Client/_Impstation/Thaven/MoodDisplay.xaml): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/MoodDisplay.xaml.cs`](../../../Content.Client/_Impstation/Thaven/MoodDisplay.xaml.cs): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/ThavenMoodsBoundUserInterface.cs`](../../../Content.Client/_Impstation/Thaven/ThavenMoodsBoundUserInterface.cs): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/ThavenMoodsMenu.xaml`](../../../Content.Client/_Impstation/Thaven/ThavenMoodsMenu.xaml): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/ThavenMoodsMenu.xaml.cs`](../../../Content.Client/_Impstation/Thaven/ThavenMoodsMenu.xaml.cs): ported from HardLight (Thaven moods)
- [`Content.Client/_Impstation/Thaven/ThavenMoodSystem.cs`](../../../Content.Client/_Impstation/Thaven/ThavenMoodSystem.cs): ported from HardLight (Thaven moods)
- [`Content.Client/_Shitcode/UserActions/Tabs/EmotesTabControl.cs`](../../../Content.Client/_Shitcode/UserActions/Tabs/EmotesTabControl.cs): AllowedEmotes first, matching ChatSystem.AllowedToUseEmote and the emote wheel
- [`Content.Client/_Starlight/Actions/Stasis/StasisFrozenSystem.cs`](../../../Content.Client/_Starlight/Actions/Stasis/StasisFrozenSystem.cs): ported from HardLight (Avali stasis)
- [`Content.Client/_Starlight/Actions/Stasis/StasisSystem.cs`](../../../Content.Client/_Starlight/Actions/Stasis/StasisSystem.cs): ported from HardLight (Avali stasis)
- [`Content.Client/_Starlight/Shadekin/DarkPortalSystem.cs`](../../../Content.Client/_Starlight/Shadekin/DarkPortalSystem.cs): ported from HardLight (Shadekin)
- [`Content.Client/_Starlight/Shadekin/ShadegenSystem.cs`](../../../Content.Client/_Starlight/Shadekin/ShadegenSystem.cs): ported from HardLight (Shadekin)
- [`Content.Client/CartridgeLoader/Cartridges/WantedListUiFragment.cs`](../../../Content.Client/CartridgeLoader/Cartridges/WantedListUiFragment.cs): the name, not the prototype id
- [`Content.Client/Chat/UI/EmotesMenu.xaml.cs`](../../../Content.Client/Chat/UI/EmotesMenu.xaml.cs)
  - matches server ChatSystem.AllowedToUseEmote order (granted bypasses lists)
  - hoisted out of the loop
  - emote filter rewritten to match the server
- [`Content.Client/Clothing/ClientClothingSystem.cs`](../../../Content.Client/Clothing/ClientClothingSystem.cs)
  - a missing species state falls back to the plain one
  - explicit clothingVisuals layers pick their species state too, as in HardLight
  - check the state actually drawn, which may now be the species one
- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs)
  - wings picked with Mismatched Parts have a layer to draw on
  - one point for each category the species has none for
  - keeps other species' markings
  - optional defaults live in the profile
  - hair and beards the species can't wear
  - a layer drawn outside the last full rebuild (say a wag swapped in between) left a still tail behind
  - mismatched parts draw without a species layer
  - removed on the next rebuild whatever drew it
  - mismatched parts are coloured without a species layer
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): lets any species wear every species' markings (HumanoidProfileEditor.MismatchedParts.cs)
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - the first style the option allows
  - any colour with Mismatched parts
  - ported from HardLight, unrestricted skin colour
  - the new species' defaults are saved into the profile, so they can be removed
  - the styles the option allows
- [`Content.Client/StationRecords/GeneralRecord.xaml.cs`](../../../Content.Client/StationRecords/GeneralRecord.xaml.cs): the name, not the prototype id
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs): saves the Mismatched parts option (every species' markings, hair and facial hair)
- [`Content.Server/_DV/Abilities/CrawlUnderObjectsSystem.cs`](../../_DV/Abilities/CrawlUnderObjectsSystem.cs)
  - sneak logic moved to SharedCrawlUnderObjectsSystem, its usings with it
  - server half now only grants the toggle action; rest lives in SharedCrawlUnderObjectsSystem
- [`Content.Server/_HL/Silicons/Synths/Body/SynthBloodstreamSystem.cs`](../../_HL/Silicons/Synths/Body/SynthBloodstreamSystem.cs): ported from HardLight
- [`Content.Server/_HL/Silicons/Synths/Surgery/SynthSurgerySystem.Conditions.cs`](../../_HL/Silicons/Synths/Surgery/SynthSurgerySystem.Conditions.cs): ported from HardLight
- [`Content.Server/_HL/Silicons/Synths/Surgery/SynthSurgerySystem.Steps.cs`](../../_HL/Silicons/Synths/Surgery/SynthSurgerySystem.Steps.cs): ported from HardLight
- [`Content.Server/_HL/Silicons/Synths/SynthShockSystem.cs`](../../_HL/Silicons/Synths/SynthShockSystem.cs): ported from HardLight
- [`Content.Server/_HL/Traits/Physical/LightSensitivitySystem.cs`](../../_HL/Traits/Physical/LightSensitivitySystem.cs)
  - ported from HardLight (Shadekin traits)
  - covering eyewear lowers it
- [`Content.Server/_HL/Traits/Physical/ShadekinRegenerationSystem.cs`](../../_HL/Traits/Physical/ShadekinRegenerationSystem.cs)
  - ported from HardLight (Shadekin traits)
  - partial, for the wound mend
- [`Content.Server/_Impstation/Thaven/ThavenMoodsEui.cs`](../../_Impstation/Thaven/ThavenMoodsEui.cs): ported from HardLight
- [`Content.Server/_Impstation/Thaven/ThavenMoodSystem.cs`](../../_Impstation/Thaven/ThavenMoodSystem.cs): ported from HardLight
- [`Content.Server/_Mono/Temperature/Systems/TemperatureStatusEffectsSystem.cs`](../../_Mono/Temperature/Systems/TemperatureStatusEffectsSystem.cs): an effect's own probability and conditions count, for an occasional popup
- [`Content.Server/_Starlight/Actions/Stasis/StasisFrozenSystem.cs`](../../_Starlight/Actions/Stasis/StasisFrozenSystem.cs): ported from HardLight
- [`Content.Server/_Starlight/Actions/Stasis/StasisSystem.cs`](../../_Starlight/Actions/Stasis/StasisSystem.cs)
  - ported from HardLight
  - dying during the wind-up also cancels it
  - a dead body left the shell invisible for good
  - the wind-up was cancelled; a revival before this fired re-entered stasis with no exit action
  - crit or death and the wind-up timer both exit; the second swapped actions twice
- [`Content.Server/_Starlight/NullSpace/BluespacePulseOnTriggerComponent.cs`](../../_Starlight/NullSpace/BluespacePulseOnTriggerComponent.cs): ported from HardLight
- [`Content.Server/_Starlight/NullSpace/BluespacePulseOnTriggerSystem.cs`](../../_Starlight/NullSpace/BluespacePulseOnTriggerSystem.cs): ported from HardLight
- [`Content.Server/_Starlight/NullSpace/NullPhaseSystem.cs`](../../_Starlight/NullSpace/NullPhaseSystem.cs): ported from HardLight
- [`Content.Server/_Starlight/NullSpace/NullSpaceDrainerComponent.cs`](../../_Starlight/NullSpace/NullSpaceDrainerComponent.cs): ported from HardLight
- [`Content.Server/_Starlight/NullSpace/NullSpaceDrainerSystem.cs`](../../_Starlight/NullSpace/NullSpaceDrainerSystem.cs): ported from HardLight
- [`Content.Server/_Starlight/NullSpace/NullSpacePulledComponent.cs`](../../_Starlight/NullSpace/NullSpacePulledComponent.cs): ported from HardLight
- [`Content.Server/_Starlight/NullSpace/NullSpaceSystem.cs`](../../_Starlight/NullSpace/NullSpaceSystem.cs): NullSpace added this marker but nothing read it, so entities in NullSpace still changed temperature.
- [`Content.Server/_Starlight/NullSpace/ShowNullSpaceSystem.cs`](../../_Starlight/NullSpace/ShowNullSpaceSystem.cs): ported from HardLight
- [`Content.Server/_Starlight/NullSpace/TemperatureImmunityComponent.cs`](../../_Starlight/NullSpace/TemperatureImmunityComponent.cs): ported from HardLight
- [`Content.Server/_Starlight/Shadekin/DarkHubSystem.cs`](../../_Starlight/Shadekin/DarkHubSystem.cs): ported from HardLight
- [`Content.Server/_Starlight/Shadekin/DarkPortalSystem.cs`](../../_Starlight/Shadekin/DarkPortalSystem.cs): ported from HardLight
- [`Content.Server/_Starlight/Shadekin/NullSpaceShuntEvent.cs`](../../_Starlight/Shadekin/NullSpaceShuntEvent.cs): ported from HardLight
- [`Content.Server/_Starlight/Shadekin/ShadegenAffectedComponent.cs`](../../_Starlight/Shadekin/ShadegenAffectedComponent.cs): ported from HardLight
- [`Content.Server/_Starlight/Shadekin/ShadegenSystem.cs`](../../_Starlight/Shadekin/ShadegenSystem.cs): ported from HardLight
- [`Content.Server/_Starlight/Shadekin/ShadekinSystem.Abilities.cs`](../../_Starlight/Shadekin/ShadekinSystem.Abilities.cs): ported from HardLight
- [`Content.Server/_Starlight/Shadekin/ShadekinSystem.Brighteye.cs`](../../_Starlight/Shadekin/ShadekinSystem.Brighteye.cs): ported from HardLight
- [`Content.Server/_Starlight/Shadekin/ShadekinSystem.cs`](../../_Starlight/Shadekin/ShadekinSystem.cs)
  - Wolfgate already has NightVisionComponent here
  - Wolfgate's night vision starts disabled, so adding the component never showed anything.
- [`Content.Server/_Starlight/Shadekin/StationTheDark.cs`](../../_Starlight/Shadekin/StationTheDark.cs): ported from HardLight
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
- [`Content.Server/Species/Systems/NymphSystem.cs`](../../Species/Systems/NymphSystem.cs): before the brain takes the mind along, as this organ is deleted
- [`Content.Server/Speech/EntitySystems/VocalSystem.cs`](../../Speech/EntitySystems/VocalSystem.cs): every species offers Unsexed now, but most Vocal components only list Male and Female.
- [`Content.Shared/_CE/ZLevels/Core/Components/CEZPhysicsComponent.cs`](../../../Content.Shared/_CE/ZLevels/Core/Components/CEZPhysicsComponent.cs): transition-based airborne draw depth
- [`Content.Shared/_DV/Abilities/CrawlUnderObjectsComponent.cs`](../../../Content.Shared/_DV/Abilities/CrawlUnderObjectsComponent.cs)
  - unused after the switch to circle-based squeezing
  - HardLight balance. The Delta-V original dropped the mob under tables instead.
  - sneak state is networked; HardLight circle squeezing replaces the fixture mask list
  - documents the client-only draw depth field
  - HardLight circle squeeze fields
  - unused once sneak state moved onto the networked component fields directly
- [`Content.Shared/_DV/Abilities/SharedCrawlUnderObjectsSystem.cs`](../../../Content.Shared/_DV/Abilities/SharedCrawlUnderObjectsSystem.cs): rewritten as a shared, predicted system with HardLight's squeeze geometry
- [`Content.Shared/_EinsteinEngines/Language/ObfuscationMethods.cs`](../../../Content.Shared/_EinsteinEngines/Language/ObfuscationMethods.cs): the message is upper-cased first, so lower-case chars never matched and nothing scrambled
- [`Content.Shared/_FarHorizons/Damage/HealModifyEvent.cs`](../../../Content.Shared/_FarHorizons/Damage/HealModifyEvent.cs): heal modifiers, ported from HardLight
- [`Content.Shared/_FarHorizons/Damage/UniversalHealModifierComponent.cs`](../../../Content.Shared/_FarHorizons/Damage/UniversalHealModifierComponent.cs): heal modifiers, ported from HardLight
- [`Content.Shared/_FarHorizons/Damage/UniversalHealModifierSystem.cs`](../../../Content.Shared/_FarHorizons/Damage/UniversalHealModifierSystem.cs): heal modifiers, ported from HardLight
- [`Content.Shared/_HL/Silicons/Synths/Body/SynthBloodstreamComponent.cs`](../../../Content.Shared/_HL/Silicons/Synths/Body/SynthBloodstreamComponent.cs): synth body, ported from HardLight
- [`Content.Shared/_HL/Silicons/Synths/Surgery/_Conditions.cs`](../../../Content.Shared/_HL/Silicons/Synths/Surgery/_Conditions.cs): synth surgery, ported from HardLight
- [`Content.Shared/_HL/Silicons/Synths/Surgery/_Markers.cs`](../../../Content.Shared/_HL/Silicons/Synths/Surgery/_Markers.cs): synth surgery, ported from HardLight
- [`Content.Shared/_HL/Silicons/Synths/Surgery/_Organs.cs`](../../../Content.Shared/_HL/Silicons/Synths/Surgery/_Organs.cs): synth surgery, ported from HardLight
- [`Content.Shared/_HL/Silicons/Synths/Surgery/_Steps.cs`](../../../Content.Shared/_HL/Silicons/Synths/Surgery/_Steps.cs): synth surgery, ported from HardLight
- [`Content.Shared/_HL/Silicons/Synths/Surgery/_Tools.cs`](../../../Content.Shared/_HL/Silicons/Synths/Surgery/_Tools.cs): synth surgery, ported from HardLight
- [`Content.Shared/_HL/Silicons/Synths/SynthShockComponent.cs`](../../../Content.Shared/_HL/Silicons/Synths/SynthShockComponent.cs): synth shock, ported from HardLight
- [`Content.Shared/_HL/Traits/Physical/LightSensitivityComponent.cs`](../../../Content.Shared/_HL/Traits/Physical/LightSensitivityComponent.cs): Shadekin traits, ported from HardLight
- [`Content.Shared/_HL/Traits/Physical/ShadekinRegenerationComponent.cs`](../../../Content.Shared/_HL/Traits/Physical/ShadekinRegenerationComponent.cs): Shadekin traits, ported from HardLight
- [`Content.Shared/_Impstation/CCVar/ImpCCVars.cs`](../../../Content.Shared/_Impstation/CCVar/ImpCCVars.cs): Thaven moods, ported from HardLight
- [`Content.Shared/_Impstation/Thaven/HornyMoodsTargetComponent.cs`](../../../Content.Shared/_Impstation/Thaven/HornyMoodsTargetComponent.cs): Thaven moods, ported from HardLight
- [`Content.Shared/_Impstation/Thaven/SharedThavenMoodSystem.cs`](../../../Content.Shared/_Impstation/Thaven/SharedThavenMoodSystem.cs): Thaven moods, ported from HardLight
- [`Content.Shared/_Impstation/Thaven/ThavenMoodPrototype.cs`](../../../Content.Shared/_Impstation/Thaven/ThavenMoodPrototype.cs): Thaven moods, ported from HardLight
- [`Content.Shared/_Impstation/Thaven/ThavenMoodsBoundComponent.cs`](../../../Content.Shared/_Impstation/Thaven/ThavenMoodsBoundComponent.cs): Thaven moods, ported from HardLight
- [`Content.Shared/_Impstation/Thaven/ThavenMoodsEuiState.cs`](../../../Content.Shared/_Impstation/Thaven/ThavenMoodsEuiState.cs): Thaven moods, ported from HardLight
- [`Content.Shared/_Mono/Claws/ClawsSystem.NailClippers.cs`](../../../Content.Shared/_Mono/Claws/ClawsSystem.NailClippers.cs): using a multi-tool in hand switches its mode instead of clipping your own claws
- [`Content.Shared/_Shitmed/Body/Systems/SharedBodySystem.PartAppearance.cs`](../../../Content.Shared/_Shitmed/Body/Systems/SharedBodySystem.PartAppearance.cs): chassis parts sit in their own category
- [`Content.Shared/_Starlight/Actions/Stasis/SharedStasisFrozenSystem.cs`](../../../Content.Shared/_Starlight/Actions/Stasis/SharedStasisFrozenSystem.cs): Avali stasis, ported from HardLight
- [`Content.Shared/_Starlight/Actions/Stasis/SharedStasisSystem.cs`](../../../Content.Shared/_Starlight/Actions/Stasis/SharedStasisSystem.cs): Avali stasis, ported from HardLight
- [`Content.Shared/_Starlight/Actions/Stasis/StasisAnimationEvent.cs`](../../../Content.Shared/_Starlight/Actions/Stasis/StasisAnimationEvent.cs): Avali stasis, ported from HardLight
- [`Content.Shared/_Starlight/Actions/Stasis/StasisComponent.cs`](../../../Content.Shared/_Starlight/Actions/Stasis/StasisComponent.cs): Avali stasis, ported from HardLight
- [`Content.Shared/_Starlight/Actions/Stasis/StasisFrozenComponent.cs`](../../../Content.Shared/_Starlight/Actions/Stasis/StasisFrozenComponent.cs): ported from HardLight
- [`Content.Shared/_Starlight/Humanoid/EyeColor.cs`](../../../Content.Shared/_Starlight/Humanoid/EyeColor.cs): ported from HardLight
- [`Content.Shared/_Starlight/Movement/Components/MovementBodyPartHinderedByShoes.cs`](../../../Content.Shared/_Starlight/Movement/Components/MovementBodyPartHinderedByShoes.cs): ported from HardLight
- [`Content.Shared/_Starlight/Movement/MovementHinderedByShoesSystem.cs`](../../../Content.Shared/_Starlight/Movement/MovementHinderedByShoesSystem.cs): ported from HardLight
- [`Content.Shared/_Starlight/NullSpace/Components/NullPhaseComponent.cs`](../../../Content.Shared/_Starlight/NullSpace/Components/NullPhaseComponent.cs): ported from HardLight
- [`Content.Shared/_Starlight/NullSpace/Components/NullSpaceBlockerComponent.cs`](../../../Content.Shared/_Starlight/NullSpace/Components/NullSpaceBlockerComponent.cs): ported from HardLight
- [`Content.Shared/_Starlight/NullSpace/Components/NullSpaceComponent.cs`](../../../Content.Shared/_Starlight/NullSpace/Components/NullSpaceComponent.cs): ported from HardLight
- [`Content.Shared/_Starlight/NullSpace/Components/ShowNullSpaceComponent.cs`](../../../Content.Shared/_Starlight/NullSpace/Components/ShowNullSpaceComponent.cs): ported from HardLight
- [`Content.Shared/_Starlight/NullSpace/Systems/NullSpaceBlockerSystem.cs`](../../../Content.Shared/_Starlight/NullSpace/Systems/NullSpaceBlockerSystem.cs): ported from HardLight
- [`Content.Shared/_Starlight/NullSpace/Systems/SharedNullSpaceSystem.cs`](../../../Content.Shared/_Starlight/NullSpace/Systems/SharedNullSpaceSystem.cs): ported from HardLight
- [`Content.Shared/_Starlight/NullSpace/Systems/SharedShowNullSpaceSystem.cs`](../../../Content.Shared/_Starlight/NullSpace/Systems/SharedShowNullSpaceSystem.cs): ported from HardLight
- [`Content.Shared/_Starlight/Shadekin/Components/DarkLightComponent.cs`](../../../Content.Shared/_Starlight/Shadekin/Components/DarkLightComponent.cs): ported from HardLight
- [`Content.Shared/_Starlight/Shadekin/Components/DarkPortalComponents.cs`](../../../Content.Shared/_Starlight/Shadekin/Components/DarkPortalComponents.cs): ported from HardLight
- [`Content.Shared/_Starlight/Shadekin/Components/ShadegenComponent.cs`](../../../Content.Shared/_Starlight/Shadekin/Components/ShadegenComponent.cs): ported from HardLight
- [`Content.Shared/_Starlight/Shadekin/Components/ShadekinComponents.cs`](../../../Content.Shared/_Starlight/Shadekin/Components/ShadekinComponents.cs): ported from HardLight
- [`Content.Shared/Chat/Prototypes/EmoteSoundsPrototype.cs`](../../../Content.Shared/Chat/Prototypes/EmoteSoundsPrototype.cs)
  - ported from HardLight, emote sound sets can inherit
  - merge parent sounds into children
- [`Content.Shared/Damage/Systems/DamageableSystem.cs`](../../../Content.Shared/Damage/Systems/DamageableSystem.cs): heal modifiers, ported from HardLight
- [`Content.Shared/Eye/VisibilityFlags.cs`](../../../Content.Shared/Eye/VisibilityFlags.cs): ported from HardLight/Starlight, for Shadekin dark phasing
- [`Content.Shared/Flash/SharedFlashSystem.cs`](../../../Content.Shared/Flash/SharedFlashSystem.cs): some eyes take longer to get over a flash
- [`Content.Shared/Humanoid/HumanoidAppearanceComponent.cs`](../../../Content.Shared/Humanoid/HumanoidAppearanceComponent.cs): every marking layer the client drew, so a rebuild removes all of them
- [`Content.Shared/Humanoid/HumanoidCharacterAppearance.cs`](../../../Content.Shared/Humanoid/HumanoidCharacterAppearance.cs)
  - optional defaults start saved, so they can be removed
  - optional defaults start saved
  - mismatchedParts lets the hair check accept the styles the option opens
  - was new MarkingSet(...), opens the species' closed categories
  - Mismatched parts lets the skin take any colour
  - per-species eye colour, ported from HardLight/Starlight
  - keeps other species' markings
- [`Content.Shared/Humanoid/Markings/MarkingCategories.cs`](../../../Content.Shared/Humanoid/Markings/MarkingCategories.cs)
  - eye markings get their own points instead of sharing the head's
  - IPC body parts get their own points instead of filling the body categories
  - eye markings get their own category
- [`Content.Shared/Humanoid/Markings/MarkingsSet.cs`](../../../Content.Shared/Humanoid/Markings/MarkingsSet.cs)
  - more head and tail markings for every species
  - profile loads skip optional defaults so they can be removed
  - a chassis is one part on each body part, not a default for each spare point
  - optional defaults are saved into new profiles instead
  - a default doesn't join the part picked instead of it
- [`Content.Shared/Humanoid/Prototypes/SpeciesPrototype.cs`](../../../Content.Shared/Humanoid/Prototypes/SpeciesPrototype.cs)
  - ported from HardLight/Starlight, per-species eye colour
  - Unsexed is offered by default
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs)
  - copies keep drawing mismatched hair
  - ported from HardLight/Starlight, constrain eye colour per species
  - Mismatched parts lets the skin take any colour
  - one point for each category the species has none for
  - keeps other species' markings
  - hair and beards the species can't wear
  - optional defaults live in the profile
- [`Content.Shared/Humanoid/SkinColor.cs`](../../../Content.Shared/Humanoid/SkinColor.cs)
  - ported from HardLight
  - ported from HardLight, unrestricted skin colour
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): the option widens the hair check
- [`Content.Shared/Preferences/Loadouts/RoleLoadout.cs`](../../../Content.Shared/Preferences/Loadouts/RoleLoadout.cs)
  - a loadout is held once, and a saved profile may carry the repeats the defaults used to add
  - a default already held is not added again
- [`Content.Shared/Teleportation/Components/PortalComponent.cs`](../../../Content.Shared/Teleportation/Components/PortalComponent.cs): ported from HardLight/Starlight - lets systems veto a portal teleport
- [`Content.Shared/Teleportation/Systems/SharedPortalSystem.cs`](../../../Content.Shared/Teleportation/Systems/SharedPortalSystem.cs): lets a portal refuse a subject (the Shadekin dark portal)
- [`Resources/Audio/_DEN/`](../../../Resources/Audio/_DEN/): The Den species voice sounds, ported in
- [`Resources/Audio/_DEN/Voice/Shadowkin/Emotes/attributions.yml`](../../../Resources/Audio/_DEN/Voice/Shadowkin/Emotes/attributions.yml): ported from HardLight
- [`Resources/Audio/_DEN/Voice/Shadowkin/Talk/attributions.yml`](../../../Resources/Audio/_DEN/Voice/Shadowkin/Talk/attributions.yml): ported from HardLight
- [`Resources/Audio/_EE/`](../../../Resources/Audio/_EE/): Einstein Engines species sounds, ported in
- [`Resources/Audio/_FarHorizons/Voice/Proto/Arachnid/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Arachnid/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Avali/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Avali/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Felionoid/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Felionoid/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Human/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Human/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Moth/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Moth/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Reptilian/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Reptilian/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Resomi/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Resomi/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Shadekin/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Shadekin/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Vox/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Vox/attributions.yml): ported from HardLight
- [`Resources/Audio/_FarHorizons/Voice/Proto/Vulpkanin/attributions.yml`](../../../Resources/Audio/_FarHorizons/Voice/Proto/Vulpkanin/attributions.yml): ported from HardLight
- [`Resources/Audio/_HL/`](../../../Resources/Audio/_HL/): HardLight species sound, ported in
- [`Resources/Audio/_Impstation/Thaven/`](../../../Resources/Audio/_Impstation/Thaven/): Thaven sounds, ported from HardLight in
- [`Resources/Audio/_Impstation/Thaven/attributions.yml`](../../../Resources/Audio/_Impstation/Thaven/attributions.yml): ported from HardLight
- [`Resources/Audio/_RMC14/Voice/`](../../../Resources/Audio/_RMC14/Voice/): RMC14 species voices, ported from HardLight in
- [`Resources/Audio/_RMC14/Voice/Skrell/attributions.yml`](../../../Resources/Audio/_RMC14/Voice/Skrell/attributions.yml): ported from HardLight
- [`Resources/Audio/_Starlight/`](../../../Resources/Audio/_Starlight/): Starlight species sounds, ported in
- [`Resources/Audio/_Starlight/Voice/Avali/attributions.yml`](../../../Resources/Audio/_Starlight/Voice/Avali/attributions.yml): ported from HardLight
- [`Resources/Audio/_Starlight/Voice/Felionoid/attributions.yml`](../../../Resources/Audio/_Starlight/Voice/Felionoid/attributions.yml): ported from HardLight
- [`Resources/Audio/_Starlight/Voice/Shadekin/attributions.yml`](../../../Resources/Audio/_Starlight/Voice/Shadekin/attributions.yml): ported from HardLight
- `Resources/Audio/Machines/robotscream_*.ogg`: Silicon scream sounds (SiliconScreams); Wolfgate-only files at an upstream path.
- [`Resources/Audio/Voice/Resomi/resomi_whistle.ogg`](../../../Resources/Audio/Voice/Resomi/resomi_whistle.ogg): Resomi whistle emote sound, ported from HardLight.
- [`Resources/Audio/Voice/Shadekin/attributions.yml`](../../../Resources/Audio/Voice/Shadekin/attributions.yml): ported from HardLight
- [`Resources/Audio/Voice/Shadekin/shadekin_cry.ogg`](../../../Resources/Audio/Voice/Shadekin/shadekin_cry.ogg): Shadekin cry emote sound, ported from HardLight.
- [`Resources/Fonts/_Starlight/`](../../../Resources/Fonts/_Starlight/): Starlight fonts, ported in
- [`Resources/Locale/en-US/_CD/markings/moth.ftl`](../../../Resources/Locale/en-US/_CD/markings/moth.ftl): ported from HardLight
- [`Resources/Locale/en-US/_CD/markings/reptilian.ftl`](../../../Resources/Locale/en-US/_CD/markings/reptilian.ftl): ported from HardLight
- [`Resources/Locale/en-US/_CD/markings/synthetic.ftl`](../../../Resources/Locale/en-US/_CD/markings/synthetic.ftl): ported from HardLight
- [`Resources/Locale/en-US/_DV/markings/kitsune.ftl`](../../../Resources/Locale/en-US/_DV/markings/kitsune.ftl): ported from HardLight
- [`Resources/Locale/en-US/_DV/markings/thaven.ftl`](../../../Resources/Locale/en-US/_DV/markings/thaven.ftl): ported from HardLight
- [`Resources/Locale/en-US/_EinsteinEngines/chat/managers/chat-language.ftl`](../../../Resources/Locale/en-US/_EinsteinEngines/chat/managers/chat-language.ftl): replaces the retired Siik'maas chat label
- [`Resources/Locale/en-US/_EinsteinEngines/language/languages.ftl`](../../../Resources/Locale/en-US/_EinsteinEngines/language/languages.ftl)
  - adds the Siik'qara language description
  - updates Siik'tajr's roots after the Siik'maas replacement
- [`Resources/Locale/en-US/_EinsteinEngines/traits/language-traits.ftl`](../../../Resources/Locale/en-US/_EinsteinEngines/traits/language-traits.ftl): localizes selectable Siik'qara and Siik'tajr traits
- [`Resources/Locale/en-US/_FarHorizons/markings/protogen_markings.ftl`](../../../Resources/Locale/en-US/_FarHorizons/markings/protogen_markings.ftl)
  - ported from HardLight
  - ported from HardLight - Protogen subspecies markings.
  - per-layer names for the only two-layer marking of the 60.
- [`Resources/Locale/en-US/_FarHorizons/radio/channels.ftl`](../../../Resources/Locale/en-US/_FarHorizons/radio/channels.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Funkystation/datasets/names/thaven_names.ftl`](../../../Resources/Locale/en-US/_Funkystation/datasets/names/thaven_names.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/accessories/human-hair.ftl`](../../../Resources/Locale/en-US/_HL/accessories/human-hair.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/chat/emotes.ftl`](../../../Resources/Locale/en-US/_HL/chat/emotes.ftl): ported from HardLight, display strings for the Marr emote
- [`Resources/Locale/en-US/_HL/markings/felionoid.ftl`](../../../Resources/Locale/en-US/_HL/markings/felionoid.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/markings/generic.ftl`](../../../Resources/Locale/en-US/_HL/markings/generic.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/markings/protogen.ftl`](../../../Resources/Locale/en-US/_HL/markings/protogen.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/markings/reptilian.ftl`](../../../Resources/Locale/en-US/_HL/markings/reptilian.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/markings/shadekin.ftl`](../../../Resources/Locale/en-US/_HL/markings/shadekin.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/markings/synth.ftl`](../../../Resources/Locale/en-US/_HL/markings/synth.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/markings/tattoo.ftl`](../../../Resources/Locale/en-US/_HL/markings/tattoo.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/markings/vulpkanin.ftl`](../../../Resources/Locale/en-US/_HL/markings/vulpkanin.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/markings/wings.ftl`](../../../Resources/Locale/en-US/_HL/markings/wings.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/reagents/biological.ftl`](../../../Resources/Locale/en-US/_HL/reagents/biological.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/reagents/nanites.ftl`](../../../Resources/Locale/en-US/_HL/reagents/nanites.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/species/species.ftl`](../../../Resources/Locale/en-US/_HL/species/species.ftl): ported from HardLight
- [`Resources/Locale/en-US/_HL/traits/traits.ftl`](../../../Resources/Locale/en-US/_HL/traits/traits.ftl): ported from HardLight (Shadekin traits)
- [`Resources/Locale/en-US/_Impstation/accent/nocontractions.ftl`](../../../Resources/Locale/en-US/_Impstation/accent/nocontractions.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/accessories/thaven-hair.ftl`](../../../Resources/Locale/en-US/_Impstation/accessories/thaven-hair.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/flavors/flavor-profiles.ftl`](../../../Resources/Locale/en-US/_Impstation/flavors/flavor-profiles.ftl): strings for the Impstation Thaven flavors.
- [`Resources/Locale/en-US/_Impstation/markings/thaven.ftl`](../../../Resources/Locale/en-US/_Impstation/markings/thaven.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/reagents/biological.ftl`](../../../Resources/Locale/en-US/_Impstation/reagents/biological.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/species/species.ftl`](../../../Resources/Locale/en-US/_Impstation/species/species.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/thavens/horny.ftl`](../../../Resources/Locale/en-US/_Impstation/thavens/horny.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/thavens/no-and.ftl`](../../../Resources/Locale/en-US/_Impstation/thavens/no-and.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/thavens/shared.ftl`](../../../Resources/Locale/en-US/_Impstation/thavens/shared.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/thavens/ui.ftl`](../../../Resources/Locale/en-US/_Impstation/thavens/ui.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/thavens/wildcard.ftl`](../../../Resources/Locale/en-US/_Impstation/thavens/wildcard.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Impstation/thavens/yes-and.ftl`](../../../Resources/Locale/en-US/_Impstation/thavens/yes-and.ftl): ported from HardLight
- [`Resources/Locale/en-US/_NF/accessories/human-hair.ftl`](../../../Resources/Locale/en-US/_NF/accessories/human-hair.ftl): ported from HardLight
- [`Resources/Locale/en-US/_RMC14/chat/species-emotes.ftl`](../../../Resources/Locale/en-US/_RMC14/chat/species-emotes.ftl): ported from HardLight (Skrell)
- [`Resources/Locale/en-US/_RMC14/chat/speech.ftl`](../../../Resources/Locale/en-US/_RMC14/chat/speech.ftl): ported from HardLight (Skrell)
- [`Resources/Locale/en-US/_RMC14/markings/avali.ftl`](../../../Resources/Locale/en-US/_RMC14/markings/avali.ftl): ported from HardLight
- [`Resources/Locale/en-US/_RMC14/markings/reptilian.ftl`](../../../Resources/Locale/en-US/_RMC14/markings/reptilian.ftl): ported from HardLight
- [`Resources/Locale/en-US/_RMC14/species/skrells/names_first.ftl`](../../../Resources/Locale/en-US/_RMC14/species/skrells/names_first.ftl): ported from HardLight (Skrell)
- [`Resources/Locale/en-US/_RMC14/species/skrells/names_last.ftl`](../../../Resources/Locale/en-US/_RMC14/species/skrells/names_last.ftl): ported from HardLight (Skrell)
- [`Resources/Locale/en-US/_RMC14/species/skrells/skrell.ftl`](../../../Resources/Locale/en-US/_RMC14/species/skrells/skrell.ftl): ported from HardLight (Skrell)
- [`Resources/Locale/en-US/_Starlight/accessories/avali-crest.ftl`](../../../Resources/Locale/en-US/_Starlight/accessories/avali-crest.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Starlight/Avali/stasis.ftl`](../../../Resources/Locale/en-US/_Starlight/Avali/stasis.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Starlight/chat/managers/chat-manager.ftl`](../../../Resources/Locale/en-US/_Starlight/chat/managers/chat-manager.ftl): ported from HardLight (Thaven speech verb)
- [`Resources/Locale/en-US/_Starlight/Language/languages.ftl`](../../../Resources/Locale/en-US/_Starlight/Language/languages.ftl): Scratch's strings live in _WG/Species, where Avali share it
- [`Resources/Locale/en-US/_Starlight/markings/avali.ftl`](../../../Resources/Locale/en-US/_Starlight/markings/avali.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Starlight/markings/shadekin.ftl`](../../../Resources/Locale/en-US/_Starlight/markings/shadekin.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Starlight/markings/vulpkanin.ftl`](../../../Resources/Locale/en-US/_Starlight/markings/vulpkanin.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Starlight/reagents/biological.ftl`](../../../Resources/Locale/en-US/_Starlight/reagents/biological.ftl): ported from HardLight
- [`Resources/Locale/en-US/_Starlight/species/shadekin.ftl`](../../../Resources/Locale/en-US/_Starlight/species/shadekin.ftl)
  - ported from HardLight
  - the dark heals nothing without a trait
- [`Resources/Locale/en-US/_Starlight/species/species.ftl`](../../../Resources/Locale/en-US/_Starlight/species/species.ftl): ported from HardLight
- [`Resources/Locale/en-US/Floof/markings/reptilian.ftl`](../../../Resources/Locale/en-US/Floof/markings/reptilian.ftl): ported from HardLight
- [`Resources/Locale/en-US/markings/anthro.ftl`](../../../Resources/Locale/en-US/markings/anthro.ftl): ported from HardLight
- [`Resources/Locale/en-US/markings/earrings.ftl`](../../../Resources/Locale/en-US/markings/earrings.ftl): ported from HardLight
- [`Resources/Locale/en-US/markings/face.ftl`](../../../Resources/Locale/en-US/markings/face.ftl): ported from HardLight
- [`Resources/migration.yml`](../../../Resources/migration.yml): renames Siik'maas and Siik'qara translators to Siik'tajr
- [`Resources/Prototypes/_CD/Entities/Mobs/Customization/Markings/moth.yml`](../../../Resources/Prototypes/_CD/Entities/Mobs/Customization/Markings/moth.yml)
  - ported from HardLight
  - Wolfgate species in the list
- [`Resources/Prototypes/_CD/Entities/Mobs/Customization/Markings/reptilian.yml`](../../../Resources/Prototypes/_CD/Entities/Mobs/Customization/Markings/reptilian.yml)
  - ported from HardLight
  - Wolfgate species in the list
- [`Resources/Prototypes/_CD/Entities/Mobs/Customization/Markings/synthetic.yml`](../../../Resources/Prototypes/_CD/Entities/Mobs/Customization/Markings/synthetic.yml): ported from HardLight
- [`Resources/Prototypes/_DEN/SoundsCollections/Shadowkin/laughs.yml`](../../../Resources/Prototypes/_DEN/SoundsCollections/Shadowkin/laughs.yml): ported from HardLight
- [`Resources/Prototypes/_DEN/SoundsCollections/Shadowkin/screams.yml`](../../../Resources/Prototypes/_DEN/SoundsCollections/Shadowkin/screams.yml): ported from HardLight
- [`Resources/Prototypes/_DV/Actions/types.yml`](../../../Resources/Prototypes/_DV/Actions/types.yml): it only works from on top of one
- [`Resources/Prototypes/_DV/Body/Prototypes/avali.yml`](../../../Resources/Prototypes/_DV/Body/Prototypes/avali.yml): ported from HardLight
- [`Resources/Prototypes/_DV/Body/Prototypes/shadekin.yml`](../../../Resources/Prototypes/_DV/Body/Prototypes/shadekin.yml): ported from HardLight
- [`Resources/Prototypes/_DV/Entities/Mobs/Customization/Markings/kitsune.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Customization/Markings/kitsune.yml): ported from HardLight
- [`Resources/Prototypes/_DV/Entities/Mobs/Customization/Markings/thaven.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Customization/Markings/thaven.yml)
  - ported from HardLight
  - Wolfgate species in the list
- [`Resources/Prototypes/_DV/Entities/Mobs/Customization/Markings/vulpkanin.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Customization/Markings/vulpkanin.yml)
- [`Resources/Prototypes/_DV/Entities/Mobs/Species/chitinid.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Species/chitinid.yml): the language is written for them
- [`Resources/Prototypes/_DV/Entities/Mobs/Species/feroxi.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Species/feroxi.yml)
  - helmets cover the hair
  - was 0.2; Feroxi never get thirsty, so they never dry out either
  - no drain, a Kelotane overdose included, makes a Feroxi thirsty
- [`Resources/Prototypes/_DV/Entities/Mobs/Species/harpy.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Species/harpy.yml)
  - placed under the wings (RArmExtension); unplaced, it drew over them
  - the value without base is overwritten at spawn
  - moved above Hair, as on the in-game harpy
  - horns draw over hair in the character editor
- [`Resources/Prototypes/_DV/Entities/Mobs/Species/rodentia.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Species/rodentia.yml): HardLight balance, squeeze instead of walking under tables
- [`Resources/Prototypes/_DV/Entities/Mobs/Species/skrell.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Species/skrell.yml)
  - psionic components (InnatePsionicPowers, PsionicBonusChance) dropped - Wolfgate has no psionics system.
  - HardLight's GalacticCommon is TauCetiBasic here
  - Warble was RMCSkrellWarble, which shared Warble's trigger words
- [`Resources/Prototypes/_DV/Entities/Mobs/Species/vulpkanin.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Species/vulpkanin.yml)
  - this species has wag-capable tails but had no Wagging Tail action
  - upstream's vulpkanin speech bubble
- [`Resources/Prototypes/_DV/Species/avali.yml`](../../../Resources/Prototypes/_DV/Species/avali.yml)
  - tails are optional so players can go without one
  - was 6, more marking slots
- [`Resources/Prototypes/_DV/Species/chitinid.yml`](../../../Resources/Prototypes/_DV/Species/chitinid.yml)
  - tails are optional so players can go without one
  - was 1, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/_DV/Species/feroxi.yml`](../../../Resources/Prototypes/_DV/Species/feroxi.yml)
  - was 3, more marking slots
  - was 8, more marking slots
  - tails are optional so players can go without one
- [`Resources/Prototypes/_DV/Species/harpy.yml`](../../../Resources/Prototypes/_DV/Species/harpy.yml)
  - tails are optional so players can go without one
  - was 1, which the default ear tuft used up
  - the head tuft is optional, so removing it in the editor sticks
  - was 1, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/_DV/Species/rodentia.yml`](../../../Resources/Prototypes/_DV/Species/rodentia.yml)
  - tails are optional so players can go without one
  - was 8, more marking slots
  - was 2, more marking slots
- [`Resources/Prototypes/_DV/Species/shadekin.yml`](../../../Resources/Prototypes/_DV/Species/shadekin.yml)
  - tails are optional so players can go without one
  - was 10, more marking slots
- [`Resources/Prototypes/_DV/Species/skrell.yml`](../../../Resources/Prototypes/_DV/Species/skrell.yml)
  - ported from HardLight (Skrell)
  - tails are optional so players can go without one
  - was 2, more marking slots
  - was 1, more marking slots
  - was 4, more marking slots
- [`Resources/Prototypes/_DV/Species/vulpkanin.yml`](../../../Resources/Prototypes/_DV/Species/vulpkanin.yml)
  - was MobVulpkaninSprites; Starlight's body on digitigrade legs
  - tails are optional so players can go without one
  - was VulpTail; Starlight's tail for Starlight's body
  - was 3, more marking slots
  - was 8, more marking slots
  - was VulpEar; Starlight's ears for Starlight's body
- [`Resources/Prototypes/_DV/Voice/speech_emote_sounds.yml`](../../../Resources/Prototypes/_DV/Voice/speech_emote_sounds.yml)
  - upstream's vulpkanin scream; was MaleScreams
  - upstream's vulpkanin scream; was FemaleScreams
- [`Resources/Prototypes/_DV/Voice/speech_emotes.yml`](../../../Resources/Prototypes/_DV/Voice/speech_emotes.yml): was the default scream icon
- [`Resources/Prototypes/_EE/Entities/Mobs/Customization/bishop.yml`](../../../Resources/Prototypes/_EE/Entities/Mobs/Customization/bishop.yml)
  - chassis part, was a Head, Chest, Arms or Legs marking
  - added Canine
- [`Resources/Prototypes/_EE/Entities/Mobs/Customization/hephiastos.yml`](../../../Resources/Prototypes/_EE/Entities/Mobs/Customization/hephiastos.yml)
  - chassis part, was a Head, Chest, Arms or Legs marking
  - added Canine
- [`Resources/Prototypes/_EE/Entities/Mobs/Customization/morpheus.yml`](../../../Resources/Prototypes/_EE/Entities/Mobs/Customization/morpheus.yml): chassis part, was a Head, Chest, Arms or Legs marking
- [`Resources/Prototypes/_EE/Entities/Mobs/Customization/shellguard.yml`](../../../Resources/Prototypes/_EE/Entities/Mobs/Customization/shellguard.yml): chassis part, was a Head, Chest, Arms or Legs marking
- [`Resources/Prototypes/_EE/Entities/Mobs/Customization/wardtakahashi.yml`](../../../Resources/Prototypes/_EE/Entities/Mobs/Customization/wardtakahashi.yml): chassis part, was a Head, Chest, Arms or Legs marking
- [`Resources/Prototypes/_EE/Entities/Mobs/Customization/xion.yml`](../../../Resources/Prototypes/_EE/Entities/Mobs/Customization/xion.yml): chassis part, was a Head, Chest, Arms or Legs marking
- [`Resources/Prototypes/_EE/Entities/Mobs/Customization/zenghu.yml`](../../../Resources/Prototypes/_EE/Entities/Mobs/Customization/zenghu.yml): chassis part, was a Head, Chest, Arms or Legs marking
- [`Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/silicon_base.yml`](../../../Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/silicon_base.yml)
  - underwear and genital layers; without them they were added on top of the clothes
  - the IPC inventory has the slot, without a layer it drew over everything
  - wings had no layer and drew over helmets
- [`Resources/Prototypes/_EinsteinEngines/Language/Species-Specific/tajaran.yml`](../../../Resources/Prototypes/_EinsteinEngines/Language/Species-Specific/tajaran.yml)
  - replaces Siik'maas and gives Siik'qara its prefix and trade-dialect syllables
  - gives Siik'tajr its chat prefix
  - needs the body AND the voice.
  - sets the Siik'tajr speech length
- [`Resources/Prototypes/_EinsteinEngines/Objects/Devices/translator_implants.yml`](../../../Resources/Prototypes/_EinsteinEngines/Objects/Devices/translator_implants.yml): renames and localizes the Siik'qara translator implant
- [`Resources/Prototypes/_EinsteinEngines/Objects/Devices/translators.yml`](../../../Resources/Prototypes/_EinsteinEngines/Objects/Devices/translators.yml): renames and localizes the Siik'tajr translator with both language grants
- [`Resources/Prototypes/_EinsteinEngines/Objects/Misc/translator_implanters.yml`](../../../Resources/Prototypes/_EinsteinEngines/Objects/Misc/translator_implanters.yml): renames and localizes the Siik'qara translator implanter
- [`Resources/Prototypes/_EinsteinEngines/Recipes/Lathes/language.yml`](../../../Resources/Prototypes/_EinsteinEngines/Recipes/Lathes/language.yml)
  - renames the Siik'maas translator recipe to Siik'tajr
  - renames the Siik'maas implant recipe
- [`Resources/Prototypes/_EinsteinEngines/Recipes/Lathes/Packs/language.yml`](../../../Resources/Prototypes/_EinsteinEngines/Recipes/Lathes/Packs/language.yml)
  - uses the renamed Tajr translator
  - uses the renamed Qara implant
- [`Resources/Prototypes/_EinsteinEngines/Research/civilianservices.yml`](../../../Resources/Prototypes/_EinsteinEngines/Research/civilianservices.yml)
  - updates the commented translator prototype id
  - updates the commented translator implanter id
- [`Resources/Prototypes/_EinsteinEngines/Recipes/Lathes/Packs/language.yml`](../../../Resources/Prototypes/_EinsteinEngines/Recipes/Lathes/Packs/language.yml): Encoded Audio for organics
- [`Resources/Prototypes/_EinsteinEngines/Species/ipc.yml`](../../../Resources/Prototypes/_EinsteinEngines/Species/ipc.yml)
  - snout markings had no layer to draw on
  - eye markings had no layer to draw on
  - was MobHumanoidMarkingMatchSkin; hair colour is the player's pick
  - chassis parts get their own budget, the body categories are for markings
  - was 3, more marking slots
  - was 8, more marking slots
  - chassis part, was a Head, Chest, Arms or Legs marking
- [`Resources/Prototypes/_EinsteinEngines/Traits/languages.yml`](../../../Resources/Prototypes/_EinsteinEngines/Traits/languages.yml): adds selectable Siik'qara and Siik'tajr language traits
- [`Resources/Prototypes/_EinsteinEngines/Voice/speech_emotes.yml`](../../../Resources/Prototypes/_EinsteinEngines/Voice/speech_emotes.yml): was the default scream icon
- [`Resources/Prototypes/_FarHorizons/Entities/Mobs/Customization/protogen.yml`](../../../Resources/Prototypes/_FarHorizons/Entities/Mobs/Customization/protogen.yml)
  - face markings (LED faces, visors, snouts) belong to the Head and use layering to draw at the RHand, RFoot or LFoot layer.
  - ported from HardLight
  - shaped for this species; was the Proto subspecies' own
  - head-owned face marking drawn at the LFoot layer, so a replaced foot keeps it
  - head-owned face marking drawn at the RHand layer, so a replaced hand keeps it
  - head-owned face marking drawn at the RFoot layer, so a replaced foot keeps it
- [`Resources/Prototypes/_FarHorizons/radio_channels.yml`](../../../Resources/Prototypes/_FarHorizons/radio_channels.yml): ported from HardLight
- [`Resources/Prototypes/_FarHorizons/SoundCollections/disease.yml`](../../../Resources/Prototypes/_FarHorizons/SoundCollections/disease.yml): Protogen subspecies, ported from HardLight
- [`Resources/Prototypes/_FarHorizons/SoundCollections/emotes.yml`](../../../Resources/Prototypes/_FarHorizons/SoundCollections/emotes.yml): Protogen subspecies, ported from HardLight
- [`Resources/Prototypes/_FarHorizons/SoundCollections/screams.yml`](../../../Resources/Prototypes/_FarHorizons/SoundCollections/screams.yml): Protogen subspecies, ported from HardLight
- [`Resources/Prototypes/_Floof/Entities/Mobs/Customization/Markings/anthro.yml`](../../../Resources/Prototypes/_Floof/Entities/Mobs/Customization/Markings/anthro.yml): ported from HardLight
- [`Resources/Prototypes/_Floof/Entities/Mobs/Customization/Markings/anthro_ears.yml`](../../../Resources/Prototypes/_Floof/Entities/Mobs/Customization/Markings/anthro_ears.yml): ported from HardLight
- [`Resources/Prototypes/_Floof/Entities/Mobs/Customization/Markings/anthro_tails.yml`](../../../Resources/Prototypes/_Floof/Entities/Mobs/Customization/Markings/anthro_tails.yml): ported from HardLight
- [`Resources/Prototypes/_Goobstation/Entities/Mobs/Species/tajaran.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Mobs/Species/tajaran.yml): replaces Siik'maas with Siik'Tajr, no Siik'Qara by default since it's like Cajun to them
- [`Resources/Prototypes/_Goobstation/Entities/Mobs/Species/tajaran.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Mobs/Species/tajaran.yml): the shared list has it, and this one replaces that list
- [`Resources/Prototypes/_Goobstation/Species/tajaran.yml`](../../../Resources/Prototypes/_Goobstation/Species/tajaran.yml)
  - tails are optional so players can go without one
  - was 1, more marking slots
  - was 2, more marking slots
- [`Resources/Prototypes/_Goobstation/Species/yowie.yml`](../../../Resources/Prototypes/_Goobstation/Species/yowie.yml)
  - was 1, more marking slots
  - was 2, more marking slots
- [`Resources/Prototypes/_HL/ai_factions.yml`](../../../Resources/Prototypes/_HL/ai_factions.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Body/Organs/skrell.yml`](../../../Resources/Prototypes/_HL/Body/Organs/skrell.yml): ported from HardLight (Skrell)
- [`Resources/Prototypes/_HL/Body/Organs/synth.yml`](../../../Resources/Prototypes/_HL/Body/Organs/synth.yml): HardLight's GalacticCommon is TauCetiBasic here
- [`Resources/Prototypes/_HL/Body/Parts/synth.yml`](../../../Resources/Prototypes/_HL/Body/Parts/synth.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Body/Prototypes/synth.yml`](../../../Resources/Prototypes/_HL/Body/Prototypes/synth.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Damage/containers.yml`](../../../Resources/Prototypes/_HL/Damage/containers.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Damage/modifier_sets.yml`](../../../Resources/Prototypes/_HL/Damage/modifier_sets.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/generic.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/generic.yml)
  - ported from HardLight
  - HardLight put it on Tail, which draws over anatomy facing south
- [`Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/human.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/human.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/protogen.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/protogen.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/reptilian.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/reptilian.yml)
  - ported from HardLight
  - Wolfgate species in the list
- [`Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/shadekin.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/shadekin.yml)
  - eye markings get their own points (was Head)
  - ported from HardLight
- [`Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/synth.yml): eye markings get their own points (was Head)
- [`Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/vulpkanin.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/vulpkanin.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/wings.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Customization/Markings/wings.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Entities/Mobs/Player/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Player/synth.yml): PotentialPsionic dropped - Wolfgate has no psionics system.
- [`Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml)
  - HardLight's blockHypospray/blockInjectOnProjectile/blockReason are dropped
  - HardLight's intrinsicChannels field is dropped
  - HardLight's OfferItem and StunVisuals components are dropped
  - HardLight's GalacticCommon is TauCetiBasic here
- [`Resources/Prototypes/_HL/Reagents/biological.yml`](../../../Resources/Prototypes/_HL/Reagents/biological.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Reagents/nanites.yml`](../../../Resources/Prototypes/_HL/Reagents/nanites.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Species/synth.yml`](../../../Resources/Prototypes/_HL/Species/synth.yml)
  - was 3, more marking slots
  - was 4, more marking slots
- [`Resources/Prototypes/_HL/tags.yml`](../../../Resources/Prototypes/_HL/tags.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Traits/shadekin.yml`](../../../Resources/Prototypes/_HL/Traits/shadekin.yml): ported from HardLight, adapted to Wolfgate's TraitPrototype.
- [`Resources/Prototypes/_HL/Voice/speech_emote_sounds.yml`](../../../Resources/Prototypes/_HL/Voice/speech_emote_sounds.yml): ported from HardLight
- [`Resources/Prototypes/_HL/Voice/speech_emotes.yml`](../../../Resources/Prototypes/_HL/Voice/speech_emotes.yml)
  - ported from HardLight
  - was the default scream icon
- [`Resources/Prototypes/_Impstation/Accents/nocontractions_replacements.yml`](../../../Resources/Prototypes/_Impstation/Accents/nocontractions_replacements.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Actions/spelfs.yml`](../../../Resources/Prototypes/_Impstation/Actions/spelfs.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Body/Organs/thaven.yml`](../../../Resources/Prototypes/_Impstation/Body/Organs/thaven.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Body/Parts/thaven.yml`](../../../Resources/Prototypes/_Impstation/Body/Parts/thaven.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Body/Prototypes/thaven.yml`](../../../Resources/Prototypes/_Impstation/Body/Prototypes/thaven.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Damage/thaven.yml`](../../../Resources/Prototypes/_Impstation/Damage/thaven.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/datasets.yml`](../../../Resources/Prototypes/_Impstation/datasets.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Datasets/Names/thaven.yml`](../../../Resources/Prototypes/_Impstation/Datasets/Names/thaven.yml): converted from HardLight localizedDataset - Wolfgate species use plain datasets.
- [`Resources/Prototypes/_Impstation/Entities/Consumable/Food/meat.yml`](../../../Resources/Prototypes/_Impstation/Entities/Consumable/Food/meat.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/headcovers.yml`](../../../Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/headcovers.yml): add Canine
- [`Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/human_hair.yml`](../../../Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/human_hair.yml): add Canine
- [`Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/misc.yml`](../../../Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/misc.yml)
  - eye markings get their own points (was Head)
  - was Chest, which the tail layer covers
- [`Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/moth.yml`](../../../Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/moth.yml): eye markings get their own points (was Head)
- [`Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/thaven.yml`](../../../Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/thaven.yml)
  - Wolfgate species in the list
  - eye markings get their own points (was Head)
- [`Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/thaven_hair.yml`](../../../Resources/Prototypes/_Impstation/Entities/Mobs/Customization/Markings/thaven_hair.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Entities/Mobs/Player/thaven.yml`](../../../Resources/Prototypes/_Impstation/Entities/Mobs/Player/thaven.yml): PotentialPsionic dropped - Wolfgate has no psionics system.
- [`Resources/Prototypes/_Impstation/Entities/Mobs/Species/thaven.yml`](../../../Resources/Prototypes/_Impstation/Entities/Mobs/Species/thaven.yml): HardLight's GalacticCommon is TauCetiBasic here
- [`Resources/Prototypes/_Impstation/Flavors/flavors.yml`](../../../Resources/Prototypes/_Impstation/Flavors/flavors.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/InventoryTemplates/thaven_inventory_template.yml`](../../../Resources/Prototypes/_Impstation/InventoryTemplates/thaven_inventory_template.yml): HardLight's ACCESSORY/ACCESSORYALT slots are removed
- [`Resources/Prototypes/_Impstation/Reagents/biological.yml`](../../../Resources/Prototypes/_Impstation/Reagents/biological.yml): ported from HardLight.
- [`Resources/Prototypes/_Impstation/Species/thaven.yml`](../../../Resources/Prototypes/_Impstation/Species/thaven.yml)
  - was 5, more marking slots
  - was 6, more marking slots
- [`Resources/Prototypes/_Impstation/Species/Thavens/datasets.yml`](../../../Resources/Prototypes/_Impstation/Species/Thavens/datasets.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Species/Thavens/Moods/horny.yml`](../../../Resources/Prototypes/_Impstation/Species/Thavens/Moods/horny.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Species/Thavens/Moods/hornyemag.yml`](../../../Resources/Prototypes/_Impstation/Species/Thavens/Moods/hornyemag.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Species/Thavens/Moods/no_and.yml`](../../../Resources/Prototypes/_Impstation/Species/Thavens/Moods/no_and.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Species/Thavens/Moods/shared.yml`](../../../Resources/Prototypes/_Impstation/Species/Thavens/Moods/shared.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Species/Thavens/Moods/wildcard.yml`](../../../Resources/Prototypes/_Impstation/Species/Thavens/Moods/wildcard.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/Species/Thavens/Moods/yes_and.yml`](../../../Resources/Prototypes/_Impstation/Species/Thavens/Moods/yes_and.yml): ported from HardLight
- [`Resources/Prototypes/_Impstation/tags.yml`](../../../Resources/Prototypes/_Impstation/tags.yml): ported from HardLight
- [`Resources/Prototypes/_Moffstation/Entities/Mobs/Customization/Markings/tattoos.yml`](../../../Resources/Prototypes/_Moffstation/Entities/Mobs/Customization/Markings/tattoos.yml): eye markings get their own points (was Head)
- [`Resources/Prototypes/_Moffstation/Entities/Mobs/Species/resomi.yml`](../../../Resources/Prototypes/_Moffstation/Entities/Mobs/Species/resomi.yml)
  - the value without base is overwritten at spawn
  - hands and feet over the limbs as on a human, so markings drawn there (protogen lights) show
  - moved from above the limbs
- [`Resources/Prototypes/_Moffstation/Species/resomi.yml`](../../../Resources/Prototypes/_Moffstation/Species/resomi.yml)
  - tails are optional so players can go without one
  - was 6, more marking slots
  - was 4, more marking slots
- [`Resources/Prototypes/_Mono/Entities/Objects/Specific/Science/TechDisks/tech_disks_language.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Specific/Science/TechDisks/tech_disks_language.yml)
  - uses the renamed Tajr translator
  - uses the renamed Qara implant
- [`Resources/Prototypes/_Mono/Entities/Clothing/Eyes/glasses.yml`](../../../Resources/Prototypes/_Mono/Entities/Clothing/Eyes/glasses.yml): helps light sensitivity
- [`Resources/Prototypes/_Mono/Entities/Mobs/Species/asakim.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Species/asakim.yml): the value without base is overwritten at spawn
- [`Resources/Prototypes/_Mono/Entities/Objects/Misc/flares.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Misc/flares.yml): a lit flare's server light counts toward shadekin light exposure
- [`Resources/Prototypes/_Mono/Entities/Objects/Specific/Science/TechDisks/tech_disks_language.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Specific/Science/TechDisks/tech_disks_language.yml): Encoded Audio for organics
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/med_assembler.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/med_assembler.yml): Avali auto-injector (amoxla and tranexamic acid)
- [`Resources/Prototypes/_Mono/Species/asakim.yml`](../../../Resources/Prototypes/_Mono/Species/asakim.yml)
  - tails are optional so players can go without one
  - was 3, more marking slots
  - was 2, more marking slots
- [`Resources/Prototypes/_Mono/Species/protogen.yml`](../../../Resources/Prototypes/_Mono/Species/protogen.yml)
  - was false, so the base species is selectable in the creator
  - tails are optional so players can go without one
  - was 8, more marking slots
- [`Resources/Prototypes/_NF/Body/Organs/avali.yml`](../../../Resources/Prototypes/_NF/Body/Organs/avali.yml): ported from HardLight
- [`Resources/Prototypes/_NF/Body/Organs/goblin_organs.yml`](../../../Resources/Prototypes/_NF/Body/Organs/goblin_organs.yml): both, so raw meat still feeds one and scraps do not poison it
- [`Resources/Prototypes/_NF/Entities/Clothing/Eyes/glasses_punks.yml`](../../../Resources/Prototypes/_NF/Entities/Clothing/Eyes/glasses_punks.yml): helps light sensitivity
- [`Resources/Prototypes/_NF/Entities/Mobs/Customization/Markings/human_hair.yml`](../../../Resources/Prototypes/_NF/Entities/Mobs/Customization/Markings/human_hair.yml): ported from HardLight
- [`Resources/Prototypes/_NF/Entities/Mobs/Species/goblin.yml`](../../../Resources/Prototypes/_NF/Entities/Mobs/Species/goblin.yml): the shared list has it, and this one replaces that list
- [`Resources/Prototypes/_NF/Loadouts/loadout_effects.yml`](../../../Resources/Prototypes/_NF/Loadouts/loadout_effects.yml): the six species the earlier port missed
- [`Resources/Prototypes/_NF/Loadouts/species_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/species_loadout_groups.yml)
  - one more for the Avali auto-injector
  - Avali auto-injector, like the Vox tank
- [`Resources/Prototypes/_NF/Species/goblin_species.yml`](../../../Resources/Prototypes/_NF/Species/goblin_species.yml)
  - was 1, more marking slots
  - was 2, more marking slots
- [`Resources/Prototypes/_RMC14/Actions/types.yml`](../../../Resources/Prototypes/_RMC14/Actions/types.yml): ported from HardLight
- [`Resources/Prototypes/_RMC14/Datasets/skrell_names.yml`](../../../Resources/Prototypes/_RMC14/Datasets/skrell_names.yml): converted from HardLight localizedDataset - Wolfgate species use plain datasets.
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Customization/reptilian.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Customization/reptilian.yml): ported from HardLight
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Markings/avali.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Markings/avali.yml): ported from HardLight
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Markings/skrell.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Markings/skrell.yml)
  - fields with no consumer in this fork removed (see the port notes).
  - eye markings get their own points (was Head)
- [`Resources/Prototypes/_RMC14/SoundCollections/skrell.yml`](../../../Resources/Prototypes/_RMC14/SoundCollections/skrell.yml): ported from HardLight
- [`Resources/Prototypes/_RMC14/Voice/Skrell/skrell_emote_sounds.yml`](../../../Resources/Prototypes/_RMC14/Voice/Skrell/skrell_emote_sounds.yml): the shared Warble emote, played with the Skrell's own sound
- [`Resources/Prototypes/_RMC14/Voice/speech_emotes.yml`](../../../Resources/Prototypes/_RMC14/Voice/speech_emotes.yml)
  - ported from HardLight
  - was the default scream icon
- [`Resources/Prototypes/_Shitmed/Species/kobold.yml`](../../../Resources/Prototypes/_Shitmed/Species/kobold.yml): was 1, more marking slots
- [`Resources/Prototypes/_Shitmed/Species/monkey.yml`](../../../Resources/Prototypes/_Shitmed/Species/monkey.yml): was 1, more marking slots
- [`Resources/Prototypes/_StarLight/Actions/avali.yml`](../../../Resources/Prototypes/_StarLight/Actions/avali.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Actions/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Actions/shadekin.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Alerts/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Alerts/shadekin.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Body/Organs/felionoid.yml`](../../../Resources/Prototypes/_StarLight/Body/Organs/felionoid.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Body/Organs/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Body/Organs/shadekin.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Body/Parts/avali.yml`](../../../Resources/Prototypes/_StarLight/Body/Parts/avali.yml): BurnBodyBehavior here has no popupMessage field.
- [`Resources/Prototypes/_StarLight/Body/Parts/felionoid.yml`](../../../Resources/Prototypes/_StarLight/Body/Parts/felionoid.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Body/Parts/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Body/Parts/shadekin.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Body/Prototypes/felionoid.yml`](../../../Resources/Prototypes/_StarLight/Body/Prototypes/felionoid.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Damage/modifier_sets.yml`](../../../Resources/Prototypes/_StarLight/Damage/modifier_sets.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Datasets/Names/avali_unisex.yml`](../../../Resources/Prototypes/_StarLight/Datasets/Names/avali_unisex.yml): converted from HardLight localizedDataset - Wolfgate species use plain datasets.
- [`Resources/Prototypes/_StarLight/Datasets/Names/felionoid.yml`](../../../Resources/Prototypes/_StarLight/Datasets/Names/felionoid.yml): converted from HardLight localizedDataset - Wolfgate species use plain datasets.
- [`Resources/Prototypes/_StarLight/Datasets/Names/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Datasets/Names/shadekin.yml): converted from HardLight localizedDataset - Wolfgate species use plain datasets.
- [`Resources/Prototypes/_StarLight/Entities/Effects/avali_nanites.yml`](../../../Resources/Prototypes/_StarLight/Entities/Effects/avali_nanites.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Entities/Effects/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Entities/Effects/shadekin.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/avali.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/avali.yml)
  - fields with no consumer in this fork removed (see the port notes).
  - Wolfgate species in the list
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/avali_hair.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/avali_hair.yml)
  - ported from HardLight
  - Wolfgate species in the list
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/felionoid_facial_hair.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/felionoid_facial_hair.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/felionoid_hair.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/felionoid_hair.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/felionoid_parts.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/felionoid_parts.yml)
  - ported from HardLight
  - was [], which stripped it from every species including Felionoid
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/felionoid_tattoos.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/felionoid_tattoos.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/shadekin.yml): Wolfgate species in the list
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/vulpkanin.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Customization/Marking/vulpkanin.yml)
  - ported from HardLight
  - Wolfgate species in the list
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Player/avali.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Player/avali.yml): HardLight's PotentialPsionic is dropped
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Player/felionoid.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Player/felionoid.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Player/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Player/shadekin.yml): HardLight's PotentialPsionic was dropped here - Wolfgate has no psionics system.
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Species/avali.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Species/avali.yml)
  - BurnBodyBehavior here has no popupMessage field.
  - HardLight's GalacticCommon is TauCetiBasic here
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Species/felionoid.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Species/felionoid.yml)
  - HardLight's GalacticCommon is TauCetiBasic here
  - the shared list has it, and this one replaces that list
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Species/shadekin.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Species/shadekin.yml)
  - HardLight's GalacticCommon is TauCetiBasic here
  - the shared list has it, and this one replaces that list
  - ShadekinSystem turns this on in the dark
- [`Resources/Prototypes/_StarLight/fonts.yml`](../../../Resources/Prototypes/_StarLight/fonts.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Language/Animals/carptongue.yml`](../../../Resources/Prototypes/_StarLight/Language/Animals/carptongue.yml): icon and obfuscation font fields dropped
- [`Resources/Prototypes/_StarLight/Language/generic.yml`](../../../Resources/Prototypes/_StarLight/Language/generic.yml)
  - obfuscation font field dropped
  - ported from HardLight
  - Octatrax is a cipher font, unreadable to listeners who understand it
- [`Resources/Prototypes/_StarLight/Language/Species/thaveyan.yml`](../../../Resources/Prototypes/_StarLight/Language/Species/thaveyan.yml): icon and obfuscation font fields dropped
- [`Resources/Prototypes/_StarLight/Reagents/biological.yml`](../../../Resources/Prototypes/_StarLight/Reagents/biological.yml): ported from HardLight.
- [`Resources/Prototypes/_StarLight/SoundCollections/felionoid.yml`](../../../Resources/Prototypes/_StarLight/SoundCollections/felionoid.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/SoundCollections/shadekin.yml`](../../../Resources/Prototypes/_StarLight/SoundCollections/shadekin.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Species/felionoid.yml`](../../../Resources/Prototypes/_StarLight/Species/felionoid.yml)
  - was 1, more marking slots
  - was 4, more marking slots
  - tails are optional so players can go without one
- [`Resources/Prototypes/_StarLight/tags.yml`](../../../Resources/Prototypes/_StarLight/tags.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Voice/speech_emote_sounds.yml`](../../../Resources/Prototypes/_StarLight/Voice/speech_emote_sounds.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Voice/speech_emotes.yml`](../../../Resources/Prototypes/_StarLight/Voice/speech_emotes.yml): was the default scream icon
- [`Resources/Prototypes/_StarLight/Voice/speech_sounds.yml`](../../../Resources/Prototypes/_StarLight/Voice/speech_sounds.yml): ported from HardLight
- [`Resources/Prototypes/_StarLight/Voice/speech_verbs.yml`](../../../Resources/Prototypes/_StarLight/Voice/speech_verbs.yml): ported from HardLight
- [`Resources/Prototypes/Body/Parts/skrell.yml`](../../../Resources/Prototypes/Body/Parts/skrell.yml): ported from HardLight (Skrell)
- [`Resources/Prototypes/Body/Prototypes/skrell.yml`](../../../Resources/Prototypes/Body/Prototypes/skrell.yml): HardLight's OrganCrescentDummy placeholders are dropped
- [`Resources/Prototypes/Entities/Clothing/Eyes/glasses.yml`](../../../Resources/Prototypes/Entities/Clothing/Eyes/glasses.yml): helps light sensitivity
- [`Resources/Prototypes/Entities/Clothing/Eyes/specific.yml`](../../../Resources/Prototypes/Entities/Clothing/Eyes/specific.yml): helps light sensitivity
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/earrings.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/earrings.yml): ported from HardLight
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/face.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/face.yml): ported from HardLight
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/gauze.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/gauze.yml): added Canine
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/genitals.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/genitals.yml): Wolfgate species in the list
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/human_noses.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/human_noses.yml): added Canine
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/tattoos.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/tattoos.yml)
  - eye markings get their own points (was Head)
  - added Canine
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/Vulpkanin/vulpkanin_hair.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/Vulpkanin/vulpkanin_hair.yml): ported from HardLight
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/Vulpkanin/vulpkanin_head.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/Vulpkanin/vulpkanin_head.yml): ported from HardLight
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/Vulpkanin/vulpkanin_limbs.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/Vulpkanin/vulpkanin_limbs.yml): ported from HardLight
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/Vulpkanin/vulpkanin_tail.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/Vulpkanin/vulpkanin_tail.yml): ported from HardLight
- [`Resources/Prototypes/Entities/Objects/Fun/pai.yml`](../../../Resources/Prototypes/Entities/Objects/Fun/pai.yml)
  - uses the active Siik'qara language id
  - gives PAIs Siik'tajr as well
- [`Resources/Prototypes/Entities/Mobs/Species/arachnid.yml`](../../../Resources/Prototypes/Entities/Mobs/Species/arachnid.yml): webs don't slow a spider
- [`Resources/Prototypes/Entities/Mobs/Species/moth.yml`](../../../Resources/Prototypes/Entities/Mobs/Species/moth.yml): the value without base is overwritten at spawn
- [`Resources/Prototypes/Entities/Mobs/Species/reptilian.yml`](../../../Resources/Prototypes/Entities/Mobs/Species/reptilian.yml)
  - helmets cover the hair
  - Purr
  - the cold holds a short drunkenness instead of adding to the timer for as long as it lasts, and a popup says they are too cold
- [`Resources/Prototypes/Entities/Mobs/Species/slime.yml`](../../../Resources/Prototypes/Entities/Mobs/Species/slime.yml): the shared list has it, and this one replaces that list
- [`Resources/Prototypes/Floof/Entities/Mobs/Customization/Markings/reptilian.yml`](../../../Resources/Prototypes/Floof/Entities/Mobs/Customization/Markings/reptilian.yml)
  - ported from HardLight
  - Wolfgate species in the list
- [`Resources/Prototypes/Guidebook/species.yml`](../../../Resources/Prototypes/Guidebook/species.yml)
  - ported from HardLight/Starlight
  - ported from HardLight
  - ported from HardLight/Impstation
- [`Resources/Prototypes/Loadouts/loadout_groups.yml`](../../../Resources/Prototypes/Loadouts/loadout_groups.yml): Avali auto-injector, like the Vox tank
- [`Resources/Prototypes/Loadouts/Miscellaneous/survival.yml`](../../../Resources/Prototypes/Loadouts/Miscellaneous/survival.yml): ported from HardLight/Starlight
- [`Resources/Prototypes/Nyanotrasen/Entities/Mobs/Customization/Markings/moth.yml`](../../../Resources/Prototypes/Nyanotrasen/Entities/Mobs/Customization/Markings/moth.yml): the snow art is greyscale, so players can tint it
- [`Resources/Prototypes/Nyanotrasen/Entities/Mobs/Species/felinid.yml`](../../../Resources/Prototypes/Nyanotrasen/Entities/Mobs/Species/felinid.yml): the shared list has it, and this one replaces that list
- [`Resources/Prototypes/Nyanotrasen/Species/felinid.yml`](../../../Resources/Prototypes/Nyanotrasen/Species/felinid.yml)
  - tails are optional so players can go without one
  - was 4, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/Nyanotrasen/Species/oni.yml`](../../../Resources/Prototypes/Nyanotrasen/Species/oni.yml)
  - was 4, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/Nyanotrasen/Voice/speech_emotes.yml`](../../../Resources/Prototypes/Nyanotrasen/Voice/speech_emotes.yml): was the default scream icon
- [`Resources/Prototypes/Reagents/botany.yml`](../../../Resources/Prototypes/Reagents/botany.yml)
  - ammonia isn't caustic to Avali (Starlight)
  - ammonia heals Avali airloss (Starlight); kept in the Poison group so nobody else metabolises it faster
- [`Resources/Prototypes/Reagents/elements.yml`](../../../Resources/Prototypes/Reagents/elements.yml)
  - iron poisons a body on Avali blood, whatever its heart (Starlight)
  - iron doesn't build Avali blood either; it poisons a body on it
- [`Resources/Prototypes/Reagents/gases.yml`](../../../Resources/Prototypes/Reagents/gases.yml): thaven breathe every gas safely, as in HardLight; the port left these out and they suffocated in station air
- [`Resources/Prototypes/Reagents/medicine.yml`](../../../Resources/Prototypes/Reagents/medicine.yml)
  - dexalin doesn't heal a body on Avali blood, which is ammonia-based, whatever its heart (Starlight)
  - dexalin poisons a body on Avali blood (Starlight), scaled to Mono's 0.2 rate so a unit still does 3/2/2
  - dexalin plus doesn't heal a body on Avali blood, which is ammonia-based, whatever its heart (Starlight)
  - dexalin plus poisons a body on Avali blood harder than dexalin (Starlight; lethal dose 15u)
  - saline is lethal to a body on Avali blood (Starlight); the heart pass doubles the blood restore for everyone else
- [`Resources/Prototypes/Reagents/toxins.yml`](../../../Resources/Prototypes/Reagents/toxins.yml)
  - a goblin eats any scrap
  - a goblin's stomach is an animal's too, which feeds it above already
- [`Resources/Prototypes/Species/arachnid.yml`](../../../Resources/Prototypes/Species/arachnid.yml)
  - tails are optional so players can go without one
  - was 1, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/Species/diona.yml`](../../../Resources/Prototypes/Species/diona.yml)
  - was 2, more marking slots
  - was 1, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/Species/human.yml`](../../../Resources/Prototypes/Species/human.yml)
  - was 1, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/Species/moth.yml`](../../../Resources/Prototypes/Species/moth.yml)
  - tails are optional so players can go without one
  - was 4, more marking slots
- [`Resources/Prototypes/Species/reptilian.yml`](../../../Resources/Prototypes/Species/reptilian.yml)
  - hair layer so reptilian hair is drawn
  - facial hair layer so reptilian facial hair is drawn
  - was true, which hid the shared hair styles from reptilians
  - was 0, reptilians can wear hair
  - was 0, reptilians can wear facial hair
  - tails are optional so players can go without one
  - was 3, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/Species/slime.yml`](../../../Resources/Prototypes/Species/slime.yml)
  - Anycolor skin support for slimes
  - was MobSlimeMarkingFollowSkin; hair colour is the player's pick
  - was MobSlimeMarkingFollowSkin; facial hair colour is the player's pick
  - ported from HardLight, slimes take the head and tail marking slots of other species
  - was 4, more marking slots
  - was 8, more marking slots
- [`Resources/Prototypes/Species/species_weights.yml`](../../../Resources/Prototypes/Species/species_weights.yml)
  - ported from HardLight/Starlight
  - ported from HardLight
  - ported from HardLight/Impstation
- [`Resources/Prototypes/Species/vox.yml`](../../../Resources/Prototypes/Species/vox.yml)
  - was 3, more marking slots
  - was 6, more marking slots
  - was 4, more marking slots
  - tails are optional so players can go without one
- [`Resources/Prototypes/Voice/speech_emote_sounds.yml`](../../../Resources/Prototypes/Voice/speech_emote_sounds.yml)
- [`Resources/Prototypes/Voice/speech_emotes.yml`](../../../Resources/Prototypes/Voice/speech_emotes.yml): was the default scream action icon; this is the open-mouthed face
- [`Resources/ServerInfo/_StarLight/Guidebook/Mobs/Felionoid.md`](../../../Resources/ServerInfo/_StarLight/Guidebook/Mobs/Felionoid.md)
  - ported from HardLight
  - what the species can do
  - hairballs
  - eating mice
  - silent bare feet
  - diet
- [`Resources/ServerInfo/Guidebook/Mobs/_DV/Feroxi.md`](../../../Resources/ServerInfo/Guidebook/Mobs/_DV/Feroxi.md)
  - what their stomach takes
  - they breathe underwater
  - they never get thirsty
- [`Resources/ServerInfo/Guidebook/Mobs/_Mono/MonoReptilian.md`](../../../Resources/ServerInfo/Guidebook/Mobs/_Mono/MonoReptilian.md)
  - huge claws widen gun spread
  - what each body temperature does
  - where the boost starts
  - a campfire is too cool for the boost
- [`Resources/ServerInfo/Guidebook/Mobs/Tajaran.xml`](../../../Resources/ServerInfo/Guidebook/Mobs/Tajaran.xml)
  - pluralize the Tajaran guidebook heading
  - clarify ADS scans and closed-storage counterplay
  - add the Tajaran empire and house lore
  - add the Tajaran lore overview
  - add Tajaran Mandate and house lore
- [`Resources/Textures/_Bubber/`](../../../Resources/Textures/_Bubber/): Bubberstation species and marking sprites, ported in
- [`Resources/Textures/_CD/Mobs/`](../../../Resources/Textures/_CD/Mobs/): Cosmatic Drift mob sprites, ported in
- [`Resources/Textures/_DV/Mobs/Customization/kitsune/`](../../../Resources/Textures/_DV/Mobs/Customization/kitsune/): Kitsune marking sprites, ported in
- [`Resources/Textures/_DV/Mobs/Customization/thaven/`](../../../Resources/Textures/_DV/Mobs/Customization/thaven/): Thaven marking sprites, ported in
- [`Resources/Textures/_EE/Mobs/Customization/Harpy/harpy_wings.rsi/`](../../../Resources/Textures/_EE/Mobs/Customization/Harpy/harpy_wings.rsi/): whitescale_harpy_folded2 state added (meta.json re-serialised).
- [`Resources/Textures/_FarHorizons/Mobs/Customization/`](../../../Resources/Textures/_FarHorizons/Mobs/Customization/): Protogen and subspecies-shaped marking sprites, ported in
- [`Resources/Textures/_Floof/`](../../../Resources/Textures/_Floof/): Floof marking sprites, ported from HardLight in
- [`Resources/Textures/_HL/`](../../../Resources/Textures/_HL/): HardLight species and marking sprites, ported in
- [`Resources/Textures/_Impstation/Mobs/Customization/thaven/`](../../../Resources/Textures/_Impstation/Mobs/Customization/thaven/): Thaven marking sprites, ported from HardLight in
- [`Resources/Textures/_Impstation/Mobs/Species/`](../../../Resources/Textures/_Impstation/Mobs/Species/): Impstation species sprites, ported from HardLight in
- [`Resources/Textures/_Mono/Mobs/Species/Protogen/organs.rsi/`](../../../Resources/Textures/_Mono/Mobs/Species/Protogen/organs.rsi/): Back to Monolith's state list; the tongueforked state left with the protogen subspecies.
- [`Resources/Textures/_NF/Clothing/Head/Hardsuits/maxim_prototype.rsi/`](../../../Resources/Textures/_NF/Clothing/Head/Hardsuits/maxim_prototype.rsi/): Vulpkanin and Feroxi equipped states added.
- [`Resources/Textures/_NF/Mobs/Customization/human_hair.rsi/`](../../../Resources/Textures/_NF/Mobs/Customization/human_hair.rsi/): Extra human hair sprites, ported in
- [`Resources/Textures/_RMC14/Actions/`](../../../Resources/Textures/_RMC14/Actions/): RMC14 action icons, ported from HardLight in
- [`Resources/Textures/_RMC14/Mobs/`](../../../Resources/Textures/_RMC14/Mobs/): RMC14 mob and marking sprites, ported from HardLight in
- [`Resources/Textures/_Starlight/`](../../../Resources/Textures/_Starlight/): Starlight species sprites, ported in
- [`Resources/Textures/Clothing/Head/Hardsuits/atmospherics.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/atmospherics.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/brigmedic.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/brigmedic.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/capspace.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/capspace.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/engineering-white.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/engineering-white.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/engineering.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/engineering.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/luxury.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/luxury.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/maxim.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/maxim.rsi/): Avali, Vulpkanin and Feroxi equipped states added.
- [`Resources/Textures/Clothing/Head/Hardsuits/medical.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/medical.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/paramedhelm.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/paramedhelm.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/rd.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/rd.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/spatiohelm.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/spatiohelm.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/syndicate.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/syndicate.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/syndiecommander.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/syndiecommander.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/syndieelite.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/syndieelite.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Hardsuits/syndiemedic.rsi/`](../../../Resources/Textures/Clothing/Head/Hardsuits/syndiemedic.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Helmets/eva.rsi/`](../../../Resources/Textures/Clothing/Head/Helmets/eva.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Helmets/eva_large.rsi/`](../../../Resources/Textures/Clothing/Head/Helmets/eva_large.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/Head/Helmets/eva_syndicate.rsi/`](../../../Resources/Textures/Clothing/Head/Helmets/eva_syndicate.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/atmospherics.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/atmospherics.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/brigmedic.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/brigmedic.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/capspace.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/capspace.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/engineering-white.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/engineering-white.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/engineering.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/engineering.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/luxury.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/luxury.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/maxim.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/maxim.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/medical.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/medical.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/paramed.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/paramed.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/rd.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/rd.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/spatio.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/spatio.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/syndicate.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/syndicate.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/syndiecommander.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/syndiecommander.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/syndieelite.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/syndieelite.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Hardsuits/syndiemedic.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Hardsuits/syndiemedic.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Suits/eva.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Suits/eva.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Suits/eva_emergency.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Suits/eva_emergency.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/Clothing/OuterClothing/Suits/eva_syndicate.rsi/`](../../../Resources/Textures/Clothing/OuterClothing/Suits/eva_syndicate.rsi/): Avali equipped states added (meta.json re-serialised).
- [`Resources/Textures/DeltaV/`](../../../Resources/Textures/DeltaV/): Delta-V species sprites, ported in
- [`Resources/Textures/Floof/`](../../../Resources/Textures/Floof/): Floof species sprites, ported in
- [`Resources/Textures/Mobs/Customization/earrings.rsi/`](../../../Resources/Textures/Mobs/Customization/earrings.rsi/): Earring marking sprites, ported from HardLight; Wolfgate-only RSI at an upstream path.
- [`Resources/Textures/Mobs/Customization/face.rsi/`](../../../Resources/Textures/Mobs/Customization/face.rsi/): Face marking sprites, ported from HardLight; Wolfgate-only RSI at an upstream path.
- [`Resources/Textures/Mobs/Customization/reptilian_parts.rsi/`](../../../Resources/Textures/Mobs/Customization/reptilian_parts.rsi/): Floof/HardLight horn, fin, neck frill and aquatic and large wagging tail states added (meta.json re-sorted).
- [`Resources/Textures/Mobs/Customization/scars.rsi/`](../../../Resources/Textures/Mobs/Customization/scars.rsi/): Bullet, face and neck scar states added (meta.json re-sorted).
- [`Resources/Textures/Mobs/Customization/tattoos.rsi/`](../../../Resources/Textures/Mobs/Customization/tattoos.rsi/): Moth eye tattoo states added (meta.json re-sorted).
- [`Resources/Textures/Mobs/Customization/Vulpkanin/`](../../../Resources/Textures/Mobs/Customization/Vulpkanin/): Vulpkanin hair, facial hair and marking sprites; Wolfgate-only RSIs at an upstream path.

<!-- WOLFGATE-GENERATED END -->
