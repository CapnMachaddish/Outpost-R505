# Weapons

Client-predicted guns and some weapon content. The shooter's client fires its own copy of each projectile and hitscan
beam, so shots appear the moment they're fired; the server links its copy to the prediction and hides it from the
shooter. When the server fires fewer rounds than a request predicted (a burst it carried on itself, a late request it
had already caught up), it names the unfired copies in `WGPredictedShotsRefusedEvent` and the shooter's client drops
them, so no phantom round flies on. A shot the server fires without the shooter's client predicting it, such as
an execution, sends `WGAmmoCounterRefreshEvent` so the client redraws that gun's ammo counter
(`SharedGunSystem.RefreshUnpredictedAmmo`). Also material bullet impact and punch sounds ported from Skyrat-tg, a Mosin loadout for the Contractor, and the Strix
.357 revolver with extra Vagrant gun loadouts. A revolver's reload and empty treat a chamber whose round is gone, or
hasn't reached the client yet, as empty, where it used to throw and could take the client down mid-reload.

Research: Viper Group Weaponry Advanced Viper Group Weaponry, which allows for the EG-1 Taro, its ammo, to be properly added
to the game like other firearms for other factions, and also, more unique VG guns could be added to these research nodes in the future
With this, Taro can be printed at the VG lathe. If you somehow find a Taro as a vagrant, you can still print revolver cells in your merc
lathe. Research costs and material costs are on par with TSF ones.
EG-1 Taro uses its own unique revolver cells, which fires 8 shots (except overclocked which only does 4), overclocked deals about double the damage
but has a significant slowdown on the ROF from the already pretty slow 1.5 to 0.6. Pulse shots can penetrate the first mob and hit the second.
X-ray, contrary to what you may think, doesn't go through walls. Some of its damage is replaced with radiation damage. Woe.

