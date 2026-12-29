# CharacterSize

The character editor and the server use the same body measurements. BodyRig measures the art once and
CharacterScale caps the rendered art at 64x64 pixels. For custom bodies, the largest drawn width and
height across all facings and animation frames set the limit. Transparent padding has no effect.
Width stays within 20% of the height setting, and both sliders range from 80% to 200% when the art fits.
No art stops a slider below 120%, the old maximum, even where that draws past 64 pixels.
CharacterSizeMetrics applies the resulting scales to mass, movement and clearance.

CharacterFrame includes what wide or tall markings draw beyond the body in the bounds of standard characters,
each sheet centred on the body, so a sheet's transparent padding has no effect either. The big two-colour
shadekin tail draws 46 of its sheet's 64 pixels and limits width to 139% and height to 174%. Native wing
sheets wider than 64 pixels are scaled down first. The packaged server has no textures. When adding an
oversized marking, add its native frame dimensions to CharacterFrame.Layer and run
`Tools/_WG/CharacterSize/marking_art.py`, which writes each state's drawn bounds to MarkingArt. The marking
dimensions test compares both with the client art.

Players adjust the sliders in the creator, inspect Body Stats and use the Character size guide. In play,
examine shows unusual builds, a health analyzer shows measurements on the species tooltip, and a weighing
platform reads fixture mass. Supply sells an accommodation kit with a platform and roomy furniture.
For a heavy prone patient, one rescuer uses Assist lift, the other must finish the lift within 15 seconds.
The helper must stay within 1.8 tiles and keep both hands free.

Examine compares standing heights within detail range. Snow prints scale with body dimensions.
Stained tracks share the stride and lateral spacing. Landings use the footstep sound modifiers.
CharacterSizeSystem adjusts stomach capacity between 90% and 120% of the organ's original volume.
When a body shrinks, existing contents digest normally before the lower limit takes effect.

Under the handling setting, a character at least 25% taller and 50% heavier can offer a ride.
The passenger accepts within 15 seconds. SharedBuckleSystem attaches one passenger until either
player ends the ride or falls. Movement slows by 15%. WGBorgRescueClientSystem draws the passenger
piggyback, or on the carrier's shoulders at a height ratio of at least 1.5.
A rider can ask for other ratios, or refuse a carrier, through `WGRideSupportEvent`: a Resomi (module `RaceResomi`) goes by weight
alone and sits on one shoulder. Lying down by choice ends a ride. If either is knocked down, stunned or put out, `WGRideFellEvent`
tells the rider.

A carrier can't climb into a locker, a pod, a disposal unit or a mech by themselves with someone up there
(`SharedCharacterSizeSystem.MayPutIn`, asked wherever a user is known). Others can put them in, and the rider is set down where
the carrier last stood. The two share one spot, so beams and swings leave out the other one (`AreRiding`).

WGEnclosureSystem checks enclosed decks and planetary roof tiles for the clearance setting.
Above 120% standing height, ordinary bed recovery and balance change with stature, and indoor lockers
need more room from 160%. Height never slows walking, doorways, standing up or picking things up.
Open ground, exterior plating and space carry no additional height cost.

Above 100% mass the large-body trade-offs scale with Growth, which runs from 0 at normal mass to 1 at the
largest frame (200% on both sliders). A large body has no permanent slowdown. Food
and water reach 150%, tank air and jetpack fuel 120%, stamina +20% and the equipment slowdown discount 30%.
Hunger and thirst slow a large body up to 10% more while peckish or thirsty and up to 20% more once starving
or parched. CharacterSizeSystem.Toughness scales the Wolfmed trauma threshold, blood volume and limb damage
thresholds by 1 + 0.3 x (hit radius / species radius - 1), about 1.26 at 200%. Each wound bleeds up to 10%
faster (CharacterSizeMetrics.Bleeding, applied in WoundBleedingSystem.RefreshWound), so bleeding out still
takes about 14% longer at 200%. Under the handling setting, melee reach grows up to 20%
(WGMeleeCombatSystem.SwingRange) and a carrier with at least 1.75 times the patient's mass carries them in one
hand. The other hand stays free for items, not for a second patient (CarryingSystem.CanCarry).

