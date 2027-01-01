# InnateOrgans

Organs a character is born with, picked by the player in the character studio: what they breathe, a venom gland in a
tail or a hand, eyes for the dark, muscles that fly a pair of wings. Picks are paid for from their own points and are
real organs, so they can be hurt, cut out, lost with their limb and transplanted. A pick can also move one of the body's
own organs, such as the heart, to another part.

Players open the studio's **Organs** mode (Shift+6, or the Organs button in the character creator's Body card). They
have 6 points, get up to 4 more from drawbacks, and may take 2 organs with an ability. Synthetic characters
have modules of their own in `modules.yml`, under the same limits. Picked organs stay on top of the list; the rest sit in
closed groups, one line each until clicked, and a search opens every group.
Organs for private interactions (`adult: true`) are free, have a limit of 3 and belong to the
[Intimacy](../Intimacy/README.md) module.

- **A new option** is a `wgOrganOption` prototype and, usually, an organ entity in
  `Resources/Prototypes/_WG/InnateOrgans`. What the organ gives its body goes under `WGInnateOrgan.grants`, never the
  organ's `onAdd`, which survives the loss of a limb.
- **Rules:** `InnateOrganRules` decides which picks a character keeps, on the server and in the studio.
- **Building and grants:** `InnateOrganSystem`. An organ gives its components only while it works in a body, and takes
  back only what neither the species nor another organ gives.
- **Strikes:** `StrikeGlandSystem`. The part a gland is in decides how it strikes and what clothing blocks it.
- **Producer gland:** `ProducerGlandSystem`. Its `product` setting picks silk, spun as arachnids do, or a liquid that builds
  up to 30 u on food and is let out into a container in hand. A new liquid is a line in the organ's `liquids`, one in the
  option's setting and a string. Making it has to cost more hunger than eating it gives.
- **Claws:** `ClawOrganSystem`. The organ grants the Reptilians' `Claws`, which grow and are clipped as theirs are, and sets
  the body's unarmed hit to a Reptilian's until they are lost.
- **Claws as a knife:** `WGClawBladeSystem`. Claws an examine calls medium-sized or longer, a Reptilian's or an organ's, give
  the Cut with Claws action. It holds them out in an empty hand as `WGClawBlade`, an item with everything a knife's tool side
  has, so butchering, slicing, cutting stuck things out and surgery take it as they take a knife. Attacks with it are the
  bare claws' own (`WGClawBladeMeleeSystem`). It goes when the claws are clipped, pulled or lost.
- **Echo ears:** `EchoEarsSystem`. The server sends the places of creatures in range to the one player, and `EchoOverlay`
  draws them. Loud shots within 8 metres add strain that wears off; 12 at once deafen and blur for 6 seconds. Ear
  protection stops it.
- **Night eyes:** `LightBlindEyesSystem` turns the light of the lamps around, which leaves out daylight, into `Glare` from 0
  to 1 while night vision is on: none in an ordinary lit room, about 0.8 in a bright one, 1 right under strong lamps. With
  night vision off there is none. It blurs, widens shots (`GlareAimSystem`) and is drawn by `GlareOverlay`, where a sudden
  rise whites the view out. Sunglasses (`WGSunglasses`) and anything worn that stops flashes stop it, and
  their night vision with it (`ShadedEyesSystem`).
- **Sonar dome and array:** `WGSonarSight` replaces the eyes. Its owner counts as blind (`SonarSightSystem`), and it grants echo
  ears with a longer reach, so clicks, air, deafness and gunfire work the same. Steady clicks are faint and carry 3 tiles, since
  they repeat every 4 seconds.
  - `SonarViewSystem` makes a wave of each click and of every sound the client is playing in the world, as wide as the sound
    is loud. `SonarOverlay` paints the view black and draws the outlines of what a wave has passed, creatures as blank shapes.
    Walls still block it, but a noise behind one shows as a ring. Reduced motion takes away the ring and the static.
  - `SonarWindowFilter` draws every window opened while its owner uses something as raised lines, so a new machine needs no
    work. Paper and photos won't open. A camera monitor needs `ActivatableUIRequiresVision`, as for any blind person.
  - `ShuttleNavControl.Sonar.cs` gives the helm a sweep with blips in place of the radar.
  - It hides things only by not drawing them, so a modified client could still see.
- **Liver, marrow and spleen:** these were traits. `InnateOrganRules.FormerTraits` lists which became what, and
  `WithTraitsAsOrgans` converts a character saved with one when it is loaded or imported.
