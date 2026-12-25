# RaceSynth

What the parts in the chest of a Synth or an IPC can do, and the programs that a Synth, an IPC or a Protogen runs. The parts hang on
`WGSynthFrame`, a marker on the prototypes of the torsos, and on the organs in its slots. Nothing asks for the synthetic
biotype, so a converted body or anyone who has such an organ sewn in gets none of it. The parts show on the FITTINGS tab of the
chassis panel (`WGChassisPanelWindow.Fittings.cs`), which only a body with that torso or with programs has. Programs hang on
`WGProgramHost` instead (Software, below).

| Part | Synth: slot, prototype | IPC (`ipc.yml`): slot, prototype |
|---|---|---|
| Spare bay | `appendix`, `WGSynthSpareCradle` in place of the red brick | `sparebay`, `WGIpcSpareCradle` in place of `WGIpcBlankingPlate` |
| Energy coil | `kidneys`, `OrganSynthKidneys` | `energycoil`, `WGOrganIpcEnergyCoil` |
| Converter | `stomach`, `OrganSynthStomach` | `converter`, `WGOrganIpcConverter`, which is no stomach |

- The slots differ on purpose, so neither species' parts go in the other. Rules and numbers are the same: they are on the shared
  bases `WGSpareCradleBase` and `WGConverterPart` and on `WGEnergyCoil`. Modules fit either cradle.
- An IPC mob is built as the body `WGIpcChassis`, with the torso `WGTorsoIpcChassis`. The body `IPC` and `TorsoIPC` stay plain: they are what the Synthetic
  biotype builds any other species as, and what saved bodies were made of. An IPC that is made organic loses the fittings (`remove` in `biotypes.yml`).
- An IPC's fittings take no share of a torso hit (no `OrganDamage`), so its core and pump are hit as hard as before.
- Charge comes from `WGChassisPanelSystem.TryGetCell`: a Synth's battery organ or an IPC's cell slot. An IPC's Morpheus legs halve what the coil puts into its cell too.

The text below says Synth for either.

- **Spare bay** (`SpareBay`, `spare_bay.yml`): `WGSynthSpareCradle` takes the red brick's place in the spare slot and holds one
  cyborg module, seated and pulled by hand through the open bay (4 seconds each on yourself, 2 for someone else). The module's tools
  fold out onto extra hands (*Fold Tools*, the panel, or the drop key to fold in) and draw 1 charge a second.
  - `WGSpareCradle.modules` is an allow list. `WGSpareModuleSystem.Refusal` also looks at a listed module's items and refuses it
    if one is a gun, a stun baton, an energy sword, an emag or a tether gun. To let a module in, add it to the list.
  - Stacks and bags stay in the module, and so do a cyborg's gripper hands: a stack could be split and carried off, and a bag would be a
    hidden pocket. The RCD and construction modules are left out because they make hull material out of nothing.
  - `WGSpareToolsOut` is on the body only while tools are out. Every way out removes it, and its shutdown puts each tool back in its
    module and takes the hands off: death, gibbing, the bay opening, the module or cradle leaving, polymorph, cryosleep, going into
    any container, cuffs, a stun or a fall, a shove, an EMP, a flat cell, losing the last hand, the player leaving. A tool that
    slips its hand goes back in the module, and the hand goes with it. Tools are `Unremoveable` while out.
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
    reagents to get back out of it, and no shards when it breaks. One that comes filled, as a fire extinguisher does, can be used and refilled and not poured out. That holds for the item as it is: printed cable that is laid and cut is
    ordinary cable, for more material than it is worth.
    Printed stacks never merge with others (`SharedStackSystem.WgKeptApart`), and what is split off one is marked too.
  - The store tips out as sheets when the Synth is gibbed, when the converter is pulled, and on a torso hit with the bay open.
    Patterns stay in the converter for the round and aren't saved.