Hand-held lasers are the sustain choice against ballistics' burst: the retro laser and the NF laser pistol, the laser
rifle, the energy gun and the Svalinn fire at 3 a second (the laser cannon at 2, the makeshift at 2.5), and all but the
cell-fed Svalinn win a shot back every 4 to 6 seconds once they've been idle for 2. Their Heat burns hurt more than gunshot
wounds (`BurnWound` pain 1.2 a point of severity, in Wolfmed's markers). The standard pulse rifle hits a little harder:
`RiflePulse`, which the mech pulse gun shares, deals Heat 29.

A ship gun's beam passes through its own ship and everything aboard, as its shells do (`WGOwnHullBeamSystem`). A beam
reflected off another grid can still hit the ship that fired it.

Ship guns sold or dropped as flatpacks can be unwrenched again: the Rubicon (`WeaponTurretM220`) and the M381 Charon
reload variant (`WeaponTurretCharonReload`) inherit the anchorable artillery bases (30 s to wrench) instead of
upstream's unanchorable ones, so a gun unpacked onto a hardpoint isn't stuck there. With those bases both now count
for pirate `ShipWeapon` bounties and can be pulled, and the Charon also turns (`Rotatable`) while unanchored. The
Rubicon's own components sit on the abstract `WGWeaponTurretM220Base`; the raiders' ion disruptor (`WGIonDisruptor`)
builds on it with the unanchorable base, so it has no `Anchorable`, isn't pullable or a bounty item, and keeps
`RequiresGrid`, so it's destroyed once it drifts off a grid. Capital and station guns that are only built into maps
stay unanchorable. In the same change asteroid rocks moved to the `StructuralInorganic` damage container
(AsteroidMining), so they also take the Structural part of ship-collision damage and break up sooner when rammed.

How well someone aims (`PlayerAccuracyModifier`: Oni, grown Reptilian claws) multiplies the spread a gun has in hand, after
the two-handed grip and the attachments. `WGHeldGunSpreadEvent` asks the holder at that point. With `beforeGrip`, as on
the Chimera, it multiplies the loose spread first, and the grip then takes off only its usual share.

Entry points: the `GunSystem.Prediction` partials (shared, client and server), `impacts.yml` with the sounds under
`Resources/Audio/_WG/Weapons`, and `WGContractorMosinLoadout`. `WGGunPredictionTest` covers prediction.

The Strix (`WGWeaponRevolverStrix`) is a six-shot .357 revolver that hits harder per shot than a stock revolver but
fires slowly. Vagrants with the civilian veteran playtime (`MonoCivVet`) take it from the special gun loadout
(`WGContractorSpecialGunStrix`); a mercenary techfab prints it after Advanced Mercenary Weaponry Production. The
same special gun group also offers cased Merc POI vend guns (`WGWeaponCaseLong*Registered`), and the Vagrant
sidearm group the vend's sidearms and knives.

Handheld guns have no armor-piercing rounds. The plasteel AP family, both .357 AP rounds, the 12 and 4 gauge AP slugs
and flechettes and the plasteel crossbow bolt are gone, with their recipes and the Plasteel Core Ammunition technology;
the technologies that needed it now need Material Research 2. A saved round, magazine, box or preloaded revolver loads as
the ordinary one (`Resources/migration.yml`). A few guns keep an ordinary round that happens to pierce: the 8x65mm SKR,
the 14.5x114mm Hristov and the Shenzhen. `ArmorPiercingRoundsTest` lists those and fails on any other.

One-handed guns fire beside a raised shield: every pistol, revolver and SMG, ballistic or energy, and the energy gun.
None of them needs both hands; an SMG with a two-handed grip fires without its bonus, since the shield has the other
hand. Rifles, shotguns (sawn-off ones too), machine guns and launchers are still refused, all but the one-handed "Dignity"
energy shotgun, which fires wider there. A gun is exempt through
`CanShootWithShield`, mostly from its base (`BaseWeaponPistol`, `BaseWeaponRevolver`, `BaseWeaponSubMachineGun`,
`BaseWeaponBatterySmall`, `BaseWeaponPowerCellSmall`), so a new one-handed gun with another base needs its own;
`enabled: false` takes the exemption back off a gun that inherits it, such as the HCLM, a light machine gun on the
revolver base. Upstream exempted ballistic sidearms only. `ShieldSidearmTest` covers the rule.

To let a gun fire beside a shield at a cost, add `WGShieldSpread` next to its `CanShootWithShield`. It works on any gun and
applies only while the holder has a shield up (`WGShieldSpreadSystem.HasShieldUp`):

    - type: CanShootWithShield
    - type: WGShieldSpread
      multiplier: 1.75 # the fan of a shell's pellets and the gun's own scatter, 1.5 by default
      addedAim: 6      # degrees added to the arc a shot may stray in, for a gun too accurate for the multiplier to show

Examining the gun shows the multiplier. The scatter goes through `WGGetAimSpreadEvent`, raised on the gun for each shot on
the server and on the client that predicts it, so other systems can widen or tighten a shot without touching recoil.

Impact blasts stay on the hull they hit. The projectile sweep holds each hit on the struck grid, and `QueueExplosion`
keeps a grid-held entity in that grid's frame even off its tiles. Before, a shell detonating on a hull's outer face was
queued in map coordinates and spawned a tick later, so a ship closing faster than a wall's width per tick carried the
blast inside an intact wall. `WGHullImpactTest` covers flat and diagonal walls at closing speeds up to 40 m/s.

The sweep is `ProjectileSystem.Sweep.cs`; upstream's own stays in `Update` for merges and never runs. It runs on the
tick's first physics substep, so a round fired by any system this tick is swept before it first moves. Each moving grid
near a round's path gets a ray of its own, at the round's velocity relative to that grid: a single ray in the round's
frame covers only its own travel, so a hull closing faster than its thickness per tick could pass the round between two
ticks. The soonest hit across all rays wins, and the round is held on it in the struck grid's frame.

A round a deflector field lets through is swept again from the field in the same tick. Before, the sweep ended at the
field and the round flew a whole tick unswept, up to 10 m, which put shells inside hulls whose walls all stood.
`WGHullTunnelTest` fires rounds and turret shots from every bearing at a sealed hull that is still, flying, turning or
shielded; `ShellStopsAtClosingHullFromAnyRange` covers every phase of the sweep at 40 and 60 m/s.

Live runs `physics.target_minimum_tickrate` 30, one physics step a tick. The hold creeps a metre a tick, which in one
step can carry the round out of the far side of the wall: it then hit whoever stood behind, or its fuse went off
inside. `WGHullTunnelTest` runs at both 60 and 30.

A held round has `WGSweepHoldComponent`: it can hit nothing but what it was held on, so the creep cannot reach someone
standing behind a window, and if the physics contact has not landed by the next tick the sweep sets off its warhead and
lands the hit itself (`HeldRoundLandsItsHitWithoutAContact`).

Flak shrapnel (`Shrapnel90mmFlak`) has a 4 m hit circle for catching missiles, which also reached people behind a hull.
`WGProximityShrapnelComponent` keeps the circle for rounds and things adrift; anything aboard a grid has to be within
its `Reach` (`FlakShrapnelStopsAtTheHull`).

`physics.broadphase_margin` must stay 0: at 0.1 every 90 mm HE shell in `WGHullTunnelTest` damages what stands behind
the wall it hits, while 20 mm rounds are still stopped.

A ship gun with `WGLoaderAutoFeed` refills from its linked ammo loaders after each shot, so a single-round gun such as
the CHARON keeps firing without a click in the loader window per slug. `WGLoaderAutoFeedTest` covers the CHARON.
The Echidna's salvaged one (`WGWeaponTurretCharonSalvaged`) has neither that nor a device link, so it is loaded by hand
only. It is a prototype of its own because repairs rebuild a part from its prototype, not from edits made on the map.

A crowbar levers a loose ship gun onto a clear tile near the user, with room for all of it, out of a wall it is wedged in
(`WGLooseShipGunSystem`). It takes only a gun a wrench can unbolt and that is already unbolted, raises the same
`UnanchorAttemptEvent` a wrench does, and never moves a gun to another grid; a gun adrift in space comes onto the user's.

An ammo box used in hand puts its next round in the free hand, and a click on a bandolier with the box fills it, as does
any storage that holds rounds but not the box (`SharedGunSystem.AmmoBox.cs`, `AmmoBoxHandlingTest`).

Guns above 5 shots/s play the networked gunshot sound at most once per 0.2 s. The shooter still hears every shot
predicted on their own client; this only cuts the audio entities other players receive (`GunSystem.WGGunshotAudio.cs`,
`GunshotAudioThrottleTest`).

No entity prototype may carry two ammo providers: both answer the same shot, which then draws two rounds and fails the
gun system's debug assertion. `SingleAmmoProviderTest` checks every prototype. The disposable ballistic turret
(`WeaponTurretSyndicateDisposable`) inherited a battery-fed provider on top of its 50 rounds of 9mm and keeps the 9mm.

A weapon that is its own gun fired with the secondary key, such as a ranged mob played by a ghost role, leaves that key
to the gun: the client melee system no longer disarms or heavy-attacks on it, since the swing's cooldown cancelled the
shot (`MeleeWeaponSystem.SecondaryKey.cs`, `SecondaryKeyGunTest`).

A gun takes its rounds from one ammo provider. The rogue catcher unit (`MobRogueSiliconCatcher`) had two, its bolas and
a viscerator launcher, so one shot drew two rounds and failed the gun system's debug assertion whenever one fired; it
keeps the bolas (`CatcherAmmoTest`).

Bows and crossbows are sold at the PMC liberation station on Caelestinus Central, with a filled quiver for each
(`WGClothingBeltQuiverFilled` holds the arrows).

### Lawbringer security

Only the Caelestinus security techfab prints the DT-12, listed under Weapons and Energy.
Firing the DT-12 or changing programs requires both a Judge or Overseer job and a body registered at Bench spawn.
The client predicts menu opening for authorized occupants. The server checks the current job on every request.
Medical clones inherit registration. A stolen ID or a Judge mind transferred into an unregistered body grants no access.
An unauthorized trigger pull plays a warning and shocks the wielder, subject to insulation and a five-second
cooldown. An emag bypasses both checks on that pistol. A demag restores them without removing upgrades.
WGLawbringerSecuritySystem uses WGBenchSystem.IsJudge
and the standard Interaction emag flag. Unauthorized shots play Intruder.wav.

Lawbringer voice lines and sounds produced by [Hewlaq](https://hewlaq.com/en-eur).

### Lawbringer upgrades

Print chips under Attachments at the Caelestinus security techfab using a monolithic crystal and sheets.
Use an upgrade chip on a DT-12 to add its mode to the radial menu. All three fit on the same pistol. Rapid Fire costs 75 charge per shot. Double Whammy costs 100 per trigger pull.
A successful installation consumes the chip. Admins can spawn `WGLawbringerUpgradeRapidFire`,
`WGLawbringerUpgradeScatterShot` and `WGLawbringerUpgradeDoubleWhammy`.
The chips and rounds are defined in `lawbringer_upgrades.yml`.
`WGLawbringerUpgradeSystem` installs the modes and `WGLawbringerModeSystem` handles trigger and recoil changes.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Weapons/Projectiles/ProjectileSystem.Sweep.cs`](Projectiles/ProjectileSystem.Sweep.cs)
- [`Content.Server/_WG/Weapons/Projectiles/ProjectileSystem.SweepCast.cs`](Projectiles/ProjectileSystem.SweepCast.cs)
- [`Content.Server/_WG/Weapons/Projectiles/WGProximityShrapnelComponent.cs`](Projectiles/WGProximityShrapnelComponent.cs)
- [`Content.Server/_WG/Weapons/Projectiles/WGProximityShrapnelSystem.cs`](Projectiles/WGProximityShrapnelSystem.cs)
- [`Content.Server/_WG/Weapons/Projectiles/WGSweepHoldComponent.cs`](Projectiles/WGSweepHoldComponent.cs)
- [`Content.Server/_WG/Weapons/Ranged/Components/WGGunshotAudioThrottleComponent.cs`](Ranged/Components/WGGunshotAudioThrottleComponent.cs)
- [`Content.Server/_WG/Weapons/Ranged/Systems/GunSystem.Prediction.cs`](Ranged/Systems/GunSystem.Prediction.cs)
- [`Content.Server/_WG/Weapons/Ranged/Systems/GunSystem.WGGunshotAudio.cs`](Ranged/Systems/GunSystem.WGGunshotAudio.cs)
- [`Content.Server/_WG/Weapons/Ranged/Systems/WGLoaderAutoFeedSystem.cs`](Ranged/Systems/WGLoaderAutoFeedSystem.cs)
- [`Content.Server/_WG/Weapons/Ranged/Systems/WGShipGunBeamSystem.cs`](Ranged/Systems/WGShipGunBeamSystem.cs)
- [`Content.Server/_WG/Weapons/WGLawbringerSecuritySystem.cs`](WGLawbringerSecuritySystem.cs)
- [`Content.Server/_WG/Weapons/WGLawbringerUpgradeComponent.cs`](WGLawbringerUpgradeComponent.cs)
- [`Content.Server/_WG/Weapons/WGLawbringerUpgradeSystem.cs`](WGLawbringerUpgradeSystem.cs)
- [`Content.Server/_WG/Weapons/WGLooseShipGunSystem.cs`](WGLooseShipGunSystem.cs)

### Shared

- [`Content.Shared/_WG/Weapons/Ranged/Components/WGLoaderAutoFeedComponent.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Components/WGLoaderAutoFeedComponent.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Components/WGShieldSpreadComponent.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Components/WGShieldSpreadComponent.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Events/WGAmmoCounterRefreshEvent.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Events/WGAmmoCounterRefreshEvent.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Events/WGGetAimSpreadEvent.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Events/WGGetAimSpreadEvent.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Events/WGOwnHullBeamEvent.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Events/WGOwnHullBeamEvent.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Events/WGPredictedShotsRefusedEvent.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Events/WGPredictedShotsRefusedEvent.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Systems/SharedGunSystem.AmmoBox.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Systems/SharedGunSystem.AmmoBox.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Systems/SharedGunSystem.AmmoRefresh.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Systems/SharedGunSystem.AmmoRefresh.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Systems/SharedGunSystem.Prediction.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Systems/SharedGunSystem.Prediction.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Systems/WGOwnHullBeamSystem.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Systems/WGOwnHullBeamSystem.cs)
- [`Content.Shared/_WG/Weapons/Ranged/Systems/WGShieldSpreadSystem.cs`](../../../Content.Shared/_WG/Weapons/Ranged/Systems/WGShieldSpreadSystem.cs)
- [`Content.Shared/_WG/Weapons/SelectableAmmoSystem.cs`](../../../Content.Shared/_WG/Weapons/SelectableAmmoSystem.cs)
- [`Content.Shared/_WG/Weapons/WGCellGunSystem.cs`](../../../Content.Shared/_WG/Weapons/WGCellGunSystem.cs)
- [`Content.Shared/_WG/Weapons/WGHeldGunSpreadEvent.cs`](../../../Content.Shared/_WG/Weapons/WGHeldGunSpreadEvent.cs)
- [`Content.Shared/_WG/Weapons/WGLawbringerModeSystem.cs`](../../../Content.Shared/_WG/Weapons/WGLawbringerModeSystem.cs)
- [`Content.Shared/_WG/Weapons/WGLawbringerSecurityComponent.cs`](../../../Content.Shared/_WG/Weapons/WGLawbringerSecurityComponent.cs)
- [`Content.Shared/_WG/Weapons/WGShipGunFreedDoAfterEvent.cs`](../../../Content.Shared/_WG/Weapons/WGShipGunFreedDoAfterEvent.cs)

### Client

- [`Content.Client/_WG/Weapons/Melee/MeleeWeaponSystem.SecondaryKey.cs`](../../../Content.Client/_WG/Weapons/Melee/MeleeWeaponSystem.SecondaryKey.cs)
- [`Content.Client/_WG/Weapons/Ranged/Systems/GunSystem.Prediction.cs`](../../../Content.Client/_WG/Weapons/Ranged/Systems/GunSystem.Prediction.cs)
- [`Content.Client/_WG/Weapons/Ranged/Systems/WGAmmoCounterRefreshSystem.cs`](../../../Content.Client/_WG/Weapons/Ranged/Systems/WGAmmoCounterRefreshSystem.cs)
- [`Content.Client/_WG/Weapons/Ranged/Systems/WGPredictedShotRefusalSystem.cs`](../../../Content.Client/_WG/Weapons/Ranged/Systems/WGPredictedShotRefusalSystem.cs)
- [`Content.Client/_WG/Weapons/WGLawbringerPredictionSystem.cs`](../../../Content.Client/_WG/Weapons/WGLawbringerPredictionSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Weapons/AmmoBoxHandlingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/AmmoBoxHandlingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/ArmorPiercingRoundsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/ArmorPiercingRoundsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/AttachmentWieldBonusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/AttachmentWieldBonusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/CatcherAmmoTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/CatcherAmmoTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/EventGridHardpointTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/EventGridHardpointTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/GunshotAudioThrottleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/GunshotAudioThrottleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/HeldGunSpreadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/HeldGunSpreadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/HitscanJumpShooterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/HitscanJumpShooterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/HitscanPointBlankTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/HitscanPointBlankTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/LawbringerSecurityTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/LawbringerSecurityTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/LooseShipGunTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/LooseShipGunTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/NpcHitscanTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/NpcHitscanTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/ProjectileSweepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/ProjectileSweepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/RevolverEmptiedRoundsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/RevolverEmptiedRoundsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/RevolverStaleRoundTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/RevolverStaleRoundTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/SecondaryKeyGunTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/SecondaryKeyGunTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/ShieldSidearmTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/ShieldSidearmTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/ShieldSpreadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/ShieldSpreadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/ShipGunBeamOwnHullTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/ShipGunBeamOwnHullTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/ShotBehindShooterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/ShotBehindShooterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/SingleAmmoProviderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/SingleAmmoProviderTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/SpinningGridShotTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/SpinningGridShotTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/WGGunPredictionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/WGGunPredictionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/WGHullImpactTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/WGHullImpactTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/WGHullTunnelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/WGHullTunnelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/WGLoaderAutoFeedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/WGLoaderAutoFeedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/WGShipGunAnchoringTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/WGShipGunAnchoringTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/WGShipGunGuideTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/WGShipGunGuideTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Weapons/WGSweepLookupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Weapons/WGSweepLookupTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Weapons/bows.yml`](../../../Resources/Prototypes/_WG/Weapons/bows.yml)
- [`Resources/Prototypes/_WG/Weapons/Guns/revolvers.yml`](../../../Resources/Prototypes/_WG/Weapons/Guns/revolvers.yml)
- [`Resources/Prototypes/_WG/Weapons/lawbringer_upgrades.yml`](../../../Resources/Prototypes/_WG/Weapons/lawbringer_upgrades.yml)
- [`Resources/Prototypes/_WG/Weapons/Loadouts/gun.yml`](../../../Resources/Prototypes/_WG/Weapons/Loadouts/gun.yml)
- [`Resources/Prototypes/_WG/Weapons/ship_guns.yml`](../../../Resources/Prototypes/_WG/Weapons/ship_guns.yml)
- [`Resources/Prototypes/_WG/Weapons/ship_impacts.yml`](../../../Resources/Prototypes/_WG/Weapons/ship_impacts.yml)
- [`Resources/Prototypes/_WG/Weapons/SoundCollections/impacts.yml`](../../../Resources/Prototypes/_WG/Weapons/SoundCollections/impacts.yml)
- [`Resources/Prototypes/_WG/Weapons/taro.yml`](../../../Resources/Prototypes/_WG/Weapons/taro.yml)
- [`Resources/Prototypes/_WG/Weapons/viper_weaponry.yml`](../../../Resources/Prototypes/_WG/Weapons/viper_weaponry.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Weapons/lawbringer_upgrades.ftl`](../../../Resources/Locale/en-US/_WG/Weapons/lawbringer_upgrades.ftl)
- [`Resources/Locale/en-US/_WG/Weapons/loose-ship-gun.ftl`](../../../Resources/Locale/en-US/_WG/Weapons/loose-ship-gun.ftl)
- [`Resources/Locale/en-US/_WG/Weapons/weapons.ftl`](../../../Resources/Locale/en-US/_WG/Weapons/weapons.ftl)

### Textures

- [`Resources/Textures/_WG/Weapons/Guns/Revolvers/strix.rsi/`](../../../Resources/Textures/_WG/Weapons/Guns/Revolvers/strix.rsi/)

### Audio

- [`Resources/Audio/_WG/Weapons/Guns/attributions.yml`](../../../Resources/Audio/_WG/Weapons/Guns/attributions.yml)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/attributions.yml`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/attributions.yml)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Baton.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Baton.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Bulldoze.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Bulldoze.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Disable.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Disable.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Double_Whammy.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Double_Whammy.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Execute.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Execute.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Grenade.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Grenade.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Hotshot.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Hotshot.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Intruder.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Intruder.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Rapid_Fire.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Rapid_Fire.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Ricochet.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Ricochet.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Scatter_Shot.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Scatter_Shot.wav)
- [`Resources/Audio/_WG/Weapons/Guns/Lawbringer/Sleepy_Shot.wav`](../../../Resources/Audio/_WG/Weapons/Guns/Lawbringer/Sleepy_Shot.wav)
- [`Resources/Audio/_WG/Weapons/Guns/pulse_rifle.ogg`](../../../Resources/Audio/_WG/Weapons/Guns/pulse_rifle.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/attributions.yml`](../../../Resources/Audio/_WG/Weapons/Impacts/attributions.yml)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_01.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_01.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_02.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_02.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_03.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_03.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_04.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_04.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_05.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_05.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_06.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_06.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_07.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_07.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_08.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_08.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_flesh_09.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_flesh_09.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_01.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_01.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_02.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_02.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_03.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_03.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_04.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_04.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_05.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_05.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_06.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_06.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_07.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_07.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_08.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_08.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_09.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_09.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_glass_10.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_glass_10.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_01.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_01.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_02.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_02.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_03.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_03.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_04.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_04.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_05.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_05.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_06.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_06.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_07.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_07.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_08.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_08.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_09.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_09.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_masonry_10.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_masonry_10.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_01.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_01.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_02.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_02.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_03.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_03.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_04.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_04.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_05.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_05.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_06.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_06.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_07.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_07.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_08.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_08.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_09.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_09.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_10.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_10.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_11.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_11.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_12.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_12.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_13.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_13.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_14.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_14.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_15.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_15.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_16.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_16.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_metal_17.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_metal_17.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_01.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_01.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_02.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_02.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_03.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_03.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_04.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_04.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_05.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_05.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_06.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_06.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_07.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_07.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_08.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_08.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_09.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_09.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_snow_10.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_snow_10.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_01.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_01.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_02.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_02.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_03.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_03.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_04.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_04.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_05.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_05.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_06.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_06.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_07.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_07.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_08.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_08.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_09.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_09.ogg)
- [`Resources/Audio/_WG/Weapons/Impacts/impact_wood_10.ogg`](../../../Resources/Audio/_WG/Weapons/Impacts/impact_wood_10.ogg)
- [`Resources/Audio/_WG/Weapons/Punches/attributions.yml`](../../../Resources/Audio/_WG/Weapons/Punches/attributions.yml)
- [`Resources/Audio/_WG/Weapons/Punches/punch1.ogg`](../../../Resources/Audio/_WG/Weapons/Punches/punch1.ogg)
- [`Resources/Audio/_WG/Weapons/Punches/punch3.ogg`](../../../Resources/Audio/_WG/Weapons/Punches/punch3.ogg)