- **Hemophage tumor:** a heart that makes its owner a hemophage (MeridianTraits module). `nativeBlood` limits it to species
  with ordinary blood and locks their blood type, and `excludes` keeps it from sharing a body with the marrow organs.
- **Silk webs:** a silk gland and the synthetic thread spinner grant `WGWebSpinner`, whose Web up action ties someone to
  the bed they are strapped to, or to a wall beside the tile they lie on, in 6 seconds. `WebSpinnerSystem` buckles them to
  a web on the wall (`webs.yml`), or puts one over the bed. They can struggle loose in a minute (click the alert), and
  others can tear it in 4 seconds or cut it. The sprites are the xenonid nest's, recoloured. Arachnids don't get it.
- **Venoms:** the gland and the synthetic injector offer the same five, in `Resources/Prototypes/_WG/InnateOrgans/reagents.yml`.
- **Drawbacks:** `OrganDrawbackSystem`. Cold blood doesn't shiver, a leaky pump loses hydraulic fluid down to a floor that
  never kills, and a hungry cell drains half again as fast. Thin blood clots slower, in `WoundBleedingSystem`. Glass bones take a
  hit as a harder one in `WoundFractureSystem`, and noisy servos are a `FootstepModifier`. Each sits in an organ the body needs,
  so that nobody takes the points and has it cut out for free; the servos can't be pulled (`WGFixedModule`).
- **Health analyzer:** a picked organ's `note` says what a medic should know, and the row names the part if it isn't the usual
  one. Adult organs aren't listed.
- **Glow skin and light strips:** `GlowOrganSystem` puts a light of the picked colour on the body. It can't be dimmed from 25
  damage up, and a hardsuit covers it. The light doesn't count as light on its owner.
- **Modules:** what a synthetic picks. They come out of and go into the chassis bay, any chassis' and not only one made with
  a place for them, and never into flesh. The toxin injector and thread spinner run on the power cell, and radiation
  shielding halves what reaches the rad collector and core. Adult organs go in a chassis too, but the panel and the bay
  don't list them.
- **Mending:** `OrganMendSurgerySystem` and `OrganMendSystem`. *Repair Modules* on a chassis part and *Heal Added Organs* on
  flesh mend every added organ in the part, and flesh ones even after they failed; a module at 0 is lost. A welder mends a
  module that is out of a body. Neither surgery lists adult organs.
- **Starting gear:** `BreathingGearSystem` starts nitrogen and plasma breathers with a double emergency tank of their gas
  at hand. `survival.yml` has the plasma tanks, box and loadouts.
- **Gills:** lungs of the `Feroxi` metabolizer type. They breathe oxygen, and the water `WGOceanSystem` gives a diver to breathe.
- **Holding breath:** nitrogen and plasma lungs grant `WGHeldBreath` (module `HeldBreath`) with 20 seconds of breath, so their
  owner can take the mask off to eat. Breathing their own gas refills it. A Feroxi keeps its gills' version instead.
- **Flight:** `WingedFlightSystem`. No winged flyer flies in a hardsuit. Moths, Harpies and Avali fly on flight muscles
  in their torso, so these can be lost too.
- **Wing markings:** `wings.yml` lists which markings count as wings. A test fails for one that is named like a wing and
  isn't listed.
- **Limits:** the cvars `wg.innate_organs.budget`, `.max_refund` and `.max_active`, and `wg.intimacy_max_organs` for adult ones.

[DESIGN.md](../../../Docs/_WG/InnateOrgans/DESIGN.md) has the reasons and what to watch in playtests.

