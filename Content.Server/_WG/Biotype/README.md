# Biotype

Every species can be Organic or Synthetic. Organic is a flesh body: it breathes, eats, bleeds blood and is treated with
medicine. Synthetic is a machine like an IPC: a power cell, a positronic core and a coolant pump, hydraulic fluid, and
repair with welders and cable. Whichever a character is, Wolfmed runs that ladder for it (organic: brain, heart and
blood; machine: core, pump and power).

A species' native biotype is `biotype` on its `SpeciesPrototype`: Organic unless set, Synthetic for IPC and Synth. A
native mob is exactly the species' own prototype; a synthetic IPC is today's IPC. The character profile stores
`Biotype`; `Default` means native and validation (`EnsureValid`) turns it into the species' own, so a saved character
keeps its body. Players pick it with the Biotype switch (one icon box each, the icon is the prototype's `icon`) in the Body card of the character creator
(`Content.Client/_WG/Biotype/HumanoidProfileEditor.Biotype.cs`); it shows the species' own biotype until changed, and
switching species resets it to the new species' own.

A mob picked as the other biotype is converted live by `WGBiotypeSystem.Apply` with that biotype's `wgBiotype` overlay
(`Resources/Prototypes/_WG/Biotype/biotypes.yml`). `WGBiotypeSynthetic` gives an IPC body and the IPC's components;
`WGBiotypeOrganic` gives a human body and the organic species bases' components. Each strips the other side's
components (`remove`, `removeItemSlots`), adds `ensure` entries the mob lacks, replaces or adds `components`, refills
the bloodstream with the new fluid and rebuilds the body (`SharedBodySystem.WgRebuildBody`). Voice, emotes, languages,
inventory, sprite and markings are the species' own: a synthetic Vulpkanin looks and sounds like a Vulpkanin. It also
speaks the Encoded Audio Language while it is synthetic (Synthetics module, `WGMachineLanguageSystem`). Machine
emotes the species has no sound for (beep, buzz, chime, ping) use the IPC's (`WGSyntheticEmoteSystem`).
`WGBiotypeComponent` marks a mob whose profile was applied, and applying the same biotype again does nothing.

What bodies of a biotype have on top of that is in `wgBiotypeExtra` prototypes, each in the module it belongs to: a `biotype`, the `species` it is
for (every one when empty) and `components`. `SetExtras` adds the ones a body lacks and notes them in `WGBiotypeExtrasComponent`, and
`TakeExtras` takes those off with the next change of its biotype or species. What the species' own mob has is never taken this way.
To give a group of bodies something more, add an entry; no system has to ask for the biotype. With `doll: true` the dolls of the
character creator get it too (`WGBiotypeSystem.DressDoll` on the client). A component that a client reads has to be networked.
`WGBiotypeExtras.TryGet` says what a character of a species and biotype will have, for the creator and for validation.

| Entry | For | Gives |
|---|---|---|
| `WGMachineBodyOfAnySpecies` (`RaceIpc`) | Synthetic, every species | Readings, lines on the radio, the service record and maker kits |
| `WGIpcLiveScreen` (`RaceIpc`) | Synthetic, IPC | The live screen, which `WGBiotypeOrganic` takes |
| `WGVisorOnSynthetic...` (`RaceProtogen`) | Synthetic, each species that is flesh by nature | The visor its player can make |
| `WGHelmPortOfFlesh` (`HelmLink`) | Organic, IPC, Synth and Protogen | The port for a ship's helm, at the cost flesh pays |

Two marked calls run it: `StationSpawningSystem.SpawnPlayerMob` before the loadout is equipped, and
`SharedHumanoidAppearanceSystem.LoadProfile` before `ProfileLoadFinishedEvent` (cloning, antag and ERT spawns, implants).
The default profile a humanoid loads as it spawns chose nothing and never converts it.

The body is rebuilt without the events that read as an injury: the old parts and organs are cut loose from the body,
`BodyComponent` is replaced and the old tree deleted, and the new component builds the new body on MapInit, as a fresh
spawn does. Hands are not touched, so items in hands stay held where the new body has the same hand (every body has
`left hand` and `right hand`); a hand the new body lacks drops its item at the mob's feet. Items in the old torso's
cavity slot are deleted with it. `WGBiotypeAppliedEvent` is raised on the mob and broadcast afterwards.

Known gaps: an organic IPC keeps the `ipc` inventory template (no ears slot, mask slot only for IPC masks), so it can't
wear a breath mask or headset; it keeps the radio trio for that reason. Genital organs already built on a mob are lost
when it is converted afterwards (a fresh spawn builds them after the conversion). A species' damage overlay groups the
new damage container lacks are dropped on the client (`DamageVisualsSystem`); an organic IPC shows no burn overlay.

Gates follow the effective biotype (`WGBiotypeGates.Effective`), not the species id, so a synthetic Vulpkanin is
treated as a machine. A trait lists `biotypeBlacklist` next to `speciesBlacklist`: the creator hides and drops it
(`TraitPrototype.Biotype.cs`), and `GetValidTraits` drops it on the server. `WGBiotypeLoadoutEffect` (`biotypes`) gates a
loadout; the oxygen and nitrogen breather groups require Organic, so only a flesh body is issued a survival box, and
IPC and Synth stay in the species lists so an organic one gets it. A synthetic body gets the Synthetics module's box instead. `WGBiotypeRequirement` (`biotypes`, `inverted`) gates
a role or antag; the zombie roles refuse Synthetic. Species identity (the IPC name rule, genitals, inventory template,
markings) stays keyed on the species.

A trait that gets a `biotypeBlacklist` after characters were saved with it also sets `biotypeLostReason`, as Uncloneable
does. Validation leaves such a trait on the characters that have it, points included, so they load, save and spawn as
before. `HumanoidProfileEditor.LostTraits.cs` takes it off when the player opens the character in the creator and shows
the reason, with how far over the trait limit the character is. Nothing is saved until the player saves, so an unsaved
character says it again the next time it is opened; a save that is still over the limit drops the most expensive traits.
The server refuses the trait on a character sent by a client unless the character saved in that slot keeps it, or the slot
is empty and the character is a copy of a saved one that does (`WGBiotypeGates.WithoutNewKeptTraits`).

Surgery steps don't make a Synthetic patient scream (#821); pain still applies.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Biotype/SurgerySystem.Synthetic.cs`](SurgerySystem.Synthetic.cs)
- [`Content.Server/_WG/Biotype/WGBiotypeSystem.cs`](WGBiotypeSystem.cs)
- [`Content.Server/_WG/Biotype/WGSyntheticEmoteSystem.cs`](WGSyntheticEmoteSystem.cs)

### Shared

- [`Content.Shared/_WG/Biotype/HumanoidAppearanceComponent.Biotype.cs`](../../../Content.Shared/_WG/Biotype/HumanoidAppearanceComponent.Biotype.cs)
- [`Content.Shared/_WG/Biotype/HumanoidCharacterProfile.Biotype.cs`](../../../Content.Shared/_WG/Biotype/HumanoidCharacterProfile.Biotype.cs)
- [`Content.Shared/_WG/Biotype/SharedBodySystem.Biotype.cs`](../../../Content.Shared/_WG/Biotype/SharedBodySystem.Biotype.cs)
- [`Content.Shared/_WG/Biotype/SharedSurgerySystem.Patient.cs`](../../../Content.Shared/_WG/Biotype/SharedSurgerySystem.Patient.cs)
- [`Content.Shared/_WG/Biotype/SharedWGBiotypeSystem.cs`](../../../Content.Shared/_WG/Biotype/SharedWGBiotypeSystem.cs)
- [`Content.Shared/_WG/Biotype/SharedWGBiotypeSystem.Extras.cs`](../../../Content.Shared/_WG/Biotype/SharedWGBiotypeSystem.Extras.cs)
- [`Content.Shared/_WG/Biotype/SpeciesPrototype.Biotype.cs`](../../../Content.Shared/_WG/Biotype/SpeciesPrototype.Biotype.cs)
- [`Content.Shared/_WG/Biotype/TraitPrototype.Biotype.cs`](../../../Content.Shared/_WG/Biotype/TraitPrototype.Biotype.cs)
- [`Content.Shared/_WG/Biotype/WGBiotype.cs`](../../../Content.Shared/_WG/Biotype/WGBiotype.cs)
- [`Content.Shared/_WG/Biotype/WGBiotypeComponent.cs`](../../../Content.Shared/_WG/Biotype/WGBiotypeComponent.cs)
- [`Content.Shared/_WG/Biotype/WGBiotypeExtraPrototype.cs`](../../../Content.Shared/_WG/Biotype/WGBiotypeExtraPrototype.cs)
- [`Content.Shared/_WG/Biotype/WGBiotypeExtras.cs`](../../../Content.Shared/_WG/Biotype/WGBiotypeExtras.cs)
- [`Content.Shared/_WG/Biotype/WGBiotypeGates.cs`](../../../Content.Shared/_WG/Biotype/WGBiotypeGates.cs)
- [`Content.Shared/_WG/Biotype/WGBiotypeLoadoutEffect.cs`](../../../Content.Shared/_WG/Biotype/WGBiotypeLoadoutEffect.cs)
- [`Content.Shared/_WG/Biotype/WGBiotypePrototype.cs`](../../../Content.Shared/_WG/Biotype/WGBiotypePrototype.cs)
- [`Content.Shared/_WG/Biotype/WGBiotypeRequirement.cs`](../../../Content.Shared/_WG/Biotype/WGBiotypeRequirement.cs)

### Client

- [`Content.Client/_WG/Biotype/HumanoidProfileEditor.Biotype.cs`](../../../Content.Client/_WG/Biotype/HumanoidProfileEditor.Biotype.cs)
- [`Content.Client/_WG/Biotype/HumanoidProfileEditor.LostTraits.cs`](../../../Content.Client/_WG/Biotype/HumanoidProfileEditor.LostTraits.cs)
- [`Content.Client/_WG/Biotype/UI/WGLostTraitWindow.xaml`](../../../Content.Client/_WG/Biotype/UI/WGLostTraitWindow.xaml)
- [`Content.Client/_WG/Biotype/UI/WGLostTraitWindow.xaml.cs`](../../../Content.Client/_WG/Biotype/UI/WGLostTraitWindow.xaml.cs)
- [`Content.Client/_WG/Biotype/WGBiotypeSystem.cs`](../../../Content.Client/_WG/Biotype/WGBiotypeSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Biotype/BiotypeApplyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Biotype/BiotypeApplyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Biotype/BiotypeGatesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Biotype/BiotypeGatesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Biotype/BiotypeProfileTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Biotype/BiotypeProfileTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Biotype/BiotypeStationSpawnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Biotype/BiotypeStationSpawnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Biotype/LostTraitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Biotype/LostTraitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Biotype/SyntheticSurgeryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Biotype/SyntheticSurgeryTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Biotype/biotypes.yml`](../../../Resources/Prototypes/_WG/Biotype/biotypes.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Biotype/biotype.ftl`](../../../Resources/Locale/en-US/_WG/Biotype/biotype.ftl)

## Non-modular edits

- [`Content.Client/Damage/DamageVisualsSystem.cs`](../../../Content.Client/Damage/DamageVisualsSystem.cs): a converted body keeps its species' visuals, so groups its new container lacks are dropped
- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs)
  - a doll has what shows on a body of its biotype
  - such as that visor on a synthetic body of a species that is flesh
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): organic or synthetic body, a two-way switch (HumanoidProfileEditor.Biotype.cs)
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - the biotypes a trait can't be taken by
  - a biotype the trait lists hides it like a listed species
  - the notice goes with the editor
  - a new species starts on its own biotype
  - a listed biotype drops the trait like a listed species
  - says why a trait the saved character still had is gone
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs): organic or synthetic body, 0 for the species' own.
- [`Content.Server/_Shitmed/Medical/Surgery/SurgerySystem.cs`](../../_Shitmed/Medical/Surgery/SurgerySystem.cs): a synthetic patient has nothing to scream with (#821)
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs): a client can keep a trait its biotype was barred from later, not add it
- [`Content.Server/Station/Systems/StationSpawningSystem.cs`](../../Station/Systems/StationSpawningSystem.cs): converts the body before the loadout is equipped on it
- [`Content.Shared/_EinsteinEngines/Silicon/Components/SiliconComponent.cs`](../../../Content.Shared/_EinsteinEngines/Silicon/Components/SiliconComponent.cs)
  - a synthetic biotype adds this at runtime; the client predicted no slowdown without it
  - the networked state copies into it on the client