## Non-modular edits

- [`Content.Client/_Emberfall/Weapons/Ranged/Overlays/Systems/TracerSystem.cs`](../../../Content.Client/_Emberfall/Weapons/Ranged/Overlays/Systems/TracerSystem.cs): a hidden projectile draws no trail, e.g. the server's copy of a shot the shooter predicted
- [`Content.Client/_Goobstation/AmmoSelector/AmmoSelectorMenu.xaml.cs`](../../../Content.Client/_Goobstation/AmmoSelector/AmmoSelectorMenu.xaml.cs): Apply the mode's optional icon tint
- [`Content.Client/_RMC14/Weapons/Ranged/Prediction/GunPredictionSystem.cs`](../../../Content.Client/_RMC14/Weapons/Ranged/Prediction/GunPredictionSystem.cs)
  - Linq no longer used, Numerics for the sweep
  - OnShootRequest moved to SharedGunSystem, which now replays RequestShootEvent when repredicting
  - _gun and OnShootRequest moved to SharedGunSystem, which now replays RequestShootEvent when repredicting
  - hits found by the sweep, applied once the query is done
  - collisions that arrived outside a first-time tick, handled on the next one
  - SharedGunSystem.OnShootRequest replays RequestShootEvent when repredicting instead
  - sweep copies fired this tick before physics moves them
  - off every map its coordinates name itself, and setting those throws
  - moved to SharedGunSystem.OnShootRequest, which now replays RequestShootEvent when repredicting
  - hits go through Hit, filtered like the server and deferred off first-time ticks
  - same filter as SharedProjectileSystem.OnStartCollide, which skips predicted copies
  - contacts that fire while applying state are held until the next first-time tick
  - hide the server's copy from the shooter, whose client already shows its predicted one
  - client hit detection for predicted copies
  - the server's copy is gone, so drop a predicted copy that never registered a hit.
  - a projectile that outlived its prediction is shown to the shooter again
  - plays a predicted copy's impact, reports it to the server and stops the copy where it hit.
  - raycasts each predicted copy along this tick's travel, like the server does
  - mirrors the server-only ship shield veto: ship shields only stop ship weapons
  - mirrors the server's raycast filter
  - server copies stay hidden, hits come from collisions and the sweep
  - copies that hit last tick have been drawn at the impact point, so remove them now
  - collisions that arrived while applying state
