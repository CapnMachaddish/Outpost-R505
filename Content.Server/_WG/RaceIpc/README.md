# RaceIpc

What a machine person can do. Every piece is a component on an abstract prototype in `body.yml`: `WGMachineBody` for `MobIPC`,
`MobSynth` and `MobProtogen`, who keep it with either biotype, and `WGIpcBody` for the live screen, which only an IPC has. A synthetic body of any
other species gets the same as `WGMachineBody` from `WGMachineBodyOfAnySpecies` (see the Biotype README), and an organic one nothing.
An IPC with the Organic biotype has no live screen. `WGIpcReadySystem` gives the moods of a screen its player made a wheel of their own then, and
holds the common refusals. After a conversion the service record starts anew, as the body is made of other parts.

An IPC, a Synth or a Protogen of flesh has no chassis (`IsSynthetic` is false), so for it:

- `WGMachinePowerSystem` takes food in place of charge, the same share of a full stomach, and stops short of starving it.
- The gauges are the air and the radiation. Charge and faults are a chassis's.
- A full service needs a bare face in place of an open chest, and the tag halves the wait between readings. Only repairs to
  machine parts are listed.
- Kits go on cybernetic limbs, both arms or both legs. Ward-Takahashi and Morpheus kits are `chassisOnly`.

- **Live screen** (`WGLiveScreenSystem`): the action opens a wheel of the screen markings, in groups (`screens.yml`). One change
  every 3 seconds. The server keeps the picked face on `WGLiveScreenComponent` and the client draws it on the sprite layer of the
  screen marking the character wears, so no marking changes and nothing can reach a saved character. A reboot, a cell under 20% and
  a shutdown put their own faces over it, also on a screen its owner has hidden with the Markings window. Those three faces aren't
  on the wheel, and the client lightens a dark screen until they can be seen. Headgear that hides the marking hides all of it.
  A player can make a screen of their own in the creator instead (the visor of `RaceProtogen`, set up in `WGIpcScreenBody`). The wheel
  then has moods too, the pictures go over that screen, and the three faults have faces of their own there (`screens.yml`). An IPC of
  flesh keeps that look, with the plain wheel of moods.
- **Give a reading** (`WGMachineReadingSystem`): 3 seconds standing still, then the speaker reads one gauge out: the air or the
  radiation on the tile, the charge or the worst fault. The wait is 15 seconds. `ChatSystem.WgSayReading` wraps the line with an
  icon tag, which typed text never keeps, so nobody can write one. It is only spoken: there is no paper to rename, copy or stamp,
  and it isn't speech to a microphone, a recorder or a radio.
- **Patch through** (`WGPatchThroughSystem`): a right-click offer of one of the machine's own channels, accepted with `PlayerAsk`.
  They are those of the radio in its body and of the headset it wears, never the ones in `WGPatchThrough.private` (Trinary: nobody on it agreed to
  a guest). For a minute the guest's spoken words go to `RadioSystem.SendRadioMessage` with that radio as the source, so keys,
  jammers, telecom servers and range apply as they do to the machine. `WGPatchRadio` is on the radio while the line is open. Each line names both, on the crew or company channel the IPC has
  (`RadioTransformMessageEvent.WgChannelSource`), and the channel is told when the line opens and closes. Words a headset would
  blow up over are dropped (`HeadsetPunishmentSystem.WgIsPunished`). Whispers never go out. The IPC whispers the replies through
  `ChatSystem.WgPlayLine`, which raises no speech event, so no microphone or other listener can send them on, and `_relaying`
  keeps any line from relaying while one is sending or playing. Afterwards the IPC and the guest both wait 2 minutes. The channel, the IPC's speech and where both stand are checked twice a second and
  again for each line said.
