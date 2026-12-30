# BorgSkins

Tall (32x64), wide (64x32) and large (64x64) cyborg skins from Bubberstation: the Meka, NiKA, NiKO, K4T and Dullahan
tallborgs, the drake, vale, hound, borgi, otie and other quadruped borgs, the K1-T7Y and C9-T7O cat borgs, the Myomer
and the Wyvern. Each is a cosmetic `borgSubtype`, picked in the borg's type menu next to the existing skins. Skins for
departments with no borg type here (cargo, security, peacekeeper, ninja, syndicate, clown, research, Tarkon) are
offered under the generic type.

Entry points: `WGBorgSkinPrototype` (per-subtype offset, animation flags, poses and worn slots, same ID as the subtype)
and the client `WGBorgSkinSystem`, which lifts tall sprites onto their tile, keeps the eye and lamp layers in step with
an animated body, swaps to the `_moving` states while the borg has speed and shows the skin's poses.

A borg's type says where its hat sits. A skin of another shape names its own `inventoryTemplate`, which
`WGBorgSkinSlotsSystem` puts over the type's: the Zoombas use `WGBorgZoomba` to wear theirs on top of the disc.
`WGBorgSlotsRedrawSystem` redraws a hat already worn when the slots move.

## Poses

A skin's pose states replace the whole chassis sprite; a skin without a given state keeps its normal look.

- `wreck` shows while the borg is critical or dead, `tipped` while it is stunned or knocked down, and a buckled
  borg shows `sit`, or `rest` on a strap that lays it down. All are picked by the client from state that is
  already networked.
- `rest`, `sit` and `bellyup` are voluntary. `WGBorgPoseSystem` gives the borg an action for each one its skin lists
  under `poses` when the subtype is chosen (a marked hook in `SharedBorgSwitchableTypeSystem`), and
  `WGBorgPoseComponent` carries the pose. Using the action again or moving ends it. Poses are cosmetic.

## Sprites

`Tools/_WG/BorgSkins/convert.py <dmi folder> <Bubberstation commit>` rebuilds every RSI, `subtypes.yml`,
`chassis.yml` and `chassis.ftl` from Bubberstation's `modular_skyrat/modules/borgs/icons/{tallrobot,widerobot}*.dmi`
and, in a `zubbers` subfolder, `modular_zubbers/code/modules/silicons/borgs/sprites` (`tallrobot*.dmi` for the
dullahans and the `kittycatborgs`, `myomer` and `wyvern` folders); its skin table decides which icon state becomes
which skin. States are renamed to what the skin's borg type looks up (`engineer`, `engineer_e`, `engineer_e_r`,
`engineer_l`, ...).

The skyrat art is CC-BY-SA 3.0. The tallborg artist asks that the skinline is ported in full and that the readme
(`Resources/Textures/_WG/BorgSkins/Tall/readme.md`) and the `credit` state stay with it, so every department is
converted even where nothing uses it. Each RSI also keeps the `rest`, `sit`, `bellyup`, `wreck` and `tipped` poses,
and each sheet's leftover states (cover and weapon overlays, sleeper lights) are in an `extras.rsi`; no code uses
the extras yet.

`Tools/_WG/BorgSkins/zoomba.py <dmi folder> <Meridian Rift commit>` does the same for the Zoomba, a normal-sized
(32x32) skin for every department, from Meridian Rift's `modular_nova/modules/borgs/icons/robots*.dmi` (CC-BY-SA
3.0), into `Small/<department>` and the `zoomba_*` prototype and locale files. A Zoomba has no eyes, so its status
lights show while it has a mind.

`Tools/_WG/BorgSkins/recolor.py` (run it after either script) repaints the engineering, medical and security skins in
PDV and TSF colours for the faction engineer, medical and assault borg types, into `<size>/<PDV|TSF>/<role>` and the
`faction_*` prototype and locale files. A skin's main accent takes the faction's body ramp, everything else becomes
plain metal and the eyes take the faction's lamp colour; near-black detail stays black and the meka's visor becomes
black glass. The poses have no eye layer, so the lights painted into them take the lamp colour as well; the `credit`
state is copied as it is. Light strips drawn into a body (the bodies under `TRIMMED` in the script) move into its
`_l` states, laid out frame for frame like the body, so they glow and go dark with the eyes. The faction types
show one `_l` state as both eyes and headlight, so these skins have no separate lamp glow. The dullahans are not
recoloured.

The dullahans are by Toriate and Cecily, who agreed to the port. Only the dullahan states are taken from the zubbers
`tallrobot` sheets; the other skins in them are not ported.