- [`Content.Client/Weapons/Melee/MeleeWeaponSystem.cs`](../../../Content.Client/Weapons/Melee/MeleeWeaponSystem.cs): a weapon whose own gun fires on the secondary key leaves that key to the gun
- [`Content.Client/Weapons/Ranged/Systems/GunSystem.cs`](../../../Content.Client/Weapons/Ranged/Systems/GunSystem.cs)
  - predicted copies move on the tick they're fired, like the server's
  - also draws the beams this client predicts locally
  - a point-blank beam has no length to draw, and its scale logged an error
  - keeps the Mono multi-shot offset in step with the server
  - no requests with the trigger up; the server finishes a started burst itself.
  - a burst still runs out
  - one slot per fired projectile, holding its predicted copy's id
  - this client already drew this shot's beams
  - recoil and predicted copies
  - fired as its own predicted copy
  - draw the beam now rather than waiting for the server's
  - the server fires the hitscan, so don't leak the client-side ammo
- [`Content.Server/_DV/Execution/ExecutionSystem.cs`](../../_DV/Execution/ExecutionSystem.cs): redraw the executor's ammo counter after this unpredicted shot
- [`Content.Server/_DV/Weapons/Ranged/Systems/EnergyGunSystem.cs`](../../_DV/Weapons/Ranged/Systems/EnergyGunSystem.cs): synchronize the ammo provider used by client-predicted shots
- [`Content.Server/_RMC14/Weapons/Ranged/Prediction/GunPredictionSystem.cs`](../../_RMC14/Weapons/Ranged/Prediction/GunPredictionSystem.cs)
  - unused, RequestShootEvent is handled by SharedGunSystem.OnShootRequest now
  - RequestShootEvent is handled once, by SharedGunSystem.OnShootRequest
  - drain hit reports before this tick's collisions, so a shot the shooter predicted resolves as theirs
  - moved to SharedGunSystem.OnShootRequest, handled once there
  - a target on another map never counts as a hit
  - one report per projectile is an anti-abuse gate, not just a dedupe. Collides never raises