- **Service record** (`WGServiceRecordSystem`): the last ten repairs, from `WGChassisRepairedEvent`, which the welding, healing,
  surgery, limb and bay code raises. A full service (multitool, 5 cable, 10 welding fuel, 90 seconds, open chest, the IPC agrees)
  leaves a tag for 45 minutes. Under it `WGOverclockHeatEvent` is cut by a quarter. A hit of 15 or more to the torso knocks it off.
  Closing the chest ends the service, and a mechanic's new offer withdraws the last one. Nothing is saved between rounds. The list and the tag don't show on an IPC whose face is hidden.
- **Maker kits** (`WGIpcMakerSystem`, `makers.yml`): seven kits from the exosuit fabricator, one for each chassis maker. Each dresses
  one pair of limbs in the maker's look and gives one habit (`WGIpcHabit`) with a price. An IPC's limbs are chassis markings, which are
  swapped. Any other body is drawn in the maker's augment style, cut to its own limbs, and a limb that comes off takes the look along. The habit needs the whole pair, hands
  or feet included, on and working (`WGIpcMakerPartComponent` on each limb). Fitting another kit ends it and leaves the look.
  Chassis markings picked in the creator give nothing. A kit goes on the limbs of the IPC and Synth bodies and on
  the plain cybernetic ones (`PlainLimbs`), not on limbs with bought hardware, and hardware put in later ends the habit. The look is on the body and its limbs only. Saving a character reads neither: looks are saved from the creator,
  and `WGAugmentSystem` reads which parts and implants a body has, which a kit doesn't change.

| Maker | Limbs | Habit | Price |
|---|---|---|---|
| Bishop | arms | lights in the wrists | half as much charge again while lit |
| Hephaestus | arms | crates and lockers don't slow it | hand tools take a quarter longer |
| Ward-Takahashi | arms | an arm or hand that completes the pair goes back on without a loose coupling, the arm before its hand | twice as long to put on |
| Zeng-Hu | arms | feels a pulse, and wounds under clothes, but nothing only the patient feels | hands come off at a quarter less damage |
| Morpheus | legs | a fifth less charge used | the cell in the body fills at half speed (`BatterySystem.WgFillAmount`) |
| Shellguard | legs | rushing air and crashes don't throw it | loud steps |
| Xion | legs | grips a hull without magboots | 40% slower while gripping |

The numbers are on `WGIpcHabitComponent`. The kits show their maker's own limb art; an icon of their own can replace it in
`makers.yml`.

