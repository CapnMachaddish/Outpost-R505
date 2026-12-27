# RaceChitinid

What Chitinids can do that other races can't. Each part is a component on `MobChitinid`. What they can't do at the moment
tells them why (`WGChitinidBodySystem`).

## Take the glow

A right-click verb on any body moves radiation damage from that body into the Chitinid, up to 15 points in a 10 second hold
with an empty hand. The Chitinid's own body then clears it and packs it into a stone (`ChitinidSystem`).

- Someone awake is asked first (`PlayerAsk`). Someone out cold isn't, but if they wake up during the hold it comes to nothing.
- What the patient loses is what the Chitinid gains, past its shell. Anything that doesn't arrive goes back (`Draw`).
- `Room` is the space left before a cough, less the radiation already in the body. On top of that it takes 30 points in five
  minutes at most, whoever they come from, so medicine for the Chitinid doesn't turn it into a pipe.
- Doses are fractions, so any room at all counts as room. Only a patient needs at least one point.
- Machines and the dead are refused, and a Chitinid with a synthetic body can't do it (`WGBiotypeSynthetic`).
- The stone sells for nothing and crumbles after ten minutes, so a Chitinid never has more than two or three about. It gives off
  0.15 a second to whoever carries it, and no longer deals radiation when someone is hit with it.

## Moult

An action, 20 seconds of keeping still. It needs a minute without being hurt, food in the stomach (it costs 75) and room to
climb out, and works once every 45 minutes.

- It mends up to 25 points of `BluntWound` and `SlashWound`, the worst first, with the damage they stand for (`Mend`). Wounds
  that still bleed or are only held shut by a tourniquet, fractures, burns, organs and every other kind of wound are left.
- For ten minutes `WGSoftShell` is on the body. It undoes the shell's share in `DamageModifyEvent` and adds 15%, and
  `InjectorSystem` lets a needle in while it is there. The damage modifier set and `BlockInjection` are never touched, so a
  trait, a clone, a polymorph or a save can't leave them wrong.
- The empty shell (`WGEmptyChitinidShell`) is a thing with a sprite in the Chitinid's skin colour, darker and without eyes. It
  has no mob, mind, faction, inventory or humanoid component, so nothing takes it for a person. It breaks when anyone touches,
  hits or walks into it, except that the one who left it can walk off, and crumbles after 45 minutes.
- Shots fly on through the shell. Its fixture is a sensor, which rays and line of fire checks don't see. Physics reports slow rounds
  and `WGShipShieldHitscanTraceEvent` beams, and those break it. A fast round can pass without breaking it.
- A full heal (`RejuvenateEvent`) ends the soft time and the wait.
- The colour is the skin's. Markings and clothes aren't on it.

## Shell knock

An action that asks for up to five words of Chittin and raps them out, with ten seconds between knocks. The race speaks
Chittin.