- [`Content.Server/Explosion/EntitySystems/ExplosionSystem.cs`](../../Explosion/EntitySystems/ExplosionSystem.cs): an entity held on a grid keeps that grid's frame even just off its tiles.
- [`Content.Server/Projectiles/ProjectileSystem.cs`](../../Projectiles/ProjectileSystem.cs)
  - the sweep subscribes to the physics substep
  - the hit landed, so the sweep need not land it
  - a handled hit returns before the shared Dirty, so network the spent flag here
  - the sweep is ProjectileSystem.Sweep.cs, run on the first physics substep
- [`Content.Server/Weapons/Ranged/Systems/GunSystem.cs`](../../Weapons/Ranged/Systems/GunSystem.cs)
  - the engine's velocity at a point leaves out the grid's spin, which then went into every shot
  - seeded so the shooter's client predicts the same spread
  - cap networked gunshot audio for guns above 5 shots/s
  - links to the shooter's predicted copy, see _WG/Weapons/Ranged/Systems/GunSystem.Prediction.cs
  - LinearSpread and GetRecoilAngle moved to _WG/Weapons/Ranged/Systems/SharedGunSystem.Prediction.cs so the client can predict them
- [`Content.Shared/_DV/Weapons/Ranged/Components/PlayerAccuracyModifierComponent.cs`](../../../Content.Shared/_DV/Weapons/Ranged/Components/PlayerAccuracyModifierComponent.cs): the multiplier applies to the spread the gun has in hand
- [`Content.Shared/_DV/Weapons/Ranged/Systems/PlayerAccuracyModifierSystem.cs`](../../../Content.Shared/_DV/Weapons/Ranged/Systems/PlayerAccuracyModifierSystem.cs): the multiplier applies to the spread the gun has in hand
- [`Content.Shared/_ES/Weapons/Ranged/Attachments/ESSharedGunAttachmentsSystem.cs`](../../../Content.Shared/_ES/Weapons/Ranged/Attachments/ESSharedGunAttachmentsSystem.cs)
  - moved above the gun refresh, which reads the wield values
  - a gun deleted in someone's hand refreshes on the way out and can't take components
