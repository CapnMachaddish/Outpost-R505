# RaceSynth

What the parts in a Synth's own chest can do. Everything hangs on `WGSynthFrame`, a marker on the prototype of the Synth's
torso, and on the organs in its slots. Nothing asks for the species or for the synthetic biotype, so an IPC, a converted body
or anyone who has a Synth organ sewn in gets none of it. The three parts show on the FITTINGS tab of the chassis panel
(`WGChassisPanelWindow.Fittings.cs`), which only a body with that torso has.

- **Spare bay** (`SpareBay`, `spare_bay.yml`): `WGSynthSpareCradle` takes the red brick's place in the spare slot and holds one
  cyborg module, seated and pulled by hand through the open bay (4 seconds each on yourself, 2 for someone else). The module's tools
  fold out onto extra hands (*Fold Tools*, the panel, or the drop key to fold in) and draw 1 charge a second.
  - `WGSpareCradle.modules` is an allow list. `WGSpareModuleSystem.Refusal` also looks at a listed module's items and refuses it
    if one is a gun, a stun baton, an energy sword, an emag or a tether gun. To let a module in, add it to the list.
  - Stacks and bags stay in the module, and so do a cyborg's gripper hands: a stack could be split and carried off, and a bag would be a
    hidden pocket. The RCD and construction modules are left out because they make hull material out of nothing.
  - `WGSpareToolsOut` is on the body only while tools are out. Every way out removes it, and its shutdown puts each tool back in its
    module and takes the hands off: death, gibbing, the bay opening, the module or cradle leaving, polymorph, cryosleep, going into
    any container, cuffs, a stun or a fall, a shove, an EMP, a flat cell, losing the last hand, the player leaving. A tool that is lost
    takes its hand with it. Tools are `Unremoveable` while out.
  - The tools a module holds are the ones a cyborg would find in it (`BorgSystem.WgStowedItems`). They add nothing to its price.