Rollback: left alone. The picks are saved in the profile's `innate_organs` column, cost points and no money, and can be changed in the creator at any time.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/InnateOrgans/BreathingGearSystem.cs`](BreathingGearSystem.cs)
- [`Content.Server/_WG/InnateOrgans/ClawOrganSystem.cs`](ClawOrganSystem.cs)
- [`Content.Server/_WG/InnateOrgans/EchoEarsSystem.cs`](EchoEarsSystem.cs)
- [`Content.Server/_WG/InnateOrgans/GlowOrganSystem.cs`](GlowOrganSystem.cs)
- [`Content.Server/_WG/InnateOrgans/InnateOrganJson.cs`](InnateOrganJson.cs)
- [`Content.Server/_WG/InnateOrgans/InnateOrganSystem.cs`](InnateOrganSystem.cs)
- [`Content.Server/_WG/InnateOrgans/InnateOrganSystem.Grants.cs`](InnateOrganSystem.Grants.cs)
- [`Content.Server/_WG/InnateOrgans/LightBlindEyesSystem.cs`](LightBlindEyesSystem.cs)
- [`Content.Server/_WG/InnateOrgans/OrganDrawbackSystem.cs`](OrganDrawbackSystem.cs)
- [`Content.Server/_WG/InnateOrgans/OrganMendSystem.cs`](OrganMendSystem.cs)
- [`Content.Server/_WG/InnateOrgans/PoweredSpinnerSystem.cs`](PoweredSpinnerSystem.cs)
- [`Content.Server/_WG/InnateOrgans/ProducerGlandSystem.cs`](ProducerGlandSystem.cs)
- [`Content.Server/_WG/InnateOrgans/SolutionInjectOnCollideSystem.InnateOrgans.cs`](SolutionInjectOnCollideSystem.InnateOrgans.cs)
- [`Content.Server/_WG/InnateOrgans/SonarClicksSystem.cs`](SonarClicksSystem.cs)
- [`Content.Server/_WG/InnateOrgans/StrikeGlandSystem.cs`](StrikeGlandSystem.cs)
- [`Content.Server/_WG/InnateOrgans/WebSpinnerSystem.cs`](WebSpinnerSystem.cs)
- [`Content.Server/_WG/InnateOrgans/WGClawBladeHostComponent.cs`](WGClawBladeHostComponent.cs)
- [`Content.Server/_WG/InnateOrgans/WGClawBladeSystem.cs`](WGClawBladeSystem.cs)
- [`Content.Server/_WG/InnateOrgans/WGClawedComponent.cs`](WGClawedComponent.cs)
- [`Content.Server/_WG/InnateOrgans/WGInnateOrgansComponent.cs`](WGInnateOrgansComponent.cs)
- [`Content.Server/_WG/InnateOrgans/WGStrikerComponent.cs`](WGStrikerComponent.cs)

### Shared

- [`Content.Shared/_WG/InnateOrgans/GlareAimSystem.cs`](../../../Content.Shared/_WG/InnateOrgans/GlareAimSystem.cs)
- [`Content.Shared/_WG/InnateOrgans/HumanoidCharacterProfile.InnateOrgans.cs`](../../../Content.Shared/_WG/InnateOrgans/HumanoidCharacterProfile.InnateOrgans.cs)
- [`Content.Shared/_WG/InnateOrgans/InnateOrganBody.cs`](../../../Content.Shared/_WG/InnateOrgans/InnateOrganBody.cs)
- [`Content.Shared/_WG/InnateOrgans/InnateOrganComponents.cs`](../../../Content.Shared/_WG/InnateOrgans/InnateOrganComponents.cs)
- [`Content.Shared/_WG/InnateOrgans/InnateOrganCVars.cs`](../../../Content.Shared/_WG/InnateOrgans/InnateOrganCVars.cs)
- [`Content.Shared/_WG/InnateOrgans/InnateOrganRules.cs`](../../../Content.Shared/_WG/InnateOrgans/InnateOrganRules.cs)
- [`Content.Shared/_WG/InnateOrgans/InnateOrganStats.cs`](../../../Content.Shared/_WG/InnateOrgans/InnateOrganStats.cs)
- [`Content.Shared/_WG/InnateOrgans/InnateOrganSurgerySystem.cs`](../../../Content.Shared/_WG/InnateOrgans/InnateOrganSurgerySystem.cs)
- [`Content.Shared/_WG/InnateOrgans/OrganDrawbackComponents.cs`](../../../Content.Shared/_WG/InnateOrgans/OrganDrawbackComponents.cs)
- [`Content.Shared/_WG/InnateOrgans/OrganMendSurgery.cs`](../../../Content.Shared/_WG/InnateOrgans/OrganMendSurgery.cs)
- [`Content.Shared/_WG/InnateOrgans/ShadedEyesSystem.cs`](../../../Content.Shared/_WG/InnateOrgans/ShadedEyesSystem.cs)
- [`Content.Shared/_WG/InnateOrgans/SharedHumanoidAppearanceSystem.InnateOrgans.cs`](../../../Content.Shared/_WG/InnateOrgans/SharedHumanoidAppearanceSystem.InnateOrgans.cs)
- [`Content.Shared/_WG/InnateOrgans/SilkWebs.cs`](../../../Content.Shared/_WG/InnateOrgans/SilkWebs.cs)
- [`Content.Shared/_WG/InnateOrgans/WGApplyInnateOrgansEvent.cs`](../../../Content.Shared/_WG/InnateOrgans/WGApplyInnateOrgansEvent.cs)
- [`Content.Shared/_WG/InnateOrgans/WGBreathesLoadoutEffect.cs`](../../../Content.Shared/_WG/InnateOrgans/WGBreathesLoadoutEffect.cs)
- [`Content.Shared/_WG/InnateOrgans/WGClawBlade.cs`](../../../Content.Shared/_WG/InnateOrgans/WGClawBlade.cs)
- [`Content.Shared/_WG/InnateOrgans/WGClawOrganComponent.cs`](../../../Content.Shared/_WG/InnateOrgans/WGClawOrganComponent.cs)
- [`Content.Shared/_WG/InnateOrgans/WGEchoEars.cs`](../../../Content.Shared/_WG/InnateOrgans/WGEchoEars.cs)
- [`Content.Shared/_WG/InnateOrgans/WGGlowOrganComponent.cs`](../../../Content.Shared/_WG/InnateOrgans/WGGlowOrganComponent.cs)
- [`Content.Shared/_WG/InnateOrgans/WGLightBlindEyesComponent.cs`](../../../Content.Shared/_WG/InnateOrgans/WGLightBlindEyesComponent.cs)
- [`Content.Shared/_WG/InnateOrgans/WGOrganOptionPrototype.cs`](../../../Content.Shared/_WG/InnateOrgans/WGOrganOptionPrototype.cs)
- [`Content.Shared/_WG/InnateOrgans/WGOrganPick.cs`](../../../Content.Shared/_WG/InnateOrgans/WGOrganPick.cs)
- [`Content.Shared/_WG/InnateOrgans/WGProducerGlandComponent.cs`](../../../Content.Shared/_WG/InnateOrgans/WGProducerGlandComponent.cs)
- [`Content.Shared/_WG/InnateOrgans/WGReadyStrikeActionEvent.cs`](../../../Content.Shared/_WG/InnateOrgans/WGReadyStrikeActionEvent.cs)
- [`Content.Shared/_WG/InnateOrgans/WGSonarSight.cs`](../../../Content.Shared/_WG/InnateOrgans/WGSonarSight.cs)
- [`Content.Shared/_WG/InnateOrgans/WingedFlightSystem.cs`](../../../Content.Shared/_WG/InnateOrgans/WingedFlightSystem.cs)