- [`Content.Shared/_Goobstation/Weapons/AmmoSelector/SelectableAmmoPrototype.cs`](../../../Content.Shared/_Goobstation/Weapons/AmmoSelector/SelectableAmmoPrototype.cs)
  - Tint greyscale selector icons independently of the gun light
  - Support individual mode announcements.
- [`Content.Shared/_Goobstation/Weapons/AmmoSelector/SelectableAmmoSystem.cs`](../../../Content.Shared/_Goobstation/Weapons/AmmoSelector/SelectableAmmoSystem.cs): Play mode announcements.
- [`Content.Shared/_Mono/Blocking/Components/CanShootWithShieldComponent.cs`](../../../Content.Shared/_Mono/Blocking/Components/CanShootWithShieldComponent.cs): a gun that inherits the exemption can switch it off, as a child can't drop a component
- [`Content.Shared/_Mono/Weapons/Hitscan/Systems/HitscanDiffractSystem.cs`](../../../Content.Shared/_Mono/Weapons/Hitscan/Systems/HitscanDiffractSystem.cs)
  - a ship gun's beam passes through its own ship
  - the shooter's client draws the split beams too
  - the beam is done once traced; this was leaking an entity per split beam
- [`Content.Shared/_Mono/Weapons/Hitscan/Systems/HitscanMultiRaycastSystem.cs`](../../../Content.Shared/_Mono/Weapons/Hitscan/Systems/HitscanMultiRaycastSystem.cs)
  - a ship gun's beam passes through its own ship
  - okay the rabbit was right here too, reflections should reflect
  - the rabbit was right, making the beams not hit and kill downed people
  - the client predicts the beam only; damage, stun and reflections stay server-side
- [`Content.Shared/_RMC14/Random/Xoroshiro64S.cs`](../../../Content.Shared/_RMC14/Random/Xoroshiro64S.cs): Math.Abs(int.MinValue) throws, and folding negatives biased the low half of the range
- [`Content.Shared/Blocking/BlockingSystem.User.cs`](../../../Content.Shared/Blocking/BlockingSystem.User.cs): a gun can inherit the exemption and have it switched off
- [`Content.Shared/Projectiles/SharedProjectileSystem.cs`](../../../Content.Shared/Projectiles/SharedProjectileSystem.cs)
  - scale by the real ratio, as whole-number division made any tickrate under 60 a threshold of zero
  - the client's GunPredictionSystem handles its predicted copies
  - a reflected projectile is no longer the shooter's predicted bullet, so stop hiding it from them
  - skip these for a shooter whose own predicted copy already played them
  - an item that is only a projectile once shot, such as bread, drags on the floor unless it is in flight
- [`Content.Shared/Weapons/Hitscan/Events/HitscanEvents.cs`](../../../Content.Shared/Weapons/Hitscan/Events/HitscanEvents.cs): predicted hitscan
- [`Content.Shared/Weapons/Hitscan/Systems/HitscanBasicRaycastSystem.cs`](../../../Content.Shared/Weapons/Hitscan/Systems/HitscanBasicRaycastSystem.cs)
  - a chained beam passes through its shooter and the targets it already hit
  - a ship gun's beam passes through its own ship
  - the client predicts the beam only; damage, stun and reflections stay server-side
- [`Content.Shared/Weapons/Hitscan/Systems/HitscanBasicVisualsSystem.cs`](../../../Content.Shared/Weapons/Hitscan/Systems/HitscanBasicVisualsSystem.cs)
  - predicted hitscan beams
  - on the client this only runs for a beam the shooter is predicting, so draw it here and now
  - the shooter's client already drew this beam the moment they fired
- [`Content.Shared/Weapons/Hitscan/Systems/HitscanReflectSystem.cs`](../../../Content.Shared/Weapons/Hitscan/Systems/HitscanReflectSystem.cs): a predicted beam is drawn client-side only; reflections are rolled on the server
- [`Content.Shared/Weapons/Ranged/Components/GunComponent.cs`](../../../Content.Shared/Weapons/Ranged/Components/GunComponent.cs): predicted recoil
- [`Content.Shared/Weapons/Ranged/Events/RequestShootEvent.cs`](../../../Content.Shared/Weapons/Ranged/Events/RequestShootEvent.cs): predicted shot effects
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Ballistic.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Ballistic.cs)
  - a box fills a bandolier
  - a box's round goes to a free hand
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Battery.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Battery.cs)
  - restore projectile prototypes for client-predicted shots
  - replicate projectile prototypes for client-predicted shots
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.cs)
  - one path for both sides that links predicted projectiles
  - a shot at a target on the shooter's own spot has no direction to trace
  - only a spent casing goes; live rounds tipped out of a revolver used to go too
  - unequipping during deletion must not add attachment components back to a terminating entity
  - the rabbit is right sometimes - vests and spread reduction
  - the holder's own aim counts after the grip and the attachments
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Revolver.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Revolver.cs)
  - a cancelled transfer still moved rounds
  - a slot can hold a round that is gone or not yet received; clear it without touching it
  - a round that is gone or not yet received threw on reload, so spawn a fresh one
- [`Content.Shared/Wieldable/SharedWieldableSystem.cs`](../../../Content.Shared/Wieldable/SharedWieldableSystem.cs)
  - a gun loaded from a save skipped map init and had no wield bonus
  - attachable pistols have no wield bonus, which is not an error