- [`Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.Steps.cs`](../../../Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.Steps.cs): bare hands can't infect a machine
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs): converts the body before the profile-load handlers see it
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs)
  - Default and unknown values become the species' own
  - a trait the effective biotype can't take is dropped, but one barred later stays until the player edits the character
- [`Resources/Prototypes/_DV/Loadouts/Miscellaneous/survival.yml`](../../../Resources/Prototypes/_DV/Loadouts/Miscellaneous/survival.yml): the box is for flesh bodies, whatever the species
- [`Resources/Prototypes/_EinsteinEngines/Species/ipc.yml`](../../../Resources/Prototypes/_EinsteinEngines/Species/ipc.yml): a machine by default
- [`Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml)
  - a synthetic needs neither food nor drink, as every Synthetic biotype body
  - no Thirst, see Hunger above
  - refills itself as a Synthetic biotype body does, with no hunger to pay SynthBloodstream
  - its self-repair is paid for in hunger, which a synthetic no longer has
  - halved healing went with the hunger-paid self-repair above; a synthetic heals as an IPC does
- [`Resources/Prototypes/_HL/Species/synth.yml`](../../../Resources/Prototypes/_HL/Species/synth.yml): a machine by default
- [`Resources/Prototypes/_Mono/Traits/physical.yml`](../../../Resources/Prototypes/_Mono/Traits/physical.yml): synthetic bodies can't take this, whatever the species
- [`Resources/Prototypes/_NF/Loadouts/loadout_effects.yml`](../../../Resources/Prototypes/_NF/Loadouts/loadout_effects.yml): the box is for flesh bodies, whatever the species
- [`Resources/Prototypes/_NF/Traits/disabilities.yml`](../../../Resources/Prototypes/_NF/Traits/disabilities.yml): neither cloner takes a machine body, so it paid synthetics for nothing
- [`Resources/Prototypes/Loadouts/Miscellaneous/survival.yml`](../../../Resources/Prototypes/Loadouts/Miscellaneous/survival.yml): the box is for flesh bodies, whatever the species
- [`Resources/Prototypes/Roles/Antags/zombie.yml`](../../../Resources/Prototypes/Roles/Antags/zombie.yml): synthetic bodies can't be infected, whatever the species

<!-- WOLFGATE-GENERATED END -->