- **Software** (`Software`, `software.yml`): a core has four blocks of memory and a library of programs (`WGSynthCore`: a Synth's CCU, a
  positronic brain, a Protogen's brain). It works only in a body with `WGProgramHost`, which the mobs of Synths, IPCs and Protogens
  have whatever their biotype. A Human with a synthetic body has a positronic brain too, but not the marker, so it runs nothing.
  - A `wgSynthProgram` is a name, a size and the components the body has while it runs. A new one needs those, a system for its
    component, and a stick.
  - Loading takes 5 seconds; `WGChassisRebootedEvent` and pulling the core close everything. The library stays on the core. So a pulled, repaired and
    swapped positronic brain takes its programs along, as a CCU does.
  - What it costs (`.Price`): each running program but Brownout adds a quarter to the draw of a Synth (`SynthBattery.WgDrawShare`) or of an IPC
    or Protogen with a synthetic body (`Silicon.WgDrawShare`). The share is kept apart from the draw itself, which an IPC's Morpheus
    legs change. A Protogen of flesh pays in food: each program adds its whole usual hunger again, taken every 10 seconds and at once
    on loading. They close on one that starves, and don't load on one that doesn't eat.
  - `chassis: true` keeps a program off flesh: Heat routing and Brownout have nothing to work on there. The library can still hold them, to
    pass on or for a later body. A Protogen's brain comes without Brownout (`hasStarters`).
  - Where it shows (`.Panel`): the SOFTWARE section (`WGSoftwareSection`) is on the FITTINGS tab. A body without a chassis panel has the
    Programs action and a window with the same section and the same messages.
  - The library is saved with the character, as flags in the profile (`WGSynthProgram:<id>`, `PersistentProfileSystem.WgAddFlag`), so no table was added.
    It is saved only for the player the core began the round with, and only to that player's own character slot. The flags say nothing of the
    species: a character that becomes another keeps them, and any of the three gets them back.
  - A body that is converted in play gets a new core without the old one being pulled. `OnCoreAdded` and `OnBiotypeApplied` take off what the old
    one ran.
  - **Batch** (`WGBatchSystem`) clicks the next thing of the same kind and condition through `UserInteraction`, so reach, sight, access,
    materials, hands and the admin log are those of a click. 12 jobs, then the player has to click again. Moving, a hit, combat mode, another
    item in hand or another job ends it.
  - **Two hands**: `WGTwoHandsKeepSystem` (both sides) keeps a do-after going when the hands swap; `WGTwoHandsSystem` makes both take 1.5 times as
    long.
  - What counts as a job for either is `wgSynthJobs`, a list of do-after events, less what `WGSynthJobSystem.IsJob` refuses: people, doors, weapons,
    lockers, anything with a lock, and loose items. `WGSynthBuildJobSystem` also refuses construction steps that take a thing apart, as a wall coming down
    is breaking in.
  - **Heat routing** answers `WGChassisHeatEvent`. Heat goes into one limb in one unbroken go; then no limb takes any for 3 minutes (kept on the core, so
    loading the program again doesn't help). That is longer than the chest lasts, so the whole is never more than one limb and one chest. **Brownout** looks once a second whether its body has moved.
  - **Copies**: an offer is read out on Trinary and listed for every other body with a core. Whoever asks for it needs a yes from the
    one who offers (`PlayerAsk`), and the copy takes a minute (`WGProgramCopy`). It stops if either is out, unplayed, off the channel or played by someone else.
    The channel has to be built into the body (`ActiveRadio`). Without it the section says so, and has no Offer button and no offers.
- `WGSynthReadySystem` holds what keeps a body from using any of this.

**Adding a part**: give `WGSynthPanelState` a field in a partial file, fill it from `WGChassisPanelBuildEvent` on your own body
component, and give the window a `Build` and `Update` partial like the others.

Idle, none of this runs: each system's update only walks the components that are there while tools are out, a machine is held, something
prints, a program runs or a program window is open.

Tests: `SpareBayTest`, `EnergyCoilTest`, `WorkshopTest`, `SoftwareTest`, `SharedSoftwareTest` for programs in an IPC and a Protogen, and `IpcFittingsTest` for the IPC.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceSynth/EnergyCoil/ApcPowerReceiverComponent.HandPower.cs`](EnergyCoil/ApcPowerReceiverComponent.HandPower.cs)
- [`Content.Server/_WG/RaceSynth/EnergyCoil/PowerNetSystem.HandPower.cs`](EnergyCoil/PowerNetSystem.HandPower.cs)
- [`Content.Server/_WG/RaceSynth/EnergyCoil/WGEnergyCoilSystem.cs`](EnergyCoil/WGEnergyCoilSystem.cs)
- [`Content.Server/_WG/RaceSynth/EnergyCoil/WGEnergyCoilSystem.Feed.cs`](EnergyCoil/WGEnergyCoilSystem.Feed.cs)
- [`Content.Server/_WG/RaceSynth/EnergyCoil/WGEnergyCoilSystem.Give.cs`](EnergyCoil/WGEnergyCoilSystem.Give.cs)
- [`Content.Server/_WG/RaceSynth/Software/PersistentProfileSystem.Programs.cs`](Software/PersistentProfileSystem.Programs.cs)
- [`Content.Server/_WG/RaceSynth/Software/WGBatchSystem.cs`](Software/WGBatchSystem.cs)
- [`Content.Server/_WG/RaceSynth/Software/WGSynthBuildJobSystem.cs`](Software/WGSynthBuildJobSystem.cs)
- [`Content.Server/_WG/RaceSynth/Software/WGSynthProgramsSystem.cs`](Software/WGSynthProgramsSystem.cs)
- [`Content.Server/_WG/RaceSynth/Software/WGSynthSoftwareSystem.cs`](Software/WGSynthSoftwareSystem.cs)
- [`Content.Server/_WG/RaceSynth/Software/WGSynthSoftwareSystem.Panel.cs`](Software/WGSynthSoftwareSystem.Panel.cs)
- [`Content.Server/_WG/RaceSynth/Software/WGSynthSoftwareSystem.Price.cs`](Software/WGSynthSoftwareSystem.Price.cs)
- [`Content.Server/_WG/RaceSynth/Software/WGSynthSoftwareSystem.Trinary.cs`](Software/WGSynthSoftwareSystem.Trinary.cs)
- [`Content.Server/_WG/RaceSynth/Software/WGTwoHandsSystem.cs`](Software/WGTwoHandsSystem.cs)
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
- [`Content.Shared/_WG/RaceSynth/Software/SharedDoAfterSystem.TwoHands.cs`](../../../Content.Shared/_WG/RaceSynth/Software/SharedDoAfterSystem.TwoHands.cs)
- [`Content.Shared/_WG/RaceSynth/Software/WGSoftwareUi.cs`](../../../Content.Shared/_WG/RaceSynth/Software/WGSoftwareUi.cs)
- [`Content.Shared/_WG/RaceSynth/Software/WGSynthJobSystem.cs`](../../../Content.Shared/_WG/RaceSynth/Software/WGSynthJobSystem.cs)
- [`Content.Shared/_WG/RaceSynth/Software/WGSynthProgramComponents.cs`](../../../Content.Shared/_WG/RaceSynth/Software/WGSynthProgramComponents.cs)
- [`Content.Shared/_WG/RaceSynth/Software/WGSynthProgramPrototype.cs`](../../../Content.Shared/_WG/RaceSynth/Software/WGSynthProgramPrototype.cs)
- [`Content.Shared/_WG/RaceSynth/Software/WGSynthSoftwareComponents.cs`](../../../Content.Shared/_WG/RaceSynth/Software/WGSynthSoftwareComponents.cs)
- [`Content.Shared/_WG/RaceSynth/Software/WGTwoHandsKeepSystem.cs`](../../../Content.Shared/_WG/RaceSynth/Software/WGTwoHandsKeepSystem.cs)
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
- [`Content.Client/_WG/RaceSynth/WGChassisPanelWindow.Software.cs`](../../../Content.Client/_WG/RaceSynth/WGChassisPanelWindow.Software.cs)
- [`Content.Client/_WG/RaceSynth/WGChassisPanelWindow.SpareBay.cs`](../../../Content.Client/_WG/RaceSynth/WGChassisPanelWindow.SpareBay.cs)
- [`Content.Client/_WG/RaceSynth/WGProgramsBoundUserInterface.cs`](../../../Content.Client/_WG/RaceSynth/WGProgramsBoundUserInterface.cs)
- [`Content.Client/_WG/RaceSynth/WGProgramsWindow.cs`](../../../Content.Client/_WG/RaceSynth/WGProgramsWindow.cs)
- [`Content.Client/_WG/RaceSynth/WGSoftwareSection.cs`](../../../Content.Client/_WG/RaceSynth/WGSoftwareSection.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceSynth/EnergyCoilTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/EnergyCoilTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/FittingsTabTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/FittingsTabTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/IpcFittingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/IpcFittingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/SavedSoftwareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/SavedSoftwareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/SharedSoftwareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/SharedSoftwareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/SoftwareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/SoftwareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/SpareBayTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/SpareBayTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/SynthGameTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/SynthGameTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSynth/WorkshopTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSynth/WorkshopTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceSynth/actions.yml`](../../../Resources/Prototypes/_WG/RaceSynth/actions.yml)
- [`Resources/Prototypes/_WG/RaceSynth/energy_coil.yml`](../../../Resources/Prototypes/_WG/RaceSynth/energy_coil.yml)
- [`Resources/Prototypes/_WG/RaceSynth/ipc.yml`](../../../Resources/Prototypes/_WG/RaceSynth/ipc.yml)
- [`Resources/Prototypes/_WG/RaceSynth/software.yml`](../../../Resources/Prototypes/_WG/RaceSynth/software.yml)
- [`Resources/Prototypes/_WG/RaceSynth/spare_bay.yml`](../../../Resources/Prototypes/_WG/RaceSynth/spare_bay.yml)
- [`Resources/Prototypes/_WG/RaceSynth/workshop.yml`](../../../Resources/Prototypes/_WG/RaceSynth/workshop.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceSynth/energy-coil.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/energy-coil.ftl)
- [`Resources/Locale/en-US/_WG/RaceSynth/general.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/general.ftl)
- [`Resources/Locale/en-US/_WG/RaceSynth/software.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/software.ftl)
- [`Resources/Locale/en-US/_WG/RaceSynth/spare-bay.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/spare-bay.ftl)
- [`Resources/Locale/en-US/_WG/RaceSynth/workshop.ftl`](../../../Resources/Locale/en-US/_WG/RaceSynth/workshop.ftl)

## Non-modular edits

- [`Content.Server/_EinsteinEngines/Silicon/Charge/Systems/SiliconChargeSystem.cs`](../../_EinsteinEngines/Silicon/Charge/Systems/SiliconChargeSystem.cs): the programs an IPC runs change the draw
- [`Content.Server/_HL/Silicons/Synths/Battery/SynthBatteryPowerSystem.cs`](../../_HL/Silicons/Synths/Battery/SynthBatteryPowerSystem.cs): running software changes the draw
- [`Content.Server/Power/EntitySystems/PowerNetSystem.cs`](../../Power/EntitySystems/PowerNetSystem.cs)
  - a Synth runs it on its energy coil
  - a Synth's hand runs a console and doesn't fill its buffer, or it would stay on after
- [`Content.Shared/_EinsteinEngines/Silicon/Components/SiliconComponent.cs`](../../../Content.Shared/_EinsteinEngines/Silicon/Components/SiliconComponent.cs): the programs an IPC runs raise or lower the draw
- [`Content.Shared/_HL/Silicons/Synths/Battery/SynthBatteryComponent.cs`](../../../Content.Shared/_HL/Silicons/Synths/Battery/SynthBatteryComponent.cs): software on the CCU raises or lowers the draw
- [`Content.Shared/DoAfter/SharedDoAfterSystem.Update.cs`](../../../Content.Shared/DoAfter/SharedDoAfterSystem.Update.cs): a Synth running Two hands keeps a job going in the other hand
- [`Content.Shared/Stacks/SharedStackSystem.cs`](../../../Content.Shared/Stacks/SharedStackSystem.cs): what a Synth printed never mixes with what can be sold
- [`Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/ipc.yml`](../../../Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/ipc.yml): its core runs programs
- [`Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/silicon_base.yml`](../../../Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/silicon_base.yml): the IPC body with a spare bay, an energy coil and a converter
- [`Resources/Prototypes/_HL/Body/Organs/synth.yml`](../../../Resources/Prototypes/_HL/Body/Organs/synth.yml)
  - runs programs
  - breaks scrap down and prints simple things
  - the coil is a second tank for charge
- [`Resources/Prototypes/_HL/Body/Parts/synth.yml`](../../../Resources/Prototypes/_HL/Body/Parts/synth.yml): the spare bay, energy coil and converter work in this torso only
- [`Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml): its core runs programs
- [`Resources/Prototypes/_Mono/Body/Organs/protogen.yml`](../../../Resources/Prototypes/_Mono/Body/Organs/protogen.yml): runs programs, without those that need a chassis to begin with
- [`Resources/Prototypes/_Mono/Entities/Mobs/Species/protogen.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Species/protogen.yml): its core runs programs
- [`Resources/Prototypes/_NF/Catalog/Fills/Lockers/heads.yml`](../../../Resources/Prototypes/_NF/Catalog/Fills/Lockers/heads.yml): a program for machine people
- [`Resources/Prototypes/_NF/Catalog/Fills/Lockers/security.yml`](../../../Resources/Prototypes/_NF/Catalog/Fills/Lockers/security.yml): a program for machine people
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/robotics.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/robotics.yml): a program for machine people
- [`Resources/Prototypes/Entities/Objects/Specific/Robotics/mmi.yml`](../../../Resources/Prototypes/Entities/Objects/Specific/Robotics/mmi.yml): runs programs in an IPC, or in a Protogen with a synthetic body
- [`Resources/Prototypes/Recipes/Lathes/Packs/robotics.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/robotics.yml): a program for machine people
- [`Resources/Prototypes/Research/industrial.yml`](../../../Resources/Prototypes/Research/industrial.yml): a program for machine people

<!-- WOLFGATE-GENERATED END -->
