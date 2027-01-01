# MeleeCombat

Stamina-driven melee for every species, with no dice. Every option costs stamina, and running out leaves a fighter
unable to guard, swing or dodge. Nothing is rolled: the same inputs at the same moment always end the same way, and
the attacker's client predicts the result.

Cyborgs have no stamina and no guard, parry or dodge, but their swings aren't free: `WGMeleeCellPowered` (on
`BaseBorgChassis`) makes each swing cost what it would cost a fighter's stamina, light chains included, converted to
cell charge at `chargePerStamina` (1 J a point). A swing the cell can't pay is refused with a popup. The server pays
and checks the cell (`WGMeleeCellSystem`); a client lets the swing through, as it doesn't know the charge. NPCs swing
for free, as fighters' light swings do, and breaking walls and rocks costs nothing.

Keys are in the human context (options, "Melee combat"), in combat mode only:

| Key | Default | What it does |
|---|---|---|
| Guard | Space (hold) | Works lying down or getting up too, so a floored fighter can turn blows aside and finish standing (it can't swing or dodge there). A frontal cone (120°, measured from `ConeSetback` behind the body) turns blows into stamina loss and slows you. Raising it costs `GuardRaiseCost`, which a parry or deflection refunds. Holding it drains stamina. A held guard pays `LightGuardShare` (70%) of what a fighter's light blow cost to swing, chain surcharge aside, so holding guard outlasts mashing and a parry wins outright; a heavy blow, or one from a body that pays nothing to swing, costs `GuardStaminaRatio` per point of damage, `HeavyGuardDrain` (1.5×) more for a heavy. If the stamina runs out, the guard breaks and you're exposed. |
| (tap Guard) | | Raising guard opens a quarter-second parry window, once a second, if `ParryMinStamina` is left; a tap before it's ready clicks for you alone. A parried light blow leaves the attacker exposed, locked out of attacking and dodging, slowed and winded, refunds the raise plus `ParryStaminaRefund`, and grants a riposte. A heavy blow in the window is deflected instead: half the guard cost, the raise refunded, a riposte, and the attacker staggers; a deflection always holds, its cost going through `Wind`. Both parry and deflect open a brief (`ParryAutoDefendTime`) all-around auto-defend window against other attackers in 1vX fights. A mode with `deflectable: false` (Sunder) isn't deflected: a fresh guard pays the held price and can break. Only a clash stops the whole cleave (`SwingStopped`). |
| Heavy | right click | Winds up a telegraphed heavy blow (red wedge, drawn in full at the weapon's mode-adjusted `Angle` and `Range` with a bright edge sweeping out as the countdown) that lands on its own when the windup ends, stepping forward slightly (`HeavyLungeDistance`) when grounded, for 1.75× damage and `HeavyArmorPenetration` extra. On a wound host the struck part's share is all the damage the body takes, so `HeavyPartDamageMultiplier` defaults to 1 here instead of Shitmed's 0.5, which made a heavy weaker than a light. The stamina is paid up front and turning is slowed (`WindupTurnSpeed`). A blow that lands before `WindupCommitShare` breaks it; past that the heavy is committed (darker red, pulsing rim, and a metal scrape heard nearby, played once per windup by the server): it only hurts, can no longer be feinted or dodge-cancelled, and the body turns at `WindupCommitTurnSpeed`. A heavy blow on it clashes once it has run `ClashReadyTime`, committed or not. A mark in the mode's colour and pattern (Slash strokes, Stab chevrons, Strike rings, Sunder teeth) shows the attack mode. The blow goes along the facing, not to the cursor. A windup ends as soon as its weapon leaves the hand. |
| (Guard during a windup) | | Feint: breaks off the windup any time before `WindupCommitShare`, on a cooldown; catching someone refunds `FeintCatchRefund`. Anyone within the weapon's reach plus `FeintReach` who raised guard or dodged against it (still active or ended within `FeintGuardMemory`) loses their parry or evade window, can't attack or dodge for `FeintCatchLock` and is vulnerable (no parry, double guard cost). |
| Dodge | Mouse button 4, or C (combat mode), while moving | Dashes the way you move (or slips in place when weightless); on cooldown it clicks for you alone. Blows miss you for a moment, and the first one slipped refunds a little stamina. Each dodge in a chain costs more. An attack-locked body, or one whose own windup is committed, can't dodge. |
| Attack mode | U | Cycles the held weapon's mode: Slash, Stab, Strike or Sunder, depending on its damage. A panel beside the targeting doll shows it in combat mode (click to cycle), and examining a weapon names it. It can't change during a windup, so a heavy's band, windup and blow all match. |

- **Exposed** (cracked orange shield icon over the head): you take 25% more melee damage, can't guard, and move
  slower. **Vulnerable** (purple down arrow) and **riposte ready** (gold sword) show too; riposte displays alongside
  openings rather than being hidden behind them. A riposte's bonus replaces the exposed bonus instead of stacking with
  it, and a heavy blow doesn't take it. A parry or deflection leaves `ParryRecovery` before the next.
- **Clash**: a heavy blow into a heavy windup facing it clashes once that windup has run `ClashReadyTime` (0.2 s) or
  is committed, so a heavy started on seeing another's wedge meets it; one started at the last instant is broken. Clash power is
  heavy damage × mode × wielding × remaining stamina, with both sides counted as heavy blows. If one side is 25% stronger, the weaker weapon drops from its
  hand at its feet. Otherwise both sides reel.
- **Modes** convert damage (Stab turns most Slash to Piercing) and change armour penetration, reach/arc (`Slash` wider
  arc, `Stab` longer reach and narrower arc; a large body's reach also grows up to 20%, see CharacterSize), windup, stamina, guard drain and clash power. They also lower Wolfmed's
  thresholds for their wounds: Slash for arteries and tendons, Stab for deep bleeds, Strike for concussions and
  dislocations. Slash hits a little harder, and Sunder (`heavyOnly: true`) leaves light swings untouched while making
  heavy blows weak against flesh but strong against armour and guards, and undeflectable. A mode with `minItemSize`
  (Sunder) is left out of a weapon's auto modes when it's smaller and not wieldable. One with `bareHanded` (an Oni's
  schools, `RaceOni`) takes two empty hands and winds up on the heavy key, where bare hands otherwise shove.
  `WGMeleeLandedEvent` tells a body that a blow got past its defences.
- A light blow that lands, on a body or anything else, costs nothing and leaves the chain alone (`Land` sets
  `LightLanded`). One that misses, or that an evasion, guard or parry stops, costs `LightStaminaCost` plus
  `LightDamageStamina` per point of its damage, so heavier weapons tire their swinger, and the guard they hit, more.
  Mashing costs extra: a paid light swing made within its weapon's swing interval plus `LightChainGrace` of the last
  adds `LightChainCost` for each swing already in the chain (`LightChain`), and a pause resets it. Whether a blow
  lands is only known once it's swung, so a light swing still needs the stamina for a miss, except one aimed at
  something that isn't a body (no `MobStateComponent`: a wall, rock or door), so mining tools and concussive
  gauntlets work as long as you hold them. Awake NPCs (`ActiveNPC`, no player) swing light blows for free: they can't
  pace their stamina, and a cost only stalled their swings until they landed facing away. A guard they hit pays its usual
  share of their light blow (`LightGuardShare`, chain surcharge aside), and a stamina-critical NPC still can't swing.
  An NPC's facing follows its steering, which backs it off after each swing, so its light blow lands only inside its
  front `NpcSwingArc` (90°): one looking elsewhere is turned to its target and swings on a later tick, once the turn
  holds. Bodies with `NoRotateOnMove` are left as they are. Unarmed bodies, and bodies holding a gun (`GunComponent`), guard at double
  cost; a gun opens no parry window, so it can't parry or deflect. Landing a melee blow on a gunner kicks their aim, and
  one that deals `GunFlinchMinDamage` (3) or more after armour briefly staggers their shooting (`GunLightFlinchTime` /
  `GunHeavyFlinchTime`, halved for one-handed sidearms),
  and an attack-locked body cannot shoot either. While an active combat-mode melee fighter is crowding a two-handed
  long gun (`WieldableComponent`) within `GunCqcRange`, the rifle suffers extra spread (`GunCqcSpread`) and slower
  fire (`GunCqcFireDelayMultiplier`); one-handed sidearms are unaffected.
- Stamina the fight takes out of a body (parried, interrupted, deflected, clashed, staggered, holding guard)
  goes through `Wind`, which stops just short of the crit threshold. So does a landed blunt blow's stamina
  (`BluntStamina`, hooked into `SharedMeleeWeaponSystem`) on a fighter in combat mode, unless it's exposed: clubbing
  wears a fighter down, and only a broken guard, a parried swing or someone not fighting back goes down to it.
- **Batons are clubs**: stun batons, the cyborg baton, the stun prod and the futuristic baton lose their
  `StaminaDamageOnHit` (marked in their prototypes), so a two-hit stun no longer skips the fight. They keep their
  high `bluntStaminaDamageFactor` (2): their landed blows wear a fighter down fastest, and a blocked one costs only
  the usual guard. The truncheon's is halved to 0.75 (15 stamina a hit): its Blunt 20 heavy already concusses, so it
  sits between the light clubs and the heavy ones instead of chaining into a knockdown. A lit baton hits for
  Blunt 7 and Shock 5, which a guard pays for like any blow; off, it is the plain Blunt 7 club. A thrown baton keeps
  its stun (`StaminaDamageOnCollide`), and the Ashfall abductors' `WGCrewAbductorBaton` keeps its melee stun so they
  can still take people alive.
- **Breath**: stamina's own recovery waits 3 s after any loss, so a fighter in combat mode that spends none on a
  move for `BreathDelay` recovers `BreathRegen` per second on top (server-side, on the hold-drain tick). Guarding
  and winding up count as spending; `LastExertion` records the last move.
- **Winded**: Goob took stamina's own slowdown out, so a combatant past `WindedFrom` of the bar slows linearly to
  `WindedSpeed` (0.7) at the edge of collapse, in or out of combat mode and from any stamina loss, stun weapons
  included. Both sides read the networked stamina in 5% steps (`WindedStep`) and refresh speed only when it crosses one.
- NPC humanoids read telegraphs: one with the windup in its front half turns and guards 0.2 to 0.4 s in (fixed per NPC and windup, so a feint can't be timed to the tick), until
  it has passed. One that takes three light blows within three seconds from its front half turns and guards for a
  moment. NPCs never parry, and an NPC doesn't swing while its reflex guard (`NpcGuardUntil`) is up.

Entry points:

- `WGMeleeCombatSystem` (shared): its partials cover guard and defense, and windups, feints, dodges and modes.
  It's called from marked hooks in `SharedMeleeWeaponSystem`: `CanSwing` before a swing spends its cooldown, `OnSwing`
  after it, and `TryDefend` for each body a blow is about to hit. Only a heavy blow from a player's key needs the windup;
  heavy blows made by code (multihit follow-ups, scripts) swing at once. A multihit follow-up within `FollowUpWindow`
  of a released heavy (a second mantis blade) lands as a heavy too.
- `WGMeleeModeHudSystem` (client): the attack mode panel, placed left of the targeting doll in the popup layer. A
  click sends `WGCycleMeleeModeEvent`, predicted like the key.
- `WGMeleeWindupInputSystem` (client): sends the windup instead of an instant heavy blow, swings along the body's
  facing when the windup ends, and owns `WGMeleeOverlay`. The windup caps `MouseRotatorComponent.RotationSpeed` at
  `WindupTurnSpeed`, then `WindupCommitTurnSpeed` past the commit point, and `CanSwing` refuses a released heavy aimed off the facing.
- `WGMeleeOverlay` (client) draws the telegraphs through the `WGMeleeTelegraph` shader, which snaps every shape to
  the sprite pixel grid, and the impact effects as pixel blocks. Telegraphs, guard rims and afterimages draw in the
  entity pass at `FloorObjects` depth, so catwalks and other floor-tile sprites don't cover them. The shared system raises a `WGMeleeEffectEvent` at
  each guard, parry, deflection, clash, broken guard, dodge and released heavy: predicted for the fighter who caused
  it and sent by the server to everyone else, like the swing itself. `WGMeleeEffectsSystem` (client) collects them.
- `WGMeleeStatusIconSystem` (client): exposed, vulnerable and riposte icons over the head (`wgMeleeIcon`).
- `WGMeleeNpcGuardSystem` (server): the NPC reaction. It raises `WGNpcGuardAttemptEvent` on the NPC first, and a
  system that cancels it answers the blow itself (Numob's `MobMeleeReact`).

Every number is a `WGMeleeStat` in the `wgMeleeTuning` prototype `WGMeleeDefault`. Each one is read through
`WGMeleeStatEvent`, which is raised on the weapon and then the body. A trait, augment, skill or piece of gear changes
a number by subscribing to that event; nothing reads a tuning value directly. Per-item numbers need no code:
`WGMeleeStatModifiers` multiplies and adds to stats when its item is the weapon (a greatsword's longer windup), or,
with `offhand: true`, whenever it's held (a buckler's wider guard). On a body it changes every number read for that
body: oni breathe at half `BreathRegen`, deal 1.1× melee damage and carry a 125-point stamina
pool that decays at 5.5 a second instead of 5, so with half breath they recover 8 a second in a fight
(a human 10). A weapon can pin its own modes with
`WGMeleeModes`. Otherwise it gets the tuning's `autoModes` for its main damage type.

Glowing weapons: `WGMeleeTintFromGags` on a weapon with a `WGGags` colour draws its light-strike target marks, its
ghost frames (tinted 80% toward the colour instead of 35%), the heavy windup's mode mark and the released sweep in that
colour instead of the mode's, through `WGMeleeCombatSystem.DisplayColor`; the windup wedge, the guard and parry rims,
the sparks and the status icons keep theirs, and the modes still read by their shapes. `WGMeleeEcho` gives a weapon a
crescent that replays a slash a beat behind it: `WGMeleeEffectsSystem` queues one for each light strike, riposte and
(with `heavy`) released heavy in a mode that is not Stab or Strike, `delay` after the strike, and
`WGMeleeImpactOverlay` draws its frames around the swinger for `duration`, turned from north to the swing's heading,
mirrored for a weapon that swings left (`MeleeWeaponComponent.SwingLeft`, as the stock arc is) and tinted with the
weapon's first `WGGags` colour. The Moyo's laminar cartel blade uses both.

Shields: guarding with a switched-on hand shield in hand raises it (`HeldShield`). Upstream's block action, which
rooted its user and covered every side, is no longer granted for hand shields. A raised shield widens the guard cone
by `ShieldGuardArc` and multiplies its cost by `ShieldGuardCost`, both read with the shield as the weapon, so one
shield can be better at it than another. It also meets shots that come in through that cone (`ShieldCovers`, judged
back along a moving shot or toward whoever dealt the hit): the shield takes its `activeBlockFraction` of them, and a
held reflector that is a shield (the energy and mirror shields) turns shots only then. The guard pays for each shot the
shield takes or turns as for a heavy blow (`TryShieldTake`, damage × `GuardStaminaRatio`, cheapened by the shield),
and gives way when it can't, letting that shot through. Hooks: `BlockingSystem.Guard.cs` and `ReflectSystem.Guard.cs`
with marked edits in `BlockingSystem`, `BlockingSystem.User` and `ReflectSystem`.

A lowered hand shield soaks and turns nothing: upstream's passive block sent half of every hit from any side into the
shield, a second health bar that made a shield in the off hand mandatory, and the energy shield reflected 90% of
lasers while simply switched on. Worn blocking items keep their passive block, and so does a hand shield with
`WGPassiveBlock` (the heavy ballistic shield, which halves its bearer's speed for it). Reflectors that aren't shields,
such as energy swords and reflective vests, work as before.

The Zaslon augment's hand shield (`WGHandShieldSystem`, Augments) is raised by its own action and pays shots from its
charge, but each melee blow it soaks also goes through `TryShieldTake`, at the same price as a held shield's guard. A
guard raised beside it pays its own costs from stamina instead of the augment's charge.

Shoves: a shove takes `PushProbability` × the crit threshold of stamina straight, so a fighter whose guard had drained
them could be shoved into a knockdown. A shove into the front of a raised guard (`TryGuardShove`, from a marked hook in
`StaminaSystem.OnDisarmed`) goes through `Wind` instead and sounds as a guarded blow; it can still knock the weapon
from a hand. From behind, or into an exposed fighter, it lands in full.

Upstream's goob heavy-attack stamina line is commented out, since the windup pays for the blow. That line also gave
back stamina on a heavy blow that hit nothing.

`WGMeleeCombatTest` covers per-item modifiers, parry window edges and rewards, guard break, the exposed bonus,
interrupted windups, the windup's aim lock and feint cutoff, mode conversion and size gating, wound bias, feints,
dodges (none when weightless, attack-locked or past the feint cutoff), deflections (with a riposte, and holding when short of stamina), a deflection
stopping the whole cleave, Sunder through a fresh guard, gun guards, clashes (a late answer broken, a timely one clashing), the stamina floor, breath,
the cone setback, a windup ending when its weapon is dropped, the commit cue, and the NPC light-blow guard, during
which the NPC doesn't swing.

## Credits

The design takes its cues from Azure Peak's combat (guard, parry, feint, dodge and intents), rewritten from
scratch for SS14. No code was ported.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/MeleeCombat/WGMeleeCellSystem.cs`](WGMeleeCellSystem.cs)
- [`Content.Server/_WG/MeleeCombat/WGMeleeNpcGuardSystem.cs`](WGMeleeNpcGuardSystem.cs)

### Shared

- [`Content.Shared/_WG/MeleeCombat/BlockingSystem.Guard.cs`](../../../Content.Shared/_WG/MeleeCombat/BlockingSystem.Guard.cs)
- [`Content.Shared/_WG/MeleeCombat/ReflectSystem.Guard.cs`](../../../Content.Shared/_WG/MeleeCombat/ReflectSystem.Guard.cs)
- [`Content.Shared/_WG/MeleeCombat/StaminaSystem.Guard.cs`](../../../Content.Shared/_WG/MeleeCombat/StaminaSystem.Guard.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCellPoweredComponent.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCellPoweredComponent.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCombatantComponent.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCombatantComponent.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Cell.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Cell.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Defense.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Defense.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Effects.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Effects.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Glow.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Glow.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Moves.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Moves.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Shields.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeCombatSystem.Shields.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeEvents.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeEvents.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeGlowComponents.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeGlowComponents.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeIconPrototype.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeIconPrototype.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleePrototypes.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleePrototypes.cs)
- [`Content.Shared/_WG/MeleeCombat/WGMeleeStatModifiersComponent.cs`](../../../Content.Shared/_WG/MeleeCombat/WGMeleeStatModifiersComponent.cs)
- [`Content.Shared/_WG/MeleeCombat/WGPassiveBlockComponent.cs`](../../../Content.Shared/_WG/MeleeCombat/WGPassiveBlockComponent.cs)

### Client

- [`Content.Client/_WG/MeleeCombat/WGMeleeEffectsSystem.cs`](../../../Content.Client/_WG/MeleeCombat/WGMeleeEffectsSystem.cs)
- [`Content.Client/_WG/MeleeCombat/WGMeleeImpactOverlay.cs`](../../../Content.Client/_WG/MeleeCombat/WGMeleeImpactOverlay.cs)
- [`Content.Client/_WG/MeleeCombat/WGMeleeModeHud.cs`](../../../Content.Client/_WG/MeleeCombat/WGMeleeModeHud.cs)
- [`Content.Client/_WG/MeleeCombat/WGMeleeModeHudSystem.cs`](../../../Content.Client/_WG/MeleeCombat/WGMeleeModeHudSystem.cs)
- [`Content.Client/_WG/MeleeCombat/WGMeleeOverlay.cs`](../../../Content.Client/_WG/MeleeCombat/WGMeleeOverlay.cs)
- [`Content.Client/_WG/MeleeCombat/WGMeleeStatusIconSystem.cs`](../../../Content.Client/_WG/MeleeCombat/WGMeleeStatusIconSystem.cs)
- [`Content.Client/_WG/MeleeCombat/WGMeleeTelegraphShaders.cs`](../../../Content.Client/_WG/MeleeCombat/WGMeleeTelegraphShaders.cs)
- [`Content.Client/_WG/MeleeCombat/WGMeleeWindupInputSystem.cs`](../../../Content.Client/_WG/MeleeCombat/WGMeleeWindupInputSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/MeleeCombat/WGMeleeCellTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MeleeCombat/WGMeleeCellTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MeleeCombat/WGMeleeCombatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MeleeCombat/WGMeleeCombatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MeleeCombat/WGMeleeModeHudTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MeleeCombat/WGMeleeModeHudTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/MeleeCombat/guidebook.yml`](../../../Resources/Prototypes/_WG/MeleeCombat/guidebook.yml)
- [`Resources/Prototypes/_WG/MeleeCombat/modes.yml`](../../../Resources/Prototypes/_WG/MeleeCombat/modes.yml)
- [`Resources/Prototypes/_WG/MeleeCombat/shaders.yml`](../../../Resources/Prototypes/_WG/MeleeCombat/shaders.yml)
- [`Resources/Prototypes/_WG/MeleeCombat/status_icons.yml`](../../../Resources/Prototypes/_WG/MeleeCombat/status_icons.yml)
- [`Resources/Prototypes/_WG/MeleeCombat/tuning.yml`](../../../Resources/Prototypes/_WG/MeleeCombat/tuning.yml)

### Localization

- [`Resources/Locale/en-US/_WG/MeleeCombat/melee-combat.ftl`](../../../Resources/Locale/en-US/_WG/MeleeCombat/melee-combat.ftl)

### Textures

- [`Resources/Textures/_WG/MeleeCombat/Shaders/telegraph.swsl`](../../../Resources/Textures/_WG/MeleeCombat/Shaders/telegraph.swsl)
- [`Resources/Textures/_WG/MeleeCombat/status_icons.rsi/`](../../../Resources/Textures/_WG/MeleeCombat/status_icons.rsi/)

### Guidebook

- [`Resources/ServerInfo/_WG/MeleeCombat/Guidebook/MeleeCombat.md`](../../../Resources/ServerInfo/_WG/MeleeCombat/Guidebook/MeleeCombat.md)

## Non-modular edits

- [`Content.Client/Input/ContentContexts.cs`](../../../Content.Client/Input/ContentContexts.cs): guard, dodge and attack mode keys
- [`Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs`](../../../Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs): guard, dodge and attack mode keys
- [`Content.Client/Weapons/Melee/MeleeWeaponSystem.cs`](../../../Content.Client/Weapons/Melee/MeleeWeaponSystem.cs)
  - a fighter's heavy blow winds up first
  - attack modes adjust reach and heavy arc
  - a fighter winds a heavy blow up first; it lands when the windup ends
  - attack modes adjust reach
  - attack modes adjust heavy arc
- [`Content.Shared/Blocking/BlockingSystem.cs`](../../../Content.Shared/Blocking/BlockingSystem.cs)
  - stowing a shield in a bag drops nothing
  - a hand shield worn on the back covers nothing
  - a worn hand shield covered nothing
  - a hand shield covers its holder only while it is held
  - a hand shield is raised by the melee guard, not its own action
  - shield != uid above, as the one put away can still count as held here
  - a hand shield blocks only raised in a guard, so it shows those numbers
- [`Content.Shared/Blocking/BlockingSystem.User.cs`](../../../Content.Shared/Blocking/BlockingSystem.User.cs)
  - a hand shield is raised by the melee guard and covers its front; lowered, it soaks nothing
  - was blocking.IsBlocking
  - a shield held up in its holder's guard takes its raised modifier
- [`Content.Shared/Damage/Systems/StaminaSystem.cs`](../../../Content.Shared/Damage/Systems/StaminaSystem.cs)
  - a shove into a raised guard only winds its target, so it can't floor a guarding fighter
  - every change of stamina comes through here, and a tired fighter slows on the next tick
- [`Content.Shared/Damage/Systems/StaminaSystem.Modifier.cs`](../../../Content.Shared/Damage/Systems/StaminaSystem.Modifier.cs): how tired a fighter is goes by the threshold too
- [`Content.Shared/Weapons/Melee/MeleeWeaponComponent.cs`](../../../Content.Shared/Weapons/Melee/MeleeWeaponComponent.cs): a heavy lands whole; on a wound host the part's share is all the damage, and HeavyDamageMultiplier sets the bonus
- [`Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs`](../../../Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs)
  - guard, parry and windups decide each swing
  - a player's heavy blow needs a finished windup and a light one the stamina to swing
  - combatant light strikes draw their own pixel-art slash and weapon smear
  - attack modes adjust weapon reach and heavy arc
  - a swing costs stamina and drops the guard
  - attack modes adjust reach
  - an evasion, guard or parry stops the blow before it hits
  - only a hit that hurts holds a gunner's fire
  - blunt only winds a fighter on guard; an open one goes down
  - the client names the targets, and each is hit once a swing
  - attack modes adjust heavy arc
  - an evasion, guard or deflection stops the blow on that body; a clash stops the whole swing
  - as for a light hit
  - a heavy blow's stamina is paid on its windup; this also refunded it on a whiff
- [`Content.Shared/Weapons/Reflect/ReflectSystem.cs`](../../../Content.Shared/Weapons/Reflect/ReflectSystem.cs)
  - a hand shield turns shots only raised in a guard facing them
  - the guard pays for a shot its shield turned
- [`Resources/keybinds.yml`](../../../Resources/keybinds.yml): guard, dodge and attack mode keys, on keys free in the human context
- [`Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/silicon_base.yml`](../../../Resources/Prototypes/_EinsteinEngines/Entities/Mobs/Player/silicon_base.yml): IPCs fight with guard, parry, dodge and windups like other species
- [`Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Melee/mantis_blade.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Melee/mantis_blade.yml): a slight edge on light hits, so a pair with its follow-ups can't take a limb in two clicks
- [`Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Melee/stasisbaton.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Objects/Weapons/Melee/stasisbaton.yml): batons are clubs in melee
- [`Resources/Prototypes/_Mono/Entities/Objects/Shields/shields.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Shields/shields.yml)
  - was Ginormous
  - walking cover still blocks lowered, paid for by halving its bearer's speed
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Melee/sword.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Melee/sword.yml)
  - the wield bonus's Shock moves to Heat, so a wielded heavy stays under the internal burn's 15
  - Shock stays under the internal burn's 15 through every melee multiplier, so a hit can't spasm-stun
- [`Resources/Prototypes/Entities/Mobs/Cyborgs/base_borg_chassis.yml`](../../../Resources/Prototypes/Entities/Mobs/Cyborgs/base_borg_chassis.yml): melee swings cost cell charge in place of stamina
- [`Resources/Prototypes/Entities/Mobs/Species/base.yml`](../../../Resources/Prototypes/Entities/Mobs/Species/base.yml): species fight with guard, parry, dodge and windups
- [`Resources/Prototypes/Entities/Objects/Shields/shields.yml`](../../../Resources/Prototypes/Entities/Objects/Shields/shields.yml)
  - was Ginormous
  - a shield is worn where a rifle would be, and covers nothing there
- [`Resources/Prototypes/Entities/Objects/Weapons/Melee/stunprod.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/Melee/stunprod.yml): batons are clubs in melee; only a thrown prod still stuns
- [`Resources/Prototypes/Entities/Objects/Weapons/security.yml`](../../../Resources/Prototypes/Entities/Objects/Weapons/security.yml)
  - a lit baton hits as a shock club instead of for nothing
  - batons are clubs in melee; only a thrown baton still stuns
  - half the winding, so its concussive heavy can't chain into a stamina knockdown
- [`Resources/Prototypes/Nyanotrasen/Entities/Mobs/Species/oni.yml`](../../../Resources/Prototypes/Nyanotrasen/Entities/Mobs/Species/oni.yml)
  - was 15; oni have half the melee damage bonus they once traded guns for
  - oni hit 10% harder in melee, down from 20%, and hold out longer
  - a deeper stamina pool; with half breath it recovers 8 a second in a fight

<!-- WOLFGATE-GENERATED END -->