### Client

- [`Content.Client/_WG/InnateOrgans/EchoEarsSystem.cs`](../../../Content.Client/_WG/InnateOrgans/EchoEarsSystem.cs)
- [`Content.Client/_WG/InnateOrgans/EchoOverlay.cs`](../../../Content.Client/_WG/InnateOrgans/EchoOverlay.cs)
- [`Content.Client/_WG/InnateOrgans/GlareOverlay.cs`](../../../Content.Client/_WG/InnateOrgans/GlareOverlay.cs)
- [`Content.Client/_WG/InnateOrgans/HumanoidProfileEditor.InnateOrgans.cs`](../../../Content.Client/_WG/InnateOrgans/HumanoidProfileEditor.InnateOrgans.cs)
- [`Content.Client/_WG/InnateOrgans/ShuttleNavControl.Sonar.cs`](../../../Content.Client/_WG/InnateOrgans/ShuttleNavControl.Sonar.cs)
- [`Content.Client/_WG/InnateOrgans/SonarOverlay.cs`](../../../Content.Client/_WG/InnateOrgans/SonarOverlay.cs)
- [`Content.Client/_WG/InnateOrgans/SonarViewSystem.cs`](../../../Content.Client/_WG/InnateOrgans/SonarViewSystem.cs)
- [`Content.Client/_WG/InnateOrgans/SonarWindowFilter.cs`](../../../Content.Client/_WG/InnateOrgans/SonarWindowFilter.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/InnateOrgans/BreathingGearTest.cs`](../../../Content.IntegrationTests/Tests/_WG/InnateOrgans/BreathingGearTest.cs)
- [`Content.IntegrationTests/Tests/_WG/InnateOrgans/ClawBladeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/InnateOrgans/ClawBladeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/InnateOrgans/FlightToggleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/InnateOrgans/FlightToggleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/InnateOrgans/InnateOrganRulesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/InnateOrgans/InnateOrganRulesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/InnateOrgans/InnateOrganStudioTest.cs`](../../../Content.IntegrationTests/Tests/_WG/InnateOrgans/InnateOrganStudioTest.cs)
- [`Content.IntegrationTests/Tests/_WG/InnateOrgans/InnateOrganTest.cs`](../../../Content.IntegrationTests/Tests/_WG/InnateOrgans/InnateOrganTest.cs)
- [`Content.IntegrationTests/Tests/_WG/InnateOrgans/OrganDrawbackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/InnateOrgans/OrganDrawbackTest.cs)