- **Energy coil** (`EnergyCoil`, `energy_coil.yml`): a tank for 20,000 charge. It is no `Battery`, so chargers, drinkers, prices and
  magazines don't see it, and it is empty whenever it is out of a body.
  - In: 5,000 a pull from an APC, taken from that APC.
  - Out, to a battery: in an item, a cyborg, a machine person or their suit, 1 for 1. A weapon, or a cell or magazine made for
    one (any that isn't tagged as in `OrdinaryCells`), gets half of what the coil spends, one a minute. Nothing on a power grid can be filled. What a cell got from a coil is taken off its price (`WGCoilCharged`).
  - Out, to a machine: a hand on an unpowered machine sets `ApcPowerReceiver.WgHandPowered`, which only makes it count as
    powered. No power is supplied to the grid behind it. The coil pays the machine's own draw a second ahead, and
    `PowerNetSystem.WgSetHandPowered` stops the machine in the same tick the hand leaves. The flag isn't saved. Machines over
    1,000 a second, chargers, machines that fill a battery, thrusters, turrets and ship weapons are refused. A console has a small
    buffer that asks the grid for next to nothing once it is full, so it is billed at its prototype's `powerLoad`, and the buffer
    isn't filled by hand, or the console would stay on after.
  - Above half full the body has `WGCoilHot`: a light and a hum on an attached entity, twice the shock damage, and a dump on an EMP or a
    pulled coil (4 seconds stunned, two limbs shorted).
- **Converter** (`Workshop`, `workshop.yml`): the Synth's stomach. It keeps 70% of the steel, glass and plastic in what it is fed, up to
  30 sheets, learns up to 12 patterns by holding a thing for 10 seconds, and prints them for the recipe's materials, twice the
  recipe's time and 40 charge.
  - What can be learned is `WGConverter.recipes`, an allow list of lathe recipes. `IsSimple` also refuses a listed recipe that takes
    anything but the three materials. To add one, list it, and check that taking the result apart gives no more than it cost.
  - Items with any other material in them are refused rather than ruined, and so are containers with something or some liquid in them, ID cards, PDAs, organs and
    objectives.
  - A printed item carries `WGSynthPrinted`: no price (a charged cell included), no cargo sale, no material, food or
    reagents to get back out of it, and no shards when it breaks. That holds for the item as it is: printed cable that is laid and cut is
    ordinary cable, for more material than it is worth.
    Printed stacks never merge with others (`SharedStackSystem.WgKeptApart`), and what is split off one is marked too.
  - The store tips out as sheets when the Synth is gibbed, when the converter is pulled, and on a torso hit with the bay open.
    Patterns stay in the converter for the round and aren't saved.
- `WGSynthReadySystem` holds what keeps a Synth from using any of this.

**Adding a part**: give `WGSynthPanelState` a field in a partial file, fill it from `WGChassisPanelBuildEvent` on your own body
component, and give the window a `Build` and `Update` partial like the others.

Idle, none of this runs: each system's update only walks the components that are there while tools are out, a machine is held or something
prints.

Tests: `SpareBayTest`, `EnergyCoilTest`, `WorkshopTest`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceSynth/EnergyCoil/ApcPowerReceiverComponent.HandPower.cs`](EnergyCoil/ApcPowerReceiverComponent.HandPower.cs)
- [`Content.Server/_WG/RaceSynth/EnergyCoil/PowerNetSystem.HandPower.cs`](EnergyCoil/PowerNetSystem.HandPower.cs)
- [`Content.Server/_WG/RaceSynth/EnergyCoil/WGEnergyCoilSystem.cs`](EnergyCoil/WGEnergyCoilSystem.cs)
- [`Content.Server/_WG/RaceSynth/EnergyCoil/WGEnergyCoilSystem.Feed.cs`](EnergyCoil/WGEnergyCoilSystem.Feed.cs)
- [`Content.Server/_WG/RaceSynth/EnergyCoil/WGEnergyCoilSystem.Give.cs`](EnergyCoil/WGEnergyCoilSystem.Give.cs)
- [`Content.Server/_WG/RaceSynth/SpareBay/BorgSystem.SpareBay.cs`](SpareBay/BorgSystem.SpareBay.cs)
- [`Content.Server/_WG/RaceSynth/SpareBay/WGSpareBaySystem.cs`](SpareBay/WGSpareBaySystem.cs)
- [`Content.Server/_WG/RaceSynth/SpareBay/WGSpareBaySystem.Tools.cs`](SpareBay/WGSpareBaySystem.Tools.cs)
- [`Content.Server/_WG/RaceSynth/WGSynthReadySystem.cs`](WGSynthReadySystem.cs)
- [`Content.Server/_WG/RaceSynth/Workshop/DamageThreshold.Printed.cs`](Workshop/DamageThreshold.Printed.cs)
- [`Content.Server/_WG/RaceSynth/Workshop/WGConverterSystem.cs`](Workshop/WGConverterSystem.cs)
- [`Content.Server/_WG/RaceSynth/Workshop/WGConverterSystem.Feed.cs`](Workshop/WGConverterSystem.Feed.cs)
- [`Content.Server/_WG/RaceSynth/Workshop/WGConverterSystem.Print.cs`](Workshop/WGConverterSystem.Print.cs)

### Shared

- [`Content.Shared/_WG/RaceSynth/EnergyCoil/WGEnergyCoilComponent.cs`](../../../Content.Shared/_WG/RaceSynth/EnergyCoil/WGEnergyCoilComponent.cs)
- [`Content.Shared/_WG/RaceSynth/EnergyCoil/WGEnergyCoilUi.cs`](../../../Content.Shared/_WG/RaceSynth/EnergyCoil/WGEnergyCoilUi.cs)
- [`Content.Shared/_WG/RaceSynth/SpareBay/WGSpareBayUi.cs`](../../../Content.Shared/_WG/RaceSynth/SpareBay/WGSpareBayUi.cs)
- [`Content.Shared/_WG/RaceSynth/SpareBay/WGSpareCradleComponent.cs`](../../../Content.Shared/_WG/RaceSynth/SpareBay/WGSpareCradleComponent.cs)
- [`Content.Shared/_WG/RaceSynth/SpareBay/WGSpareModuleSystem.cs`](../../../Content.Shared/_WG/RaceSynth/SpareBay/WGSpareModuleSystem.cs)
- [`Content.Shared/_WG/RaceSynth/WGSynthFrameComponent.cs`](../../../Content.Shared/_WG/RaceSynth/WGSynthFrameComponent.cs)
- [`Content.Shared/_WG/RaceSynth/WGSynthPanelState.cs`](../../../Content.Shared/_WG/RaceSynth/WGSynthPanelState.cs)
- [`Content.Shared/_WG/RaceSynth/Workshop/SharedStackSystem.Printed.cs`](../../../Content.Shared/_WG/RaceSynth/Workshop/SharedStackSystem.Printed.cs)
- [`Content.Shared/_WG/RaceSynth/Workshop/WGConverterComponent.cs`](../../../Content.Shared/_WG/RaceSynth/Workshop/WGConverterComponent.cs)
- [`Content.Shared/_WG/RaceSynth/Workshop/WGConverterSpeedSystem.cs`](../../../Content.Shared/_WG/RaceSynth/Workshop/WGConverterSpeedSystem.cs)
- [`Content.Shared/_WG/RaceSynth/Workshop/WGConverterUi.cs`](../../../Content.Shared/_WG/RaceSynth/Workshop/WGConverterUi.cs)

### Client

- [`Content.Client/_WG/RaceSynth/WGChassisPanelWindow.Coil.cs`](../../../Content.Client/_WG/RaceSynth/WGChassisPanelWindow.Coil.cs)
- [`Content.Client/_WG/RaceSynth/WGChassisPanelWindow.Converter.cs`](../../../Content.Client/_WG/RaceSynth/WGChassisPanelWindow.Converter.cs)
- [`Content.Client/_WG/RaceSynth/WGChassisPanelWindow.Fittings.cs`](../../../Content.Client/_WG/RaceSynth/WGChassisPanelWindow.Fittings.cs)
- [`Content.Client/_WG/RaceSynth/WGChassisPanelWindow.SpareBay.cs`](../../../Content.Client/_WG/RaceSynth/WGChassisPanelWindow.SpareBay.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceSynth/EnergyCoilTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/EnergyCoilTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/FittingsTabTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/FittingsTabTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/SpareBayTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/SpareBayTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/SynthGameTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/SynthGameTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/WorkshopTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/WorkshopTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceSynth/actions.yml`](../../../Resources/Prototypes/_WG/RaceSynth/actions.yml)
- [`Resources/Prototypes/_WG/RaceSynth/energy_coil.yml`](../../../Resources/Prototypes/_WG/RaceSynth/energy_coil.yml)
- [`Resources/Prototypes/_WG/RaceSynth/spare_bay.yml`](../../../Resources/Prototypes/_WG/RaceSynth/spare_bay.yml)
- [`Resources/Prototypes/_WG/RaceSynth/workshop.yml`](../../../Resources/Prototypes/_WG/RaceSynth/workshop.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceSynth/energy-coil.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/energy-coil.ftl)
- [`Resources/Locale/en-US/_WG/RaceSynth/general.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/general.ftl)
- [`Resources/Locale/en-US/_WG/RaceSynth/spare-bay.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/spare-bay.ftl)
- [`Resources/Locale/en-US/_WG/RaceSynth/workshop.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/workshop.ftl)

## Non-modular edits

- [`Content.Server/Power/EntitySystems/PowerNetSystem.cs`](../../Power/EntitySystems/PowerNetSystem.cs)
  - a Synth runs it on its energy coil
  - a Synth's hand runs a console and doesn't fill its buffer, or it would stay on after
- [`Content.Shared/Stacks/SharedStackSystem.cs`](../../../Content.Shared/Stacks/SharedStackSystem.cs): what a Synth printed never mixes with what can be sold
- [`Resources/Prototypes/_HL/Body/Organs/synth.yml`](../../../Resources/Prototypes/_HL/Body/Organs/synth.yml)
  - breaks scrap down and prints simple things. A recipe not listed here can't be learned.
  - the coil is a second tank for charge
- [`Resources/Prototypes/_HL/Body/Parts/synth.yml`](../../../Resources/Prototypes/_HL/Body/Parts/synth.yml): the spare bay, energy coil and converter work in this torso only

<!-- WOLFGATE-GENERATED END -->
