# MeridianTraits

Character traits ported from Meridian Rift's quirks, picked in the character editor like any other trait. This first
set only covers quirks that run on components Wolfgate already has: Deaf, Pseudobulbar Affect, Illuminated, Fragility,
Rad Fiend, Hardened Soles and the Canine, Avian and Reptilian speech traits.

Entry points: the trait prototypes in `Resources/Prototypes/_WG/MeridianTraits/traits.yml`, and
`WGPermanentDeafSystem`, which puts `DeafComponent` back after a knockout or a deaf status removes it. Avian Traits runs
on `WGSquawkAccentSystem`, which ends about one line in twenty with a squawk.

Fragility and Rad Fiend each add a `DamageProtectionBuff`, as Dermal Armor and Hardened Lymphocytes do. A mob holds
one such component, so `WGDamageBuffSystem` (Traits) merges a second buff's modifiers into it under their own keys. The
three traits are still mutually exclusive; the Dermal Armor implant goes with any of them.

## Hemophagia

Meridian's Hemophagia quirk, as an organ picked in the character studio (InnateOrgans module): the `WGHemophageTumor`
option puts `WGOrganHemophageTumor` in the heart's place, free of charge. Its `diet` setting says whether the tumor
keeps ordinary food down (Masquerade). It can't be surgically removed: the condition is permanent. It was two traits,
`WGHemophagia` and `WGHemophagiaMasquerade`; characters saved with one get the organ when they load. Wolfgate bodies
have no tongue, so `WGHemophageSystem.Settle`, a tick after the body is built, also gives the head a tongue slot
holding `WGOrganHemophageTongue`. While the tumor is in a body, the body carries `WGHemophageComponent`:
no hunger, thirst or breathing (`BreathingImmunity`), no natural blood regeneration (marked in `BloodstreamSystem`),
and wound bleeding at 1.2x (marked in `WoundBleedingSystem`). The tumor corrupts the liver, lungs, stomach and tongue
(`WGTumorCorruptionSystem`), at once on spawn and 60 s after any later transplant; a corrupted organ in a body with no
tumor withers.

Players read how it works on the Hemophages guidebook page (`Resources/ServerInfo/_WG/MeridianTraits/Hemophage.xml`,
under Medical).