### Unit tests

- [`Content.Tests/_WG/InnateOrgans/InnateOrganJsonTest.cs`](../../../Content.Tests/_WG/InnateOrgans/InnateOrganJsonTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/InnateOrgans/actions.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/actions.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/claw_blade.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/claw_blade.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/modules.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/modules.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/options.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/options.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/organs.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/organs.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/reagents.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/reagents.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/shaders.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/shaders.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/surgeries.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/surgeries.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/survival.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/survival.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/webs.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/webs.yml)
- [`Resources/Prototypes/_WG/InnateOrgans/wings.yml`](../../../Resources/Prototypes/_WG/InnateOrgans/wings.yml)

### Localization

- [`Resources/Locale/en-US/_WG/InnateOrgans/innate-organs.ftl`](../../../Resources/Locale/en-US/_WG/InnateOrgans/innate-organs.ftl)

### Textures

- [`Resources/Textures/_WG/InnateOrgans/organ_actions.rsi/`](../../../Resources/Textures/_WG/InnateOrgans/organ_actions.rsi/)
- [`Resources/Textures/_WG/InnateOrgans/Shaders/glare.swsl`](../../../Resources/Textures/_WG/InnateOrgans/Shaders/glare.swsl)
- [`Resources/Textures/_WG/InnateOrgans/Shaders/sonar.swsl`](../../../Resources/Textures/_WG/InnateOrgans/Shaders/sonar.swsl)
- [`Resources/Textures/_WG/InnateOrgans/Shaders/sonar_screen.swsl`](../../../Resources/Textures/_WG/InnateOrgans/Shaders/sonar_screen.swsl)
- [`Resources/Textures/_WG/InnateOrgans/silk_web.rsi/`](../../../Resources/Textures/_WG/InnateOrgans/silk_web.rsi/)

### Docs

- [`Docs/_WG/InnateOrgans/DESIGN.md`](../../../Docs/_WG/InnateOrgans/DESIGN.md)

## Non-modular edits