The cat borgs, Myomer and Wyvern are by Toriate and are CC BY-NC-SA 3.0: non-commercial, unlike the rest. Their
`CREDIT` and `LICENSE` files are kept in `Resources/Textures/_WG/BorgSkins/Credits`.

The Seraph, a tall PDV medical skin, was drawn for Wolfgate and is not generated: its prototypes are in `seraph.yml`
and `seraph.ftl`, which no script rewrites. It keeps its own yellow lights. Its type shows `medical_l` as both eyes
and lamp; `medical_e` (eyes alone) is kept for a type that splits them. `wreck` and `tipped` are derived from the
front body and rest frames: lights out with a flickering halo, and a crooked, blinking halo.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Shared

- [`Content.Shared/_WG/BorgSkins/WGBorgPoseComponent.cs`](WGBorgPoseComponent.cs)
- [`Content.Shared/_WG/BorgSkins/WGBorgPoseSystem.cs`](WGBorgPoseSystem.cs)
- [`Content.Shared/_WG/BorgSkins/WGBorgSkinPrototype.cs`](WGBorgSkinPrototype.cs)
- [`Content.Shared/_WG/BorgSkins/WGBorgSkinSlotsSystem.cs`](WGBorgSkinSlotsSystem.cs)

### Client

- [`Content.Client/_WG/BorgSkins/BorgSwitchableTypeSystem.Skins.cs`](../../../Content.Client/_WG/BorgSkins/BorgSwitchableTypeSystem.Skins.cs)
- [`Content.Client/_WG/BorgSkins/WGBorgSkinAnimatedComponent.cs`](../../../Content.Client/_WG/BorgSkins/WGBorgSkinAnimatedComponent.cs)
- [`Content.Client/_WG/BorgSkins/WGBorgSkinSystem.cs`](../../../Content.Client/_WG/BorgSkins/WGBorgSkinSystem.cs)
- [`Content.Client/_WG/BorgSkins/WGBorgSlotsRedrawSystem.cs`](../../../Content.Client/_WG/BorgSkins/WGBorgSlotsRedrawSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/BorgSkins/WGBorgHatPlacementTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BorgSkins/WGBorgHatPlacementTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BorgSkins/WGBorgPoseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BorgSkins/WGBorgPoseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/BorgSkins/WGBorgSkinTest.cs`](../../../Content.IntegrationTests/Tests/_WG/BorgSkins/WGBorgSkinTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/BorgSkins/actions.yml`](../../../Resources/Prototypes/_WG/BorgSkins/actions.yml)
- [`Resources/Prototypes/_WG/BorgSkins/chassis.yml`](../../../Resources/Prototypes/_WG/BorgSkins/chassis.yml)
- [`Resources/Prototypes/_WG/BorgSkins/faction_chassis.yml`](../../../Resources/Prototypes/_WG/BorgSkins/faction_chassis.yml)
- [`Resources/Prototypes/_WG/BorgSkins/faction_subtypes.yml`](../../../Resources/Prototypes/_WG/BorgSkins/faction_subtypes.yml)
- [`Resources/Prototypes/_WG/BorgSkins/inventory.yml`](../../../Resources/Prototypes/_WG/BorgSkins/inventory.yml)
- [`Resources/Prototypes/_WG/BorgSkins/seraph.yml`](../../../Resources/Prototypes/_WG/BorgSkins/seraph.yml)
- [`Resources/Prototypes/_WG/BorgSkins/subtypes.yml`](../../../Resources/Prototypes/_WG/BorgSkins/subtypes.yml)
- [`Resources/Prototypes/_WG/BorgSkins/zoomba_chassis.yml`](../../../Resources/Prototypes/_WG/BorgSkins/zoomba_chassis.yml)
- [`Resources/Prototypes/_WG/BorgSkins/zoomba_subtypes.yml`](../../../Resources/Prototypes/_WG/BorgSkins/zoomba_subtypes.yml)

### Localization

- [`Resources/Locale/en-US/_WG/BorgSkins/chassis.ftl`](../../../Resources/Locale/en-US/_WG/BorgSkins/chassis.ftl)
- [`Resources/Locale/en-US/_WG/BorgSkins/faction_chassis.ftl`](../../../Resources/Locale/en-US/_WG/BorgSkins/faction_chassis.ftl)
- [`Resources/Locale/en-US/_WG/BorgSkins/seraph.ftl`](../../../Resources/Locale/en-US/_WG/BorgSkins/seraph.ftl)
- [`Resources/Locale/en-US/_WG/BorgSkins/zoomba_chassis.ftl`](../../../Resources/Locale/en-US/_WG/BorgSkins/zoomba_chassis.ftl)

### Textures