Below 85% bulk (about 92% on both sliders) the small-body trade-offs scale with Shrink, from 0 to 1 at the smallest
slider size (80% on both) and up to 2 for smaller drawn bodies, so a slightly slim body counts as ordinary and nothing
steps. Food, water and jetpack fuel go down to 87.5% (75%), equipment and cargo slowdown up to 10% (20%) more, shoves
are slightly weaker and slips and falls softer. Stamina, stomach and object positioning keep the species' values, and
blood, trauma threshold and limbs are never lowered for size. Physical mass still goes in quarter steps.

BodyRigSize.Dimensions measures four facings and the largest persistent frames. Visible pixels determine
targeting. Decoration contributes 40% of its additional area up to the solid body area. Solid spans govern
clearance. CharacterSizeSystem.Fit adjusts species mass and retains normal door collisions. The existing
wind, crowd, glass table and carrying systems read the resulting mass directly. SharedCharacterSizeSystem
handles movement and clearance, and WGActivitySystem samples exertion (wading and carrying) once per second.
Pulling and haul frames share WgDragModifiers. Cargo uses its existing speed penalty relative to the
hauler's size, while dragging a person, the stamina cost of carrying one and the time to break a grab
(SharedCharacterSizeSystem.LoadRatio) compare sizes, each against its own species, so a light species is not slowed
again for its species weight. The real-weight version stays commented out there for a later species balance pass;
upstream's carry weight limit and the one-handed carry still go by real weight. Powered suits help with heavy loads.

The density setting (`WGBodyDensity`, 80% to 120%) multiplies physical mass and nudges appetite, slips, falls,
climbing, footsteps and how hard the body is to drag. Stamina, reach, shoves, grabs, toughness, bleeding, gear slowdown
and the hit circle go by size alone, so density decides no fight. The range stays within the quarter step of mass that the
sliders already give in the same hit circle. It is saved as an entry among the profile's markings (`wg-density:110`),
which needs no column and which a build without it skips; the profile's `EnsureValid` clamps it on the server, and
`CharacterSizeSystem.Fit` clamps it again.

Object positioning, slip speed and personal fall damage use the capped mass difference and stop at twice
normal mass; below normal they follow Shrink. Equipment still uses its existing speed penalties. Heat capacity follows the mass already used by TemperatureSystem. The movement setting gates
slip and fall effects, and handling gates positioning of pulled objects.