- [`Resources/Maps/_Mono/POI/anomalouslab.yml`](../../../Resources/Maps/_Mono/POI/anomalouslab.yml): Armor-piercing 9x19mm cartridges became ordinary ones.
- [`Resources/Maps/centcomm.yml`](../../../Resources/Maps/centcomm.yml): The armor-piercing Mateba and its speed loaders became ordinary ones.
- [`Resources/migration.yml`](../../../Resources/migration.yml): armor-piercing rounds for handheld guns were removed; each becomes the ordinary round, magazine or box
- [`Resources/Prototypes/_DV/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml`](../../../Resources/Prototypes/_DV/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml)
  - fired in one hand, with no two-handed grip to lose
  - was 2; part of the laser sustain buff
  - a kill shot back every 4 s after 2 s idle
- [`Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/AmmoSelector/lawbringer.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/AmmoSelector/lawbringer.yml)
  - Localize the mode tooltip
  - Use greyscale mode icons.
  - Announce the selected mode
  - chemrail for a few modes
  - Match the projectile tint
  - use the railgun sound for Execute
  - different sounds would be cool
  - back to laser
- [`Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Ammunition/Magazines/battery_cell.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Ammunition/Magazines/battery_cell.yml)
  - adjusting the sounds a lil
  - overclocked is Mateba-adjacent damage-wise so it gets an equally adjacent cooldown
  - No Pulse cells in deposit boxes.
- [`Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/lawbringer.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Ammunition/Projectiles/lawbringer.yml)
  - Match mode names to voice lines.
  - Use a tinted projectile sprite.
  - Add colored projectile tracers.
  - it's probably fine, right? heat -> shock
  - what if Execute was like a hybrid damage thing but actually good
  - it's a bit anemic isn't it, increasing the fire, adding a token piercing damage point to reflect that it's uhh, a little flechette you're firing
  - we're doing physical projectiles now that hit people, physically
- [`Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml)
  - a bit more loreful of a description and to denote that it can do both ballistic and energy damage
  - Restrict firing and mode selection to the Bench
- [`Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Battery/magfed_lasers.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Battery/magfed_lasers.yml)
  - no SMG needs both hands, so all of them fire beside a shield
  - BaseWeaponPowerCellSmall -> BaseItem, it uses a bespoke cell and stuff so we're gonna just define things here
  - this looks good for an energy revolver
  - reloading sounds
  - starts with a basic revolver cell
- [`Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Pistols/pistol.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Guns/Pistols/pistol.yml): this ballistic sidearm and its children (Hawk-4, Dragoon, registered copy) fire alongside a shield
- [`Resources/Prototypes/_Mono/Catalogs/Fills/Backpacks/npc_loot_NT.yml`](../../../Resources/Prototypes/_Mono/Catalogs/Fills/Backpacks/npc_loot_NT.yml): armor-piercing rounds were removed
- [`Resources/Prototypes/_Mono/Entities/Markers/Spawners/Random/Loot/weapons.yml`](../../../Resources/Prototypes/_Mono/Entities/Markers/Spawners/Random/Loot/weapons.yml): armor-piercing rounds were removed from the POI ammo tables
- [`Resources/Prototypes/_Mono/Entities/Mobs/Chimera/chimera_base.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Chimera/chimera_base.yml): a chimera stays as bad with two-handed guns as it was
- [`Resources/Prototypes/_Mono/Entities/Objects/Specific/Planet/flora.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Specific/Planet/flora.yml): material bullet impacts
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml): the one-handed shotgun fires beside a raised shield, less accurately
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Battery/ui_energy_weapons.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Battery/ui_energy_weapons.yml): a pistol fires beside a shield, whatever its base
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Projectiles/hitscan.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Projectiles/hitscan.yml): was 25; the pulse rifle hits a little harder
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/registered_loadout_cases.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/registered_loadout_cases.yml): Extra guns for Vagrants, from libertyvend.
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/SMGs/nt.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/SMGs/nt.yml): a heavy-caliber light machine gun is no SMG or sidearm, so the revolver base's shield exemption is switched off
- [`Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Energy/launcher.yml`](../../../Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Energy/launcher.yml): sold and dropped as a flatpack, so it must unwrench; upstream #4041 made it unanchorable
- [`Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Kinetic/charon_launcher.yml`](../../../Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Kinetic/charon_launcher.yml)
  - sold and dropped as a flatpack (M381Flatpack), so it must unwrench
  - a spinal gun takes as long to wrench as the other heavy guns, not the cartridge base's 10 s
  - refill from linked ammo loaders after each shot
- [`Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Kinetic/projectiles.yml`](../../../Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Kinetic/projectiles.yml)
  - a blast this small makes no explosion effect or sound, so the hit shows one
  - the wide circle is for rounds and things adrift, not for people behind a hull
  - Longbow range from 1160 m to 1508 m
  - guided Longbow round reaches about 1500 m
- [`Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Kinetic/standardlarge_kinetic.yml`](../../../Resources/Prototypes/_Mono/Entities/SpaceArtillery/SpaceArtillery/Kinetic/standardlarge_kinetic.yml)
  - refill from linked ammo loaders after each shot
  - reduce Longbow spread