- It carries ten tiles on the same grid, walls or not, and needs air at both ends (`FarCall`'s reach, with no wall loss).
- Those who understand Chittin, with a translator too, read the words. Everyone else reads that there is knocking and from which
  side. The sound is placed by side alone. Those who can see the knocker see them do it, unless they are cloaked.
- The words go through `ChatSystem.WgKnockedWords`: mutes, rate limits, style tags and the filters of any typed line. They are
  logged as chat. No `EntitySpokeEvent` is raised, so radios, microphones, recorders and telephones miss them.
- Each player's own chat filters apply as the line arrives. Since it names nobody, it has no speech bubble, and erasing a
  player's messages doesn't remove it.

## Dig in

An action, 30 seconds of keeping still with an empty hand on soft planet ground, that leaves a burrow (`WGBurrow`).

- What counts as ground is `WGSoftGroundSystem` (`RaceVulpkanin`): dry natural soil, sand or snow of a world that lasts the
  round, under no hull and with nothing solid on it. Ships, stations, floors and expeditions are refused.
- Each player has one. A new one makes the old one fall in.
- The digger climbs in with an empty hand. Anyone else asks the digger once (`PlayerAsk`), who has to be in it or within five
  tiles, and one of them fits in. Climbing in and out takes two seconds each.
- Inside, `WGInBurrow` gives them the outside air at 20 to 30 °C (`Ventilate`). They reach only each other and what they carry:
  no shots, throws or pulls. Actions aimed at a spot don't work, and those without a target go by two lists on `WGBurrow`. What they drop stays in the burrow, and ends up on top of it once nobody is inside.
- A shovel opens it in five seconds, and a single blow of 10 damage or more from outside at once. A close look tells whether someone is in it. A
  blast reaches those inside.
- It falls in after 20 minutes empty. However it ends, deletion and a landing ship included, `Release` puts everyone on the burrow's
  own tile. Under a hull or something built it is the first open ground reached from there (`WayOut`), never inside a hull.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceChitinid/DigIn/WGBurrowComponents.cs`](DigIn/WGBurrowComponents.cs)
- [`Content.Server/_WG/RaceChitinid/DigIn/WGBurrowSystem.Actions.cs`](DigIn/WGBurrowSystem.Actions.cs)
- [`Content.Server/_WG/RaceChitinid/DigIn/WGBurrowSystem.cs`](DigIn/WGBurrowSystem.cs)
- [`Content.Server/_WG/RaceChitinid/DigIn/WGBurrowSystem.Opening.cs`](DigIn/WGBurrowSystem.Opening.cs)
- [`Content.Server/_WG/RaceChitinid/DigIn/WGBurrowSystem.Visitors.cs`](DigIn/WGBurrowSystem.Visitors.cs)
- [`Content.Server/_WG/RaceChitinid/Moult/WGEmptyShellSystem.cs`](Moult/WGEmptyShellSystem.cs)
- [`Content.Server/_WG/RaceChitinid/Moult/WGMoultComponent.cs`](Moult/WGMoultComponent.cs)
- [`Content.Server/_WG/RaceChitinid/Moult/WGMoultSystem.cs`](Moult/WGMoultSystem.cs)
- [`Content.Server/_WG/RaceChitinid/Moult/WGSoftShellComponent.cs`](Moult/WGSoftShellComponent.cs)
- [`Content.Server/_WG/RaceChitinid/Moult/WGSoftShellSystem.cs`](Moult/WGSoftShellSystem.cs)
- [`Content.Server/_WG/RaceChitinid/ShellKnock/ChatSystem.ShellKnock.cs`](ShellKnock/ChatSystem.ShellKnock.cs)
- [`Content.Server/_WG/RaceChitinid/ShellKnock/WGShellKnockComponent.cs`](ShellKnock/WGShellKnockComponent.cs)
- [`Content.Server/_WG/RaceChitinid/ShellKnock/WGShellKnockSystem.cs`](ShellKnock/WGShellKnockSystem.cs)
- [`Content.Server/_WG/RaceChitinid/TakeTheGlow/WGTakeGlowComponent.cs`](TakeTheGlow/WGTakeGlowComponent.cs)
- [`Content.Server/_WG/RaceChitinid/TakeTheGlow/WGTakeGlowSystem.cs`](TakeTheGlow/WGTakeGlowSystem.cs)
- [`Content.Server/_WG/RaceChitinid/WGChitinidBodySystem.cs`](WGChitinidBodySystem.cs)

### Shared

- [`Content.Shared/_WG/RaceChitinid/WGBurrowEvents.cs`](../../../Content.Shared/_WG/RaceChitinid/WGBurrowEvents.cs)
- [`Content.Shared/_WG/RaceChitinid/WGEmptyShellComponent.cs`](../../../Content.Shared/_WG/RaceChitinid/WGEmptyShellComponent.cs)
- [`Content.Shared/_WG/RaceChitinid/WGMoultEvents.cs`](../../../Content.Shared/_WG/RaceChitinid/WGMoultEvents.cs)
- [`Content.Shared/_WG/RaceChitinid/WGShellKnockActionEvent.cs`](../../../Content.Shared/_WG/RaceChitinid/WGShellKnockActionEvent.cs)
- [`Content.Shared/_WG/RaceChitinid/WGTakeGlowDoAfterEvent.cs`](../../../Content.Shared/_WG/RaceChitinid/WGTakeGlowDoAfterEvent.cs)

### Client

- [`Content.Client/_WG/RaceChitinid/WGEmptyShellSystem.cs`](../../../Content.Client/_WG/RaceChitinid/WGEmptyShellSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceChitinid/BurrowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceChitinid/BurrowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceChitinid/ChitinidTestBase.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceChitinid/ChitinidTestBase.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceChitinid/MoultTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceChitinid/MoultTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceChitinid/ShellKnockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceChitinid/ShellKnockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceChitinid/TakeTheGlowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceChitinid/TakeTheGlowTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceChitinid/dig_in.yml`](../../../Resources/Prototypes/_WG/RaceChitinid/dig_in.yml)
- [`Resources/Prototypes/_WG/RaceChitinid/moult.yml`](../../../Resources/Prototypes/_WG/RaceChitinid/moult.yml)
- [`Resources/Prototypes/_WG/RaceChitinid/shell_knock.yml`](../../../Resources/Prototypes/_WG/RaceChitinid/shell_knock.yml)
- [`Resources/Prototypes/_WG/RaceChitinid/take_the_glow.yml`](../../../Resources/Prototypes/_WG/RaceChitinid/take_the_glow.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceChitinid/dig-in.ftl`](../../../Resources/Locale/en-US/_WG/RaceChitinid/dig-in.ftl)
- [`Resources/Locale/en-US/_WG/RaceChitinid/moult.ftl`](../../../Resources/Locale/en-US/_WG/RaceChitinid/moult.ftl)
- [`Resources/Locale/en-US/_WG/RaceChitinid/refuse.ftl`](../../../Resources/Locale/en-US/_WG/RaceChitinid/refuse.ftl)
- [`Resources/Locale/en-US/_WG/RaceChitinid/shell-knock.ftl`](../../../Resources/Locale/en-US/_WG/RaceChitinid/shell-knock.ftl)
- [`Resources/Locale/en-US/_WG/RaceChitinid/take-the-glow.ftl`](../../../Resources/Locale/en-US/_WG/RaceChitinid/take-the-glow.ftl)

## Non-modular edits

- [`Content.Server/Chemistry/EntitySystems/InjectorSystem.cs`](../../Chemistry/EntitySystems/InjectorSystem.cs): a needle goes into a soft shell
- [`Resources/Prototypes/_DV/Entities/Mobs/Player/chitinid.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Player/chitinid.yml): taking radiation from others, moulting, knocking out messages and digging in
- [`Resources/Prototypes/_DV/Entities/Objects/Specific/Species/chitinid.yml`](../../../Resources/Prototypes/_DV/Entities/Objects/Specific/Species/chitinid.yml)
  - it doesn't last
  - was 0.5; they are coughed up more often now, so each is weaker
  - stones don't pile up and aren't worth collecting
  - a stone is no weapon

<!-- WOLFGATE-GENERATED END -->