Admins can inspect a network entity with `wgsize`. The existing `wg.body_rig.shape_stats` controls fitting.
`wg.size.movement`, `wg.size.clearance` and `wg.size.handling` switch groups of effects.
`wg.size.exertion` sets stamina cost per second of extra effort. Zero turns it off.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/CharacterSize/BloodstreamSystem.Size.cs`](BloodstreamSystem.Size.cs)
- [`Content.Server/_WG/CharacterSize/CarryingSystem.Size.cs`](CarryingSystem.Size.cs)
- [`Content.Server/_WG/CharacterSize/CharacterSizeCommand.cs`](CharacterSizeCommand.cs)
- [`Content.Server/_WG/CharacterSize/CharacterSizeSystem.cs`](CharacterSizeSystem.cs)
- [`Content.Server/_WG/CharacterSize/CharacterSizeSystem.Digestion.cs`](CharacterSizeSystem.Digestion.cs)
- [`Content.Server/_WG/CharacterSize/CharacterSizeSystem.Furniture.cs`](CharacterSizeSystem.Furniture.cs)
- [`Content.Server/_WG/CharacterSize/CharacterSizeSystem.Landings.cs`](CharacterSizeSystem.Landings.cs)
- [`Content.Server/_WG/CharacterSize/CharacterSizeSystem.Rides.cs`](CharacterSizeSystem.Rides.cs)
- [`Content.Server/_WG/CharacterSize/CharacterSizeSystem.Toughness.cs`](CharacterSizeSystem.Toughness.cs)
- [`Content.Server/_WG/CharacterSize/WGActivitySystem.Size.cs`](WGActivitySystem.Size.cs)
- [`Content.Server/_WG/CharacterSize/WoundBleedingSystem.Size.cs`](WoundBleedingSystem.Size.cs)

### Shared

- [`Content.Shared/_WG/CharacterSize/CharacterFrame.cs`](../../../Content.Shared/_WG/CharacterSize/CharacterFrame.cs)
- [`Content.Shared/_WG/CharacterSize/CharacterScale.cs`](../../../Content.Shared/_WG/CharacterSize/CharacterScale.cs)
- [`Content.Shared/_WG/CharacterSize/CharacterSizeCVars.cs`](../../../Content.Shared/_WG/CharacterSize/CharacterSizeCVars.cs)
- [`Content.Shared/_WG/CharacterSize/CharacterSizeMetrics.cs`](../../../Content.Shared/_WG/CharacterSize/CharacterSizeMetrics.cs)
- [`Content.Shared/_WG/CharacterSize/HumanoidAppearanceComponent.Density.cs`](../../../Content.Shared/_WG/CharacterSize/HumanoidAppearanceComponent.Density.cs)
- [`Content.Shared/_WG/CharacterSize/HumanoidCharacterProfile.Density.cs`](../../../Content.Shared/_WG/CharacterSize/HumanoidCharacterProfile.Density.cs)
- [`Content.Shared/_WG/CharacterSize/MarkingArt.cs`](../../../Content.Shared/_WG/CharacterSize/MarkingArt.cs)
- [`Content.Shared/_WG/CharacterSize/ModSuitSystem.Size.cs`](../../../Content.Shared/_WG/CharacterSize/ModSuitSystem.Size.cs)
- [`Content.Shared/_WG/CharacterSize/PullingSystem.Size.cs`](../../../Content.Shared/_WG/CharacterSize/PullingSystem.Size.cs)
- [`Content.Shared/_WG/CharacterSize/SharedBuckleSystem.Size.cs`](../../../Content.Shared/_WG/CharacterSize/SharedBuckleSystem.Size.cs)
- [`Content.Shared/_WG/CharacterSize/SharedCharacterSizeSystem.Clearance.cs`](../../../Content.Shared/_WG/CharacterSize/SharedCharacterSizeSystem.Clearance.cs)
- [`Content.Shared/_WG/CharacterSize/SharedCharacterSizeSystem.cs`](../../../Content.Shared/_WG/CharacterSize/SharedCharacterSizeSystem.cs)
- [`Content.Shared/_WG/CharacterSize/SharedCharacterSizeSystem.Rides.cs`](../../../Content.Shared/_WG/CharacterSize/SharedCharacterSizeSystem.Rides.cs)
- [`Content.Shared/_WG/CharacterSize/WGBodyDensity.cs`](../../../Content.Shared/_WG/CharacterSize/WGBodyDensity.cs)
- [`Content.Shared/_WG/CharacterSize/WGRideEvents.cs`](../../../Content.Shared/_WG/CharacterSize/WGRideEvents.cs)
- [`Content.Shared/_WG/CharacterSize/WGShoulderRideComponent.cs`](../../../Content.Shared/_WG/CharacterSize/WGShoulderRideComponent.cs)

### Client

- [`Content.Client/_WG/CharacterSize/CharacterSizeOverhead.cs`](../../../Content.Client/_WG/CharacterSize/CharacterSizeOverhead.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/CharacterSize/BodyDensityTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterSize/BodyDensityTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CharacterSize/CarriedDeletedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterSize/CarriedDeletedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CharacterSize/CarrierSeatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterSize/CarrierSeatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CharacterSize/CharacterSizeReviewTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterSize/CharacterSizeReviewTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CharacterSize/CharacterSizeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterSize/CharacterSizeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CharacterSize/IndoorHeightTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterSize/IndoorHeightTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CharacterSize/WeighingScaleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterSize/WeighingScaleTest.cs)

### Unit tests

- [`Content.Tests/_WG/CharacterSize/CharacterSizeTest.cs`](../../../Content.Tests/_WG/CharacterSize/CharacterSizeTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/CharacterSize/cargo.yml`](../../../Resources/Prototypes/_WG/CharacterSize/cargo.yml)
- [`Resources/Prototypes/_WG/CharacterSize/furniture.yml`](../../../Resources/Prototypes/_WG/CharacterSize/furniture.yml)
- [`Resources/Prototypes/_WG/CharacterSize/guidebook.yml`](../../../Resources/Prototypes/_WG/CharacterSize/guidebook.yml)