- [`Resources/Prototypes/_Mono/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/_Mono/Entities/Structures/Machines/lathe.yml)
  - give judges attachments
  - Fabricate the Lawbringer and its chips at the Caelestinus security techfab
- [`Resources/Prototypes/_Mono/Loadouts/Contractor/gun.yml`](../../../Resources/Prototypes/_Mono/Loadouts/Contractor/gun.yml)
  - Argenti available
  - Vagrant loadouts match what is in the LibertyVend
  - Loadouts equitable to what's in LibertyVend.
- [`Resources/Prototypes/_Mono/Loadouts/faction_vet_gun.yml`](../../../Resources/Prototypes/_Mono/Loadouts/faction_vet_gun.yml)
  - Extra guns for Vagrants, from libertyvend.
  - New revolver for vagrants
- [`Resources/Prototypes/_Mono/Loadouts/gun.yml`](../../../Resources/Prototypes/_Mono/Loadouts/gun.yml): Extra guns for Vagrants, from libertyvend. Provided in cases.
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Ammo/Intermediate_357_magnum.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Ammo/Intermediate_357_magnum.yml): armor-piercing rounds were removed
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Ammo/Intermediate_5.56x45mm.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Ammo/Intermediate_5.56x45mm.yml): Adding Novalite mags to the mercfab.
- [`Resources/Prototypes/_Mono/Recipes/Lathes/merc_weapons.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/merc_weapons.yml): Strix is craftable through research. Lee Enfield, Keyboard, Energy Gun, Viper and MK32 are craftable.
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/ammo.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/ammo.yml): Adding Novalite mags to the mercfab.
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/Factions/viper_group.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/Factions/viper_group.yml): 'new' VG weapons (just the EG-1 Taro and ammo for now)
- [`Resources/Prototypes/_Mono/Research/arsenal.yml`](../../../Resources/Prototypes/_Mono/Research/arsenal.yml): Make Strix craftable through research
- [`Resources/Prototypes/_Mono/Research/Organizations/mieyo.yml`](../../../Resources/Prototypes/_Mono/Research/Organizations/mieyo.yml): the Sakura needs its .160 smart magazine
- [`Resources/Prototypes/_Mono/Research/Universal/explosives.yml`](../../../Resources/Prototypes/_Mono/Research/Universal/explosives.yml): the armor-piercing ammunition technology it followed was removed
- [`Resources/Prototypes/_Mono/Research/Universal/prerequisites.yml`](../../../Resources/Prototypes/_Mono/Research/Universal/prerequisites.yml): the SKR FMJ box sat in the dynamic pack with no tech to unlock it
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/weaponryworks.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/weaponryworks.yml): bows and crossbows, which could only be crafted or printed
- [`Resources/Prototypes/_NF/Entities/Mobs/NPCs/mob_hostile_rogue_ai.yml`](../../../Resources/Prototypes/_NF/Entities/Mobs/NPCs/mob_hostile_rogue_ai.yml): the catcher keeps one ammo provider, its bolas.
- [`Resources/Prototypes/_NF/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/_NF/Entities/Structures/Machines/lathe.yml): printable IR cells wow!
- [`Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/mercenary_techfab.yml`](../../../Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/mercenary_techfab.yml)
  - LiberationVend weapons made craftable.
  - Make Strix and energy gun craftable through research.
- [`Resources/Prototypes/_Nuclear14/Entities/Structures/Decoration/floordecor.yml`](../../../Resources/Prototypes/_Nuclear14/Entities/Structures/Decoration/floordecor.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Mobs/base.yml`](../../../Resources/Prototypes/Entities/Mobs/base.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml)
  - energy sidearms fire beside a shield, as ballistic ones do
  - was 2; part of the laser sustain buff
  - faster fire and a shot back every 4 s after 2 s idle
  - a little faster fire and a shot back every 6 s after 2 s idle
  - a shot back every 4 s after 2 s idle
  - own pulse rifle shot
  - was 1.5; part of the laser sustain buff
  - a shot back every 5 s after 2 s idle
  - a one-handed SMG fires beside a shield
  - Was 30, makes the delay the same as baseline energy weapons.
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/Bow/bow.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Bow/bow.yml): sold on Central; sells for less than its wood and cloth cost
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/flare_gun.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/flare_gun.yml): a one-handed sidearm fires beside a shield
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/Pistols/pistols.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Pistols/pistols.yml): a pistol fires beside a shield, whatever its base
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/projectiles.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/projectiles.yml)
  - the long end trailed behind the bullet, into whoever stood behind the shooter
  - untagged targets sound like metal
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/SMGs/smgs.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/SMGs/smgs.yml): no SMG needs both hands, so all of them fire beside a shield
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/Snipers/snipers.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Snipers/snipers.yml): a pistol fires beside a shield, whatever its base
- [`Resources/Prototypes/Entities/Objects/Weapons/Guns/Turrets/turrets_ballistic.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Guns/Turrets/turrets_ballistic.yml)
  - parented to BaseWeaponTurret so its 50 rounds of 9mm are its one ammo provider.
  - description copied from BaseWeaponBallisticTurret
  - ammo container copied from BaseWeaponBallisticTurret.
  - gun tuning copied from BaseWeaponBallisticTurret (the angles are Mono's).
- [`Resources/Prototypes/Entities/Structures/barricades.yml`](../../../Resources/Prototypes/Entities/Structures/barricades.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Doors/MaterialDoors/material_doors.yml`](../../../Resources/Prototypes/Entities/Structures/Doors/MaterialDoors/material_doors.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Doors/Windoors/base_structurewindoors.yml`](../../../Resources/Prototypes/Entities/Structures/Doors/Windoors/base_structurewindoors.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Furniture/chairs.yml`](../../../Resources/Prototypes/Entities/Structures/Furniture/chairs.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Furniture/Tables/tables.yml`](../../../Resources/Prototypes/Entities/Structures/Furniture/Tables/tables.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Machines/Computers/base_structurecomputers.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/Computers/base_structurecomputers.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Power/chargers.yml`](../../../Resources/Prototypes/Entities/Structures/Power/chargers.yml): Allow Taro cells in cell rechargers.
- [`Resources/Prototypes/Entities/Structures/Walls/asteroid.yml`](../../../Resources/Prototypes/Entities/Structures/Walls/asteroid.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Walls/walls.yml`](../../../Resources/Prototypes/Entities/Structures/Walls/walls.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Windows/plastitanium.yml`](../../../Resources/Prototypes/Entities/Structures/Windows/plastitanium.yml): material bullet impacts
- [`Resources/Prototypes/Entities/Structures/Windows/window.yml`](../../../Resources/Prototypes/Entities/Structures/Windows/window.yml): material bullet impacts
- [`Resources/Prototypes/Research/arsenal.yml`](../../../Resources/Prototypes/Research/arsenal.yml): Make energy gun craftable
- [`Resources/Prototypes/SoundCollections/gun_impacts.yml`](../../../Resources/Prototypes/SoundCollections/gun_impacts.yml): Skyrat metal impacts
- [`Resources/Textures/_Goobstation/Objects/Weapons/Guns/Projectiles/selectable_ammo.rsi/`](../../../Resources/Textures/_Goobstation/Objects/Weapons/Guns/Projectiles/selectable_ammo.rsi/): Greyscale Lawbringer selector icons for projectile-specific tints.

<!-- WOLFGATE-GENERATED END -->