Tests: `LiveScreenTest`, `MachineReadingTest`, `PatchThroughTest`, `PatchThroughPlaybackTest`, `PatchThroughHeadsetTest`,
`PatchThroughPrivacyTest`, `ServiceRecordTest`, `MakerKitTest`, `MachineBodiesTest`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceIpc/BatterySystem.Thrift.cs`](BatterySystem.Thrift.cs)
- [`Content.Server/_WG/RaceIpc/ChatSystem.PatchThrough.cs`](ChatSystem.PatchThrough.cs)
- [`Content.Server/_WG/RaceIpc/ChatSystem.Reading.cs`](ChatSystem.Reading.cs)
- [`Content.Server/_WG/RaceIpc/HeadsetPunishmentSystem.Match.cs`](HeadsetPunishmentSystem.Match.cs)
- [`Content.Server/_WG/RaceIpc/WGIpcMakerComponents.cs`](WGIpcMakerComponents.cs)
- [`Content.Server/_WG/RaceIpc/WGIpcMakerSystem.cs`](WGIpcMakerSystem.cs)
- [`Content.Server/_WG/RaceIpc/WGIpcMakerSystem.Habits.cs`](WGIpcMakerSystem.Habits.cs)
- [`Content.Server/_WG/RaceIpc/WGIpcReadySystem.cs`](WGIpcReadySystem.cs)
- [`Content.Server/_WG/RaceIpc/WGIpcTouchSystem.cs`](WGIpcTouchSystem.cs)
- [`Content.Server/_WG/RaceIpc/WGLiveScreenSystem.cs`](WGLiveScreenSystem.cs)
- [`Content.Server/_WG/RaceIpc/WGMachinePowerSystem.cs`](WGMachinePowerSystem.cs)
- [`Content.Server/_WG/RaceIpc/WGMachineReadingSystem.cs`](WGMachineReadingSystem.cs)
- [`Content.Server/_WG/RaceIpc/WGPatchThroughComponents.cs`](WGPatchThroughComponents.cs)
- [`Content.Server/_WG/RaceIpc/WGPatchThroughSystem.cs`](WGPatchThroughSystem.cs)
- [`Content.Server/_WG/RaceIpc/WGServiceRecordComponents.cs`](WGServiceRecordComponents.cs)
- [`Content.Server/_WG/RaceIpc/WGServiceRecordSystem.cs`](WGServiceRecordSystem.cs)

### Shared

- [`Content.Shared/_WG/RaceIpc/SharedWGLiveScreenSystem.cs`](../../../Content.Shared/_WG/RaceIpc/SharedWGLiveScreenSystem.cs)
- [`Content.Shared/_WG/RaceIpc/WGFullServiceDoAfterEvent.cs`](../../../Content.Shared/_WG/RaceIpc/WGFullServiceDoAfterEvent.cs)
- [`Content.Shared/_WG/RaceIpc/WGIpcHabitComponent.cs`](../../../Content.Shared/_WG/RaceIpc/WGIpcHabitComponent.cs)
- [`Content.Shared/_WG/RaceIpc/WGIpcHabitSystem.cs`](../../../Content.Shared/_WG/RaceIpc/WGIpcHabitSystem.cs)
- [`Content.Shared/_WG/RaceIpc/WGIpcMakerPrototype.cs`](../../../Content.Shared/_WG/RaceIpc/WGIpcMakerPrototype.cs)
- [`Content.Shared/_WG/RaceIpc/WGIpcScreenGroupPrototype.cs`](../../../Content.Shared/_WG/RaceIpc/WGIpcScreenGroupPrototype.cs)
- [`Content.Shared/_WG/RaceIpc/WGLiveScreenComponent.cs`](../../../Content.Shared/_WG/RaceIpc/WGLiveScreenComponent.cs)
- [`Content.Shared/_WG/RaceIpc/WGMachineReadingComponent.cs`](../../../Content.Shared/_WG/RaceIpc/WGMachineReadingComponent.cs)

### Client

- [`Content.Client/_WG/RaceIpc/WGLiveScreenSystem.cs`](../../../Content.Client/_WG/RaceIpc/WGLiveScreenSystem.cs)
- [`Content.Client/_WG/RaceIpc/WGLiveScreenWheel.cs`](../../../Content.Client/_WG/RaceIpc/WGLiveScreenWheel.cs)
- [`Content.Client/_WG/RaceIpc/WGMachineReadingSystem.cs`](../../../Content.Client/_WG/RaceIpc/WGMachineReadingSystem.cs)
- [`Content.Client/_WG/RaceIpc/WGMachineReadingWheel.cs`](../../../Content.Client/_WG/RaceIpc/WGMachineReadingWheel.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceIpc/LiveScreenTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceIpc/LiveScreenTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceIpc/MachineBodiesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceIpc/MachineBodiesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceIpc/MachineReadingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceIpc/MachineReadingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceIpc/MakerKitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceIpc/MakerKitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceIpc/PatchThroughTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceIpc/PatchThroughTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceIpc/ServiceRecordTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceIpc/ServiceRecordTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceIpc/actions.yml`](../../../Resources/Prototypes/_WG/RaceIpc/actions.yml)
- [`Resources/Prototypes/_WG/RaceIpc/body.yml`](../../../Resources/Prototypes/_WG/RaceIpc/body.yml)
- [`Resources/Prototypes/_WG/RaceIpc/guide.yml`](../../../Resources/Prototypes/_WG/RaceIpc/guide.yml)
- [`Resources/Prototypes/_WG/RaceIpc/makers.yml`](../../../Resources/Prototypes/_WG/RaceIpc/makers.yml)
- [`Resources/Prototypes/_WG/RaceIpc/patch_through.yml`](../../../Resources/Prototypes/_WG/RaceIpc/patch_through.yml)
- [`Resources/Prototypes/_WG/RaceIpc/reading.yml`](../../../Resources/Prototypes/_WG/RaceIpc/reading.yml)
- [`Resources/Prototypes/_WG/RaceIpc/screens.yml`](../../../Resources/Prototypes/_WG/RaceIpc/screens.yml)
- [`Resources/Prototypes/_WG/RaceIpc/service.yml`](../../../Resources/Prototypes/_WG/RaceIpc/service.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceIpc/general.ftl`](../../../Resources/Locale/en-US/_WG/RaceIpc/general.ftl)
- [`Resources/Locale/en-US/_WG/RaceIpc/guide.ftl`](../../../Resources/Locale/en-US/_WG/RaceIpc/guide.ftl)
- [`Resources/Locale/en-US/_WG/RaceIpc/makers.ftl`](../../../Resources/Locale/en-US/_WG/RaceIpc/makers.ftl)
- [`Resources/Locale/en-US/_WG/RaceIpc/patch-through.ftl`](../../../Resources/Locale/en-US/_WG/RaceIpc/patch-through.ftl)
- [`Resources/Locale/en-US/_WG/RaceIpc/reading.ftl`](../../../Resources/Locale/en-US/_WG/RaceIpc/reading.ftl)
- [`Resources/Locale/en-US/_WG/RaceIpc/screen.ftl`](../../../Resources/Locale/en-US/_WG/RaceIpc/screen.ftl)
- [`Resources/Locale/en-US/_WG/RaceIpc/service-record.ftl`](../../../Resources/Locale/en-US/_WG/RaceIpc/service-record.ftl)

### Guidebook

- [`Resources/ServerInfo/_WG/RaceIpc/MachineSystems.md`](../../../Resources/ServerInfo/_WG/RaceIpc/MachineSystems.md)

## Non-modular edits

- [`Content.Server/_HL/Silicons/Synths/Battery/SynthBatteryMetabolismSystem.cs`](../../_HL/Silicons/Synths/Battery/SynthBatteryMetabolismSystem.cs): Morpheus legs slow the cell
- [`Content.Server/_HL/Silicons/Synths/SynthShockSystem.cs`](../../_HL/Silicons/Synths/SynthShockSystem.cs): Morpheus legs slow the cell
- [`Content.Server/_NF/RadioEntity/RadioEvent.cs`](../../_NF/RadioEntity/RadioEvent.cs): whose crew or company names the channel, when it isn't the speaker's
- [`Content.Server/Power/EntitySystems/BatterySystem.cs`](../../Power/EntitySystems/BatterySystem.cs): an IPC's Morpheus legs slow the cell in it
- [`Content.Server/Power/EntitySystems/ChargerSystem.cs`](../../Power/EntitySystems/ChargerSystem.cs): an IPC's Morpheus legs slow the cell in it
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs)
  - a patched line keeps the name the channel has for the radio that sends it
  - as above
  - whose crew or company names the channel, the speaker's if null
- [`Content.Server/Xenoarchaeology/Artifact/XAE/XAEChargeBatterySystem.cs`](../../Xenoarchaeology/Artifact/XAE/XAEChargeBatterySystem.cs): an IPC's Morpheus legs let only part of it into the cell in it
- [`Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/ipc.yml`](../../../Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/ipc.yml)
  - the live screen, readings and the rest of what only an IPC can do
  - the screen its player made shows in the creator
- [`Resources/Prototypes/_HL/Entities/Mobs/Player/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Player/synth.yml): readings, lines, the service record and maker kits
- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): limb kits from the seven chassis makers
- [`Resources/Prototypes/Guidebook/species.yml`](../../../Resources/Prototypes/Guidebook/species.yml): what IPCs, Synths and Protogens share
- [`Resources/ServerInfo/Guidebook/Mobs/IPCs.md`](../../../Resources/ServerInfo/Guidebook/Mobs/IPCs.md): what only an IPC can do

<!-- WOLFGATE-GENERATED END -->