- [`Resources/Textures/_WG/BorgSkins/Actions/poses.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Actions/poses.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Credits/kittycatborgs/CREDIT.MD`](../../../Resources/Textures/_WG/BorgSkins/Credits/kittycatborgs/CREDIT.MD)
- [`Resources/Textures/_WG/BorgSkins/Credits/kittycatborgs/LICENSE.txt`](../../../Resources/Textures/_WG/BorgSkins/Credits/kittycatborgs/LICENSE.txt)
- [`Resources/Textures/_WG/BorgSkins/Credits/myomer/CREDIT.MD`](../../../Resources/Textures/_WG/BorgSkins/Credits/myomer/CREDIT.MD)
- [`Resources/Textures/_WG/BorgSkins/Credits/myomer/LICENSE.txt`](../../../Resources/Textures/_WG/BorgSkins/Credits/myomer/LICENSE.txt)
- [`Resources/Textures/_WG/BorgSkins/Credits/wyvern/CREDIT.md`](../../../Resources/Textures/_WG/BorgSkins/Credits/wyvern/CREDIT.md)
- [`Resources/Textures/_WG/BorgSkins/Credits/wyvern/LICENSE.txt`](../../../Resources/Textures/_WG/BorgSkins/Credits/wyvern/LICENSE.txt)
- [`Resources/Textures/_WG/BorgSkins/Large/Engineering/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Engineering/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Engineering/wyvern_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Engineering/wyvern_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Janitor/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Janitor/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Janitor/wyvern_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Janitor/wyvern_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Medical/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Medical/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Medical/wyvern_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Medical/wyvern_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Mining/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Mining/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Mining/wyvern_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Mining/wyvern_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/PDV/Assault/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/PDV/Assault/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/PDV/Engineer/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/PDV/Engineer/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/PDV/Medical/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/PDV/Medical/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Peacekeeper/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Peacekeeper/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Peacekeeper/wyvern_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Peacekeeper/wyvern_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Research/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Research/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Research/wyvern_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Research/wyvern_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Security/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Security/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Security/wyvern_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Security/wyvern_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Syndicate/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Syndicate/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/Syndicate/wyvern_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/Syndicate/wyvern_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/TSF/Assault/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/TSF/Assault/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/TSF/Engineer/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/TSF/Engineer/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/TSF/Medical/wyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/TSF/Medical/wyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Large/ViperGroup/SyndicateWyvern.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Large/ViperGroup/SyndicateWyvern.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Cargo/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Cargo/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Engineering/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Engineering/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Janitor/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Janitor/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Medical/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Medical/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Mining/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Mining/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/PDV/Assault/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/PDV/Assault/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/PDV/Engineer/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/PDV/Engineer/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/PDV/Medical/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/PDV/Medical/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Peacekeeper/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Peacekeeper/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Security/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Security/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Service/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Service/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/Standard/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/Standard/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/TSF/Assault/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/TSF/Assault/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/TSF/Engineer/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/TSF/Engineer/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/TSF/Medical/zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/TSF/Medical/zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Assault.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Assault.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Base.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Base.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Engineering.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Engineering.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Medical.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Medical.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Zoomba.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Small/ViperGroup/Zoomba.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/k4t_loader.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/k4t_loader.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/k4t_turtleneck.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/k4t_turtleneck.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Cargo/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Cargo/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Clown/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Clown/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Clown/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Clown/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Clown/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Clown/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Clown/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Clown/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Clown/k4t.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Clown/k4t.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/k4t_hazard.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/k4t_hazard.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/k4t_technician.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/k4t_technician.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Engineering/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Engineering/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/k4t_domestic.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/k4t_domestic.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/k4t_viscera.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/k4t_viscera.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Janitor/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Janitor/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/k4t_doc.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/k4t_doc.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/k4t_field_medic.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/k4t_field_medic.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Medical/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Medical/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/k4t_rookie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/k4t_rookie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/k4t_veteran.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/k4t_veteran.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/nika_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/nika_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Mining/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Mining/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Ninja/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Ninja/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Ninja/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Ninja/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Ninja/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Ninja/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Ninja/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Ninja/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Ninja/k4t.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Ninja/k4t.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Ninja/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Ninja/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Ninja/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Ninja/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Ninja/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Ninja/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Assault/k4t.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Assault/k4t.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Assault/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Assault/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Assault/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Assault/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Assault/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Assault/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/k4t_hazard.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/k4t_hazard.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/k4t_technician.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/k4t_technician.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Engineer/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/k4t_doc.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/k4t_doc.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/k4t_field_medic.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/k4t_field_medic.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/seraph.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/PDV/Medical/seraph.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/k4t.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/k4t.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Peacekeeper/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/readme.md`](../../../Resources/Textures/_WG/BorgSkins/Tall/readme.md)
- [`Resources/Textures/_WG/BorgSkins/Tall/Research/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Research/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Research/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Research/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Security/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Security/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Security/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Security/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Security/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Security/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Security/k4t.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Security/k4t.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Security/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Security/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Security/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Security/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Security/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Security/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/dullahan_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/dullahan_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/k4t_80s.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/k4t_80s.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/k4t_barista.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/k4t_barista.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/k4t_dispenser.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/k4t_dispenser.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/meka_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/meka_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Service/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Service/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Syndicate/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Syndicate/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Syndicate/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Syndicate/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Syndicate/dullahan_taur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Syndicate/dullahan_taur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Syndicate/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Syndicate/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Syndicate/k4t.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Syndicate/k4t.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Syndicate/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Syndicate/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Syndicate/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Syndicate/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Syndicate/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Syndicate/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Tarkon/dullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Tarkon/dullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/Tarkon/dullahan_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/Tarkon/dullahan_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Assault/k4t.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Assault/k4t.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Assault/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Assault/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Assault/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Assault/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Assault/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Assault/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/k4t_hazard.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/k4t_hazard.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/k4t_technician.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/k4t_technician.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Engineer/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/k4t_doc.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/k4t_doc.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/k4t_field_medic.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/k4t_field_medic.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/meka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/meka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/nika.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/nika.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/niko.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/niko.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/niko_alt.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/TSF/Medical/niko_alt.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateDullahan.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateDullahan.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateDullahanTaur.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateDullahanTaur.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateK4T.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateK4T.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateMeka.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateMeka.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateNiKA.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateNiKA.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateNiKO.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Tall/ViperGroup/SyndicateNiKO.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Cargo/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Cargo/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Cargo/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Cargo/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Cargo/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Cargo/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Cargo/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Cargo/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Cargo/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Cargo/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Cargo/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Cargo/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Cargo/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Cargo/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Cargo/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Cargo/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/cat_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/cat_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/kitty_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/kitty_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/otie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/otie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/pup_dozer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/pup_dozer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Engineering/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Engineering/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/kitty_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/kitty_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/otie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/otie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/scrubpuppy.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/scrubpuppy.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Janitor/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Janitor/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/cat_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/cat_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/kitty_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/kitty_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Medical/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Medical/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/blade.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/blade.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/cat_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/cat_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/kitty_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/kitty_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/otie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/otie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Mining/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Mining/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Ninja/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Ninja/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Ninja/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Ninja/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/otie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/otie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Assault/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/otie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/otie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/pup_dozer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/pup_dozer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Engineer/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/PDV/Medical/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Peacekeeper/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Research/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Research/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Research/cat_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Research/cat_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Research/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Research/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Research/kitty_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Research/kitty_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Research/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Research/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Research/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Research/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/cat_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/cat_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/kitty_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/kitty_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/otie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/otie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Security/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Security/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/cat_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/cat_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/kitty_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/kitty_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/partyhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/partyhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Service/vale_dark.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Service/vale_dark.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Syndicate/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Syndicate/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/Syndicate/myomer_extras.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/Syndicate/myomer_extras.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/otie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/otie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Assault/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/otie.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/otie.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/pup_dozer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/pup_dozer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Engineer/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/alina.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/alina.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/borgi.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/borgi.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/c9_t7o.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/c9_t7o.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/darkhound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/darkhound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/drake.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/drake.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/hound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/hound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/k1_t7y.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/k1_t7y.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/myomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/myomer.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/vale.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/TSF/Medical/vale.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/ViperGroup/MedicalHound.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/ViperGroup/MedicalHound.rsi/)
- [`Resources/Textures/_WG/BorgSkins/Wide/ViperGroup/SyndicateMyomer.rsi/`](../../../Resources/Textures/_WG/BorgSkins/Wide/ViperGroup/SyndicateMyomer.rsi/)

### Tools

- [`Tools/_WG/BorgSkins/convert.py`](../../../Tools/_WG/BorgSkins/convert.py)
- [`Tools/_WG/BorgSkins/recolor.py`](../../../Tools/_WG/BorgSkins/recolor.py)
- [`Tools/_WG/BorgSkins/zoomba.py`](../../../Tools/_WG/BorgSkins/zoomba.py)

## Non-modular edits

- [`Content.Shared/Silicons/Borgs/SharedBorgSwitchableTypeSystem.cs`](../../Silicons/Borgs/SharedBorgSwitchableTypeSystem.cs): tells the skin's pose system which subtype was chosen

<!-- WOLFGATE-GENERATED END -->