### Localization

- [`Resources/Locale/en-US/_WG/CharacterSize/size.ftl`](../../../Resources/Locale/en-US/_WG/CharacterSize/size.ftl)

### Guidebook

- [`Resources/ServerInfo/_WG/CharacterSize/CharacterSize.md`](../../../Resources/ServerInfo/_WG/CharacterSize/CharacterSize.md)

### Tools

- [`Tools/_WG/CharacterSize/marking_art.py`](../../../Tools/_WG/CharacterSize/marking_art.py)

## Non-modular edits

- [`Content.Client/Alerts/ClientAlertsSystem.cs`](../../../Content.Client/Alerts/ClientAlertsSystem.cs): a copy, or a predicted alert is written into the saved server state and never rolled back
- [`Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml.cs`](../../../Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml.cs): show stature and measured mass
- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs): fit native wing sheets wider than the largest character frame
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml)
  - the body canvas and height determine the slider range
  - how heavy the body is for its size (HumanoidProfileEditor.SizePercent.cs)
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - apply the current layer bounds before rebuilding the preview
  - a marking can change the frame even without a preview rebuild
  - refresh the profile when its body arrives
  - stop listening for custom bodies
- [`Content.Client/Overlays/EntityHealthBarOverlay.cs`](../../../Content.Client/Overlays/EntityHealthBarOverlay.cs): a tall character's bar goes over its head, not its face
- [`Content.Client/StatusIcon/StatusIconOverlay.cs`](../../../Content.Client/StatusIcon/StatusIconOverlay.cs): a tall character's icons go by its head, as its health bar does
- [`Content.Client/Weapons/Melee/MeleeWeaponSystem.cs`](../../../Content.Client/Weapons/Melee/MeleeWeaponSystem.cs): a large body and attack modes adjust reach
- [`Content.Server/_EE/Carrying/CarryingSystem.cs`](../../_EE/Carrying/CarryingSystem.cs)
  - volunteer to support a lift
  - a deleted patient frees its carrier
  - letting go of someone dragged by the other hand left the carried one inside the carrier
  - not whoever the other hand drags
  - a carrier whose patient was deleted could never carry again
  - a rescuer can leave during the pickup
  - include powered suits and a second rescuer
  - a much larger carrier uses one hand
  - discard stale offers before establishing the pair
  - end the assisted lift
  - two rescuers share the load
  - a one-handed carry leaves a hand free, but there is room for one patient
  - set the patient down when a helper steps away
- [`Content.Server/_NF/CryoSleep/CryoSleepSystem.cs`](../../_NF/CryoSleep/CryoSleepSystem.cs)
  - not by choice with someone on your shoulders
  - whoever is put in goes without the one on their shoulders