Blood is one pool of up to 1000/560 of a normal bloodstream (535.7u for a human's 300u): the bloodstream stays its
usual size so Wolfmed reads a full one, and `WGHemophageComponent.Reserve` holds the rest and tops it up. A hemophage
starts at 430u. Hunger stages follow the pool (`WGHemophageMath.Stage`): Sated from 450u, Fed from 360u, Hungry from
300u, and Starving below one bloodstream, where the bloodstream itself falls, the powers fail, the body slows and
Wolfmed's ordinary blood-loss effects follow. The tumor kills at 60u. Each stage has its alert, and the blood gauge
(`WGHemophageMath.GaugeSeverity`) is laid over the same stages; clicking it gives the exact amount.

Hunger follows exertion. The tumor reads `WGActivitySystem.GetLevel` from the Activity module, which the hemophage
tracks, and interpolates the drain from 0.4u a minute at rest through 0.8u standing and 1.5u walking to 4u sprinting
or fighting (`DrainLevels`, `DrainPerMinute`), capped at the old flat 3.96u. Satiation halves it, dormancy divides it
by ten, and a blood meal's `WGBloodMealDrainModifierComponent` multiplies it. Nothing else pauses it: a body resting
in a closet drains at the resting rate.

Every blood, by every route, goes through one method, `WGHemophageSystem.Intake` (`WGHemophageSystem.Intake.cs`): the
blood resolves to a `wgBloodMeal` from the BloodChemistry module, whose fill, cap, nausea and always-effects apply. A
living donor (`WGBloodIntake.LivingDonor`) fills by the meal's full fill, satiates for 30 minutes when the meal does
and the donor has a mind (`MindContainerComponent.HasMind`; whether the donor is a player never shows), and starts
the meal's boon for 20 minutes and its cost for 10 through `WGBloodMealSystem.Begin`, one meal at a time. Everything
else fills at 0.6 of the meal's fill (thin) and never starts a boon or a cost: cups, syringes, blood food and the
chemical stream (`AbsorbBlood`, swallowed or infused) and a drip of blood (`WolfmedIvDripSystem` asks `BloodRoom`,
`InfusionRoom` and `TryGiveBlood`). Universal globin is the one meal with `thin: false`: drunk, injected, dripped or
from a universal globin pack (`HealingSystem.Hemophage.cs`, marked in `HealingSystem`, and the drip's pack, both
naming `WGUniversalGlobin` to `TryGiveBlood`), it fills by its full worth with no boon, and costs 30 nausea a bite's
worth. Globin metabolised in the chemical stream feeds through `WGHemophageFeed` instead of its `ModifyBloodLevel`,
which the `WGHemophage` condition keeps for other bodies. Animal blood
(monkeys and kobolds included) is the `WGBloodMealAnimal` meal whatever its reagent: half fill, capped at one
bloodstream, and nauseating. A refused meal (hydraulic fluid) is declined by a bite and thrown up from a cup. Gluten's
sugar is `donorOnly`: swallowed or infused it is no blood at all, so a soda feeds nothing. The meals, their fills,
boons and costs are in `Resources/Prototypes/_WG/BloodChemistry/meals.yml`, and the guidebook page lists them. Mail
sometimes brings a hemophage four universal globin packs (`WGMailGoodiesEvent`, marked in the DeltaV `MailSystem`), as Meridian's
quirk mail goodie does.

Private interactions (Intimacy module) have actions that drink too, for partners who turned on Blood drinking. They go
through `WGHemophageSystem.Sip`: a quarter of a bite every ten seconds. Both are warned as the donor runs low, but
nothing stops it, so it can kill.

Feeding: Drain Victim, granted by a corrupted tongue (`WGHemophageDrainerComponent`), so it goes with the tongue: a
3 s bite from a living body being pulled, on a 10 s cooldown so the victim gets a window to break free, and refused
for players who turn off the `WGHemophageDrain` consent toggle. During the bite the victim can't move, break free,
interact, attack, shoot or throw (`WGBeingDrainedSystem`, shared so the victim's client predicts it). Ask to Feed
(`WGHemophageSystem.Ask.cs`) asks a humanoid in reach instead: the donor gets a yes/no window (`WolfmedChoiceEui`) for
20 s, and an accepted feed is a willing one (`WGHemophageSystem.Feed` with `WillingYield`, 1.1): a 3 s do-after on the
hemophage that breaks if either moves away, with no hold on the donor and no consent-toggle check, since the prompt is
the consent. The same person can be asked again only after 90 s (`AskCooldown`), whatever the answer. A no, no answer,
a donor with no player or who can't answer, and a chaplain or garlic eater (who is never shown the prompt) all read the
same to the asker, after a short random wait where nobody is asked, and nothing shows to anyone else. A bite refuses
chaplains and garlic eaters openly, and both refuse the dead. A full bite also
moves `BiteChemicalShare` (a tenth) of the donor's chemical stream into the drinker's, a smaller one less, but never the
Letoferols (`UnsiphonedReagents`), which would spread the Chimera infection. A bitten or fed-from donor carries a bite mark
(`WGBiteMarkComponent`) for ten minutes, an examine line seen from 1.5 tiles or closer. Hungry and starving hemophages
look pale on examine, and the health analyzer shows a hemophage's tumor and reserve in units
(`HealthAnalyzerSystem.Hemophage.cs`, the marked `HemophageReserve` field, `WGHemophageScanRow`).

Powers: Dormant State (a tenth of the blood use, but slow, three times the brute, burn and toxin damage, 1.5 times
the stamina damage through a marked read-back in `StaminaSystem`, and no other powers), Hemokinetic Regeneration (at
half rate from 50 brute and burn), Hemokinetic Clot (the clot reopens when the limb is hurt) and Master of the House
(breathe again, half the stamina, and slower; ending it short of breath hands the lungs back over 40 s). Master of the
House is a safety net, not a refill: it regenerates blood only while the pool is below one bloodstream, and only up
to it, so a hemophage with nobody to feed on doesn't starve.

A corrupted stomach throws up any food not tagged `WGBloodyFood` (or the blood tomato), and a corrupted liver any
drink under 75% drinkable blood, iron, Bloody Mary, Bloodshot or Taste Suppressor (`WGDrankEvent`, marked in
`DrinkSystem`; pills and smoke are left alone). Dormancy and the Taste Suppressor reagent stop that. The masquerade
variant keeps ordinary food and drink down as cover: it gives nothing and adds 10 nausea a meal. The blood dishes,
Bloodshot and Taste Suppressor are in `Resources/Prototypes/_WG/MeridianTraits/hemophage_food.yml`.

Meridian's disgust is stood in for by `WGHemophageComponent.Nausea` (`WGHemophageSystem.Nausea.cs`), limited to what
the tumor finds vile: a blood meal's nausea (universal globin's 30 a bite's worth among them), rejected food (40) and
masqueraded meals (10) raise it, satiating blood settles it, and it fades by 0.5 a second. From 25 it brings stutters
and shakes, at Meridian's rates. Nausea alone never makes a hemophage throw up; only rejected food and drink and a
meal's own vomit effects do. Wolfgate has no
moods, diseases, blood types, lunchbox or Genetic Freak quirk, so Meridian's hooks into those have nothing to attach
to. Peanut butter in the blood cake is sugar here.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/MeridianTraits/Hemophage/HealingSystem.Hemophage.cs`](Hemophage/HealingSystem.Hemophage.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/HealthAnalyzerSystem.Hemophage.cs`](Hemophage/HealthAnalyzerSystem.Hemophage.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGBiteMarkComponent.cs`](Hemophage/WGBiteMarkComponent.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageDrainerComponent.cs`](Hemophage/WGHemophageDrainerComponent.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageFeed.cs`](Hemophage/WGHemophageFeed.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageSystem.Abilities.cs`](Hemophage/WGHemophageSystem.Abilities.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageSystem.Ask.cs`](Hemophage/WGHemophageSystem.Ask.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageSystem.cs`](Hemophage/WGHemophageSystem.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageSystem.Diet.cs`](Hemophage/WGHemophageSystem.Diet.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageSystem.Drain.cs`](Hemophage/WGHemophageSystem.Drain.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageSystem.Examine.cs`](Hemophage/WGHemophageSystem.Examine.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageSystem.Intake.cs`](Hemophage/WGHemophageSystem.Intake.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGHemophageSystem.Nausea.cs`](Hemophage/WGHemophageSystem.Nausea.cs)
- [`Content.Server/_WG/MeridianTraits/Hemophage/WGTumorCorruptionSystem.cs`](Hemophage/WGTumorCorruptionSystem.cs)
- [`Content.Server/_WG/MeridianTraits/WGMailGoodiesEvent.cs`](WGMailGoodiesEvent.cs)
- [`Content.Server/_WG/MeridianTraits/WGPermanentDeafComponent.cs`](WGPermanentDeafComponent.cs)
- [`Content.Server/_WG/MeridianTraits/WGPermanentDeafSystem.cs`](WGPermanentDeafSystem.cs)
- [`Content.Server/_WG/MeridianTraits/WGSquawkAccentComponent.cs`](WGSquawkAccentComponent.cs)
- [`Content.Server/_WG/MeridianTraits/WGSquawkAccentSystem.cs`](WGSquawkAccentSystem.cs)

### Shared

- [`Content.Shared/_WG/MeridianTraits/Hemophage/SharedWGHemophageSystem.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/SharedWGHemophageSystem.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGBeingDrainedComponent.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGBeingDrainedComponent.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGBeingDrainedSystem.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGBeingDrainedSystem.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophage.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophage.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophageComponent.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophageComponent.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophageEvents.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophageEvents.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophageMath.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophageMath.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophageTumorComponent.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGHemophageTumorComponent.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGSuppressTaste.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGSuppressTaste.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGTasteSuppressedComponent.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGTasteSuppressedComponent.cs)
- [`Content.Shared/_WG/MeridianTraits/Hemophage/WGTumorCorruptedComponent.cs`](../../../Content.Shared/_WG/MeridianTraits/Hemophage/WGTumorCorruptedComponent.cs)

### Client

- [`Content.Client/_WG/MeridianTraits/Hemophage/WGHemophageScanRow.cs`](../../../Content.Client/_WG/MeridianTraits/Hemophage/WGHemophageScanRow.cs)
- [`Content.Client/_WG/MeridianTraits/Hemophage/WGHemophageSystem.cs`](../../../Content.Client/_WG/MeridianTraits/Hemophage/WGHemophageSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/MeridianTraits/HemophageFeedingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MeridianTraits/HemophageFeedingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MeridianTraits/HemophageHungerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MeridianTraits/HemophageHungerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MeridianTraits/HemophageTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MeridianTraits/HemophageTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MeridianTraits/MeridianTraitsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MeridianTraits/MeridianTraitsTest.cs)

### Unit tests

- [`Content.Tests/_WG/MeridianTraits/WGHemophageMathTest.cs`](../../../Content.Tests/_WG/MeridianTraits/WGHemophageMathTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/MeridianTraits/consent.yml`](../../../Resources/Prototypes/_WG/MeridianTraits/consent.yml)
- [`Resources/Prototypes/_WG/MeridianTraits/guidebook.yml`](../../../Resources/Prototypes/_WG/MeridianTraits/guidebook.yml)
- [`Resources/Prototypes/_WG/MeridianTraits/hemophage.yml`](../../../Resources/Prototypes/_WG/MeridianTraits/hemophage.yml)
- [`Resources/Prototypes/_WG/MeridianTraits/hemophage_food.yml`](../../../Resources/Prototypes/_WG/MeridianTraits/hemophage_food.yml)
- [`Resources/Prototypes/_WG/MeridianTraits/traits.yml`](../../../Resources/Prototypes/_WG/MeridianTraits/traits.yml)

### Localization

- [`Resources/Locale/en-US/_WG/MeridianTraits/hemophage-guidebook.ftl`](../../../Resources/Locale/en-US/_WG/MeridianTraits/hemophage-guidebook.ftl)
- [`Resources/Locale/en-US/_WG/MeridianTraits/hemophage.ftl`](../../../Resources/Locale/en-US/_WG/MeridianTraits/hemophage.ftl)
- [`Resources/Locale/en-US/_WG/MeridianTraits/traits.ftl`](../../../Resources/Locale/en-US/_WG/MeridianTraits/traits.ftl)

### Textures

- [`Resources/Textures/_WG/MeridianTraits/bloodshot_glass.rsi/`](../../../Resources/Textures/_WG/MeridianTraits/bloodshot_glass.rsi/)
- [`Resources/Textures/_WG/MeridianTraits/hemophage_actions.rsi/`](../../../Resources/Textures/_WG/MeridianTraits/hemophage_actions.rsi/)
- [`Resources/Textures/_WG/MeridianTraits/hemophage_alerts.rsi/`](../../../Resources/Textures/_WG/MeridianTraits/hemophage_alerts.rsi/)
- [`Resources/Textures/_WG/MeridianTraits/hemophage_food.rsi/`](../../../Resources/Textures/_WG/MeridianTraits/hemophage_food.rsi/)
- [`Resources/Textures/_WG/MeridianTraits/hemophage_organs.rsi/`](../../../Resources/Textures/_WG/MeridianTraits/hemophage_organs.rsi/)

### Guidebook

- [`Resources/ServerInfo/_WG/MeridianTraits/Hemophage.md`](../../../Resources/ServerInfo/_WG/MeridianTraits/Hemophage.md)

## Non-modular edits

- [`Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml`](../../../Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml)
  - xmlns:hemophage on the window tag is the hemophage scan row's namespace.
  - a hemophage's tumor and blood reserve, under the readings.
- [`Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml.cs`](../../../Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml.cs): a hemophage's tumor and blood reserve
- [`Content.Server/_DV/Mail/EntitySystems/MailSystem.cs`](../../_DV/Mail/EntitySystems/MailSystem.cs)
  - the recipient's body, so quirks can add mail goodies
  - quirks add their own mail goodies
  - the recipient's body, for quirk mail goodies
- [`Content.Server/_Onyx/Wounds/WoundBleedingSystem.cs`](../../_Onyx/Wounds/WoundBleedingSystem.cs): a hemophage's thin blood runs faster
- [`Content.Server/Body/Systems/BloodstreamSystem.cs`](../../Body/Systems/BloodstreamSystem.cs): a hemophage's blood only comes back by feeding
- [`Content.Server/Medical/HealingSystem.cs`](../../Medical/HealingSystem.cs): a hemophage keeps a pack's blood past a full bloodstream
- [`Content.Server/Medical/HealthAnalyzerSystem.cs`](../../Medical/HealthAnalyzerSystem.cs): a hemophage's tumor and reserve
- [`Content.Server/Nutrition/EntitySystems/DrinkSystem.cs`](../../Nutrition/EntitySystems/DrinkSystem.cs): a hemophage's tumor judges what was drunk
- [`Content.Shared/Damage/Systems/StaminaSystem.cs`](../../../Content.Shared/Damage/Systems/StaminaSystem.cs): handlers may scale the damage, as a dormant hemophage's tumor does
- [`Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs`](../../../Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs): a hemophage's blood reserve in units, null for anyone else
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): drop a trait that excludes one already taken, in either direction
- [`Resources/Prototypes/Guidebook/medical.yml`](../../../Resources/Prototypes/Guidebook/medical.yml): how a hemophage feeds, hungers and is treated

<!-- WOLFGATE-GENERATED END -->