- [`Content.Client/_White/Overlays/ThermalVisionOverlay.cs`](../../../Content.Client/_White/Overlays/ThermalVisionOverlay.cs): sonar has no eyes to put them on
- [`Content.Client/DoAfter/DoAfterOverlay.cs`](../../../Content.Client/DoAfter/DoAfterOverlay.cs): shows over the sonar view
- [`Content.Client/Examine/ExamineSystem.cs`](../../../Content.Client/Examine/ExamineSystem.cs): sonar has no picture to show
- [`Content.Client/Eye/Blinding/BlindOverlay.cs`](../../../Content.Client/Eye/Blinding/BlindOverlay.cs): sonar draws its own view
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): opens the studio on the organs (HumanoidProfileEditor.InnateOrgans.cs)
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs): a pilot who sees by sonar gets a sweep instead of all of this
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs): the organs picked, as versioned JSON; empty for none.
- [`Content.Server/_Onyx/Wounds/WoundBleedingSystem.cs`](../../_Onyx/Wounds/WoundBleedingSystem.cs): thin blood takes longer to clot
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs): rows saved before some traits became organs
- [`Content.Server/Station/Systems/StationSpawningSystem.cs`](../../Station/Systems/StationSpawningSystem.cs): the body has its lungs before its internals are chosen for them
- [`Content.Shared/_CE/ZLevels/Flight/CESharedZFlightSystem.Controllable.cs`](../../../Content.Shared/_CE/ZLevels/Flight/CESharedZFlightSystem.Controllable.cs): the client has no flight system to show it
- [`Content.Shared/_Mono/Claws/Components/ClawsComponent.cs`](../../../Content.Shared/_Mono/Claws/Components/ClawsComponent.cs): a client given claws by an organ starts without any
- [`Content.Shared/_Onyx/Medical/HealthAnalyzerOrganInfo.cs`](../../../Content.Shared/_Onyx/Medical/HealthAnalyzerOrganInfo.cs): the organ picked in the studio, and the part it is in where that isn't the usual one
- [`Content.Shared/_Onyx/Wounds/WoundFractureSystem.cs`](../../../Content.Shared/_Onyx/Wounds/WoundFractureSystem.cs)
  - glass bones take a hit as a harder one
  - glass bones
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs): puts the picked organs in the parts the body ends up with
- [`Content.Shared/IdentityManagement/Identity.cs`](../../../Content.Shared/IdentityManagement/Identity.cs): sonar tells that someone is there, not who
- [`Content.Shared/Light/EntitySystems/UnpoweredFlashlightSystem.cs`](../../../Content.Shared/Light/EntitySystems/UnpoweredFlashlightSystem.cs): the flight toggle switched a Chitinid's light instead
- [`Content.Shared/NightVision/SharedNightVisionSystem.cs`](../../../Content.Shared/NightVision/SharedNightVisionSystem.cs): night eyes don't see in the dark through sunglasses
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): after the augments and traits that fill organ slots, before the loadouts that go by the lungs
- [`Content.Shared/Sericulture/SericultureSystem.cs`](../../../Content.Shared/Sericulture/SericultureSystem.cs): a synthetic spins with no hunger to spend
- [`Resources/Prototypes/_DV/Body/Prototypes/avali.yml`](../../../Resources/Prototypes/_DV/Body/Prototypes/avali.yml): flies between z-levels with its own flight muscles, not by being the species
- [`Resources/Prototypes/_DV/Body/Prototypes/harpy.yml`](../../../Resources/Prototypes/_DV/Body/Prototypes/harpy.yml): flies between z-levels with its own flight muscles, not by being the species
- [`Resources/Prototypes/_DV/Loadouts/Miscellaneous/survival.yml`](../../../Resources/Prototypes/_DV/Loadouts/Miscellaneous/survival.yml): by the lungs picked for the character first, then by its species
- [`Resources/Prototypes/_HL/Traits/shadekin.yml`](../../../Resources/Prototypes/_HL/Traits/shadekin.yml): PlateletFactories is an organ now, which rules this trait out itself
- [`Resources/Prototypes/_Mono/Traits/physical.yml`](../../../Resources/Prototypes/_Mono/Traits/physical.yml)
  - BionicSpinarette is the WGProducerGland organ now
  - LiquorLifeline is the WGDwarfLiver organ now
  - HardenedLymphocytes is the WGFilterSpleen organ now
  - AlcoholTolerance is the WGStrongLiver organ now
  - PlateletFactories is the WGMendingMarrow organ now
  - NaniteRepairDrones is the WGRepairNanites organ now
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/tankdispenser.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/tankdispenser.yml): refills for plasma lungs; limited, as plasma burns and sells
- [`Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml): the box for plasma lungs
- [`Resources/Prototypes/_NF/Loadouts/loadout_effects.yml`](../../../Resources/Prototypes/_NF/Loadouts/loadout_effects.yml): by the lungs picked for the character first, then by its species
- [`Resources/Prototypes/_NF/Loadouts/nfsd_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/nfsd_loadout_groups.yml): the box for plasma lungs
- [`Resources/Prototypes/_NF/Loadouts/prisoner_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/prisoner_loadout_groups.yml): the tank for plasma lungs
- [`Resources/Prototypes/_Onyx/Wounds/wounds.yml`](../../../Resources/Prototypes/_Onyx/Wounds/wounds.yml)
  - picked organs can sit in these parts
  - a picked organ can sit in a limb, where without a chance nothing could hurt it
- [`Resources/Prototypes/Body/Prototypes/moth.yml`](../../../Resources/Prototypes/Body/Prototypes/moth.yml): flies between z-levels with its own flight muscles, not by being the species
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/tankdispenser.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/tankdispenser.yml): refills for plasma lungs; limited, as plasma burns and sells
- [`Resources/Prototypes/Loadouts/loadout_groups.yml`](../../../Resources/Prototypes/Loadouts/loadout_groups.yml)
  - the box for plasma lungs
  - the tank for plasma lungs
- [`Resources/Prototypes/Loadouts/Miscellaneous/survival.yml`](../../../Resources/Prototypes/Loadouts/Miscellaneous/survival.yml): by the lungs picked for the character first, then by its species
- [`Resources/Prototypes/Reagents/gases.yml`](../../../Resources/Prototypes/Reagents/gases.yml)
  - oxygen poisons plasma lungs, which don't use it up
  - oxygen poisons plasma lungs as it does a Vox
  - plasma lungs breathe it, and breathe out CO2 so they don't fill a room with plasma
  - plasma doesn't poison the lungs that breathe it
  - nor does it raise an alert in them

<!-- WOLFGATE-GENERATED END -->