- [`Content.Server/_Onyx/Wounds/WoundBleedingSystem.cs`](../../_Onyx/Wounds/WoundBleedingSystem.cs): a large body bleeds faster from each wound
- [`Content.Server/Bed/BedSystem.cs`](../../Bed/BedSystem.cs): cramped indoor beds give tall occupants less rest
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs): the density goes with the markings, as an entry other builds skip
- [`Content.Server/Mech/Systems/MechSystem.cs`](../../Mech/Systems/MechSystem.cs): not with someone on your shoulders
- [`Content.Server/Medical/CryoPodSystem.cs`](../../Medical/CryoPodSystem.cs): not by choice with someone on your shoulders
- [`Content.Server/Medical/MedicalScannerSystem.cs`](../../Medical/MedicalScannerSystem.cs): not by choice with someone on your shoulders
- [`Content.Server/Movement/Systems/PullController.cs`](../../Movement/Systems/PullController.cs): scale object positioning within the controller's existing acceleration limits
- [`Content.Server/Shuttles/Systems/ShuttleSystem.Impact.cs`](../../Shuttles/Systems/ShuttleSystem.Impact.cs)
  - scale the jolt for each unrestrained passenger
  - cap the adjusted jolt
  - apply the same response below the knockdown threshold
- [`Content.Shared/_Goobstation/Weapons/SmartGun/SharedLaserPointerSystem.cs`](../../../Content.Shared/_Goobstation/Weapons/SmartGun/SharedLaserPointerSystem.cs): the line starts inside whoever rides on the shooter
- [`Content.Shared/Buckle/SharedBuckleSystem.Buckle.cs`](../../../Content.Shared/Buckle/SharedBuckleSystem.Buckle.cs): check the destination before releasing the occupied seat
- [`Content.Shared/Climbing/Systems/ClimbSystem.cs`](../../../Content.Shared/Climbing/Systems/ClimbSystem.cs): scale the climb without changing the obstacle
- [`Content.Shared/Containers/DragInsertContainerSystem.cs`](../../../Content.Shared/Containers/DragInsertContainerSystem.cs): not by choice with someone on your shoulders
- [`Content.Shared/Damage/Systems/StaminaSystem.cs`](../../../Content.Shared/Damage/Systems/StaminaSystem.cs)
  - cap exertion after stamina modifiers
  - exertion must leave a reserve even when a trait amplifies the cost
- [`Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs`](../../../Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs)
  - a ride can start meanwhile
  - not by choice with someone on your shoulders
- [`Content.Shared/Humanoid/HumanoidCharacterAppearance.cs`](../../../Content.Shared/Humanoid/HumanoidCharacterAppearance.cs)
  - custom rigs replace the standard layers
  - constrain the final frame of the validated marking set
  - use the validated marking list and slider pair
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs)
  - compare the two standing heights
  - copies weigh the same
  - back at 100%, drop stale scaling so the species' own sprite scale returns
  - copy the fitted measurements alongside the appearance
  - fitted with the size
- [`Content.Shared/Movement/Pulling/Systems/PullingSystem.cs`](../../../Content.Shared/Movement/Pulling/Systems/PullingSystem.cs): share drag modifiers with haul frames
- [`Content.Shared/Movement/Systems/SharedMoverController.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.cs): scale the resolved step
- [`Content.Shared/Movement/Systems/SpeedModifierContactsSystem.cs`](../../../Content.Shared/Movement/Systems/SpeedModifierContactsSystem.cs): CE ladders use speed contacts for traversal
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs)
  - custom rigs use their own frame
  - keep the density within its limits
- [`Content.Shared/Slippery/SlipperySystem.cs`](../../../Content.Shared/Slippery/SlipperySystem.cs): adjust the launch without changing the surface or knockdown duration
- [`Content.Shared/Standing/StandingStateSystem.cs`](../../../Content.Shared/Standing/StandingStateSystem.cs): use the same size response for footsteps and body falls
- [`Content.Shared/Storage/EntitySystems/SharedEntityStorageSystem.cs`](../../../Content.Shared/Storage/EntitySystems/SharedEntityStorageSystem.cs): nobody shuts themselves in with someone on their shoulders
- [`Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs`](../../../Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs): a swing starts inside whoever rides on the fighter
- [`Resources/Prototypes/Entities/Structures/Furniture/chairs.yml`](../../../Resources/Prototypes/Entities/Structures/Furniture/chairs.yml): limit the load on wooden chairs

<!-- WOLFGATE-GENERATED END -->
