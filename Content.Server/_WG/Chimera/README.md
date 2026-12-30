# Chimera

Changes to Mono's chimera fleshbeasts. When a fleshbeast converted by Letoferol dies or is gibbed, the body the person
had before the conversion falls out of it and takes back their mind, so they can be revived or cloned as themselves.
Anything the fleshbeast wore, held or kept in its flesh pocket falls to the floor. The husk then collapses: its organs
are deleted and it bursts, so a body that can be turned again and again (a willing crewmate, an NPC corpse) can't farm
a harvestable corpse each time. The dropped body is purged of both kinds of Letoferol so it doesn't turn
again; it keeps the damage it had when it turned. A fleshbeast that lost its head first gives the mind back from the severed
brain. Fleshbeasts that were never a body die and leave a corpse as before.

The dropped body can't be turned again for 3 minutes (`turnCooldown` on `DropOriginalBodyOnDeath`), so other
fleshbeasts can't claw a downed chimera straight back to life. The player is told the delay in chat when they drop, and
examining the body shows the time left. Letoferol's polymorph effects check it through the `ChimeraTurnReady`
condition; Letoferol injected meanwhile stays in the body and can still turn it once the cooldown is over.

A medical bounty patient (`MedicalBounty`) can't be turned at all: `ChimeraTurnReady` fails for it, so Letoferol only
poisons it. Every fleshbeast it became dropped the same patient back out, which made a pod patient an endless source of
fleshbeasts and their organs (report 1921).

A fleshbeast can't use Execute on itself, with a tool or a gun (`WGChimeraExecutionSystem`): dying that way gave the
player their old body back whenever they liked. Others can still execute a helpless one.

The body also keeps its gear: the Letoferol polymorphs no longer drop the victim's items at conversion, so they stay on
the stored body and come back with it. Because of that a cure (Mesotaxinide reverting a living fleshbeast) would delete
whatever the fleshbeast carried, so its slots, hands and internal storage are dropped to the floor first.

Entry points: `DropOriginalBodyOnDeathComponent` on `MonoBaseMobLetoferol`, the parent of every fleshbeast. Its system
acts only on fleshbeasts that are polymorphs, so ghost-role and mapped fleshbeasts have no body to drop. It removes the
polymorph from the husk first, which also stops lab Letoferol's revert-on-death from swapping the husk for the body.

Fleshbeast claws inject Letoferol through armour and suits (`pierceArmor` on both melee injectors), so a few hits turn a victim mid-fight; armour that resisted poison used to block every injection. The claws also get through a quarter of worn armour and are Wolfmed `Claw` hits, which leave the claw laceration: it bleeds hard and its pain holds between swings. A Downed body a fleshbeast is pulling can't struggle free (`WolfmedInescapableGrip`). Avali and felionoids carry the `Humanoid` tag Letoferol requires, so they turn like everyone else. Fire burns a fleshbeast at 3 Heat per stack instead of 20, so burning no longer kills one in under a second. Horrors and beasts have 20% more health than in Mono (horror 600 crit and 720 dead, beast 84 dead), with their slowdown points raised to match.

Chimeras can only growl out loud and talk through the Letoferol hivemind, a Starlight collective mind their lungs grant.
Whoever takes a fleshbeast is told how in chat (`MindGreetingComponent`): pick Collective Mind in the channel selector
or start a message with `+`. Marked edits in `ChatSystem` and `SharedChatSystem` make both work: selector text, which
has no prefix, goes to the speaker's default mind; every member hears a mind, not only those who have spoken in it; and
with a default mind a key letter counts only before a space, so `+run` and `+look` aren't dropped or cut to "ook".

Additions to Monolith's Chimera flesh faction. Flesh trees grow pustules that can be harvested and thrown or planted
on Chimera biomass; a pustule bursts into flesh ticks that leap onto, latch to and feed on nearby mobs. Chimera get a
plant-pustule action. A latched tick sits on its host's body (`latchedDistance` on `WGFleshTick`). It comes off by hand
after 1.5 seconds (`pullOffDelay`) and is put down beside the host, who can pull it or have anyone beside them do it: click
it with an empty hand, or alt-click it with any hand free, which also works in combat mode. A tick injects half as much
once its host carries 5 units of letoferol of either kind (`saturatedAt`, `saturatedInjection`).

The selected ability's button is framed (any targeted action's is), and a plant action's icon follows the cursor. Plant
Biomass and Plant Flesh Wall start their cooldown when the growth appears. `WGChimeraPlantSystem` refuses a tile with
no floor, one that is blocked, planet ground and a full hull with a message, before the do-after and again after it.
`WGActionRecharge` on Bone Spike's action shows the spike gun's 5 second recharge on the button without blocking a shot
that is left.

Entry points: `WGFleshPustuleSystem` (bursting and planting), `WGFleshPustuleTreeSystem` (harvest from trees) and
`WGFleshTickSystem` (tick behaviour). Prototypes are in `Resources/Prototypes/_WG/Chimera`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Chimera/ChimeraTurnCooldownComponent.cs`](ChimeraTurnCooldownComponent.cs)
- [`Content.Server/_WG/Chimera/ChimeraTurnReady.cs`](ChimeraTurnReady.cs)
- [`Content.Server/_WG/Chimera/DropOriginalBodyOnDeathComponent.cs`](DropOriginalBodyOnDeathComponent.cs)
- [`Content.Server/_WG/Chimera/DropOriginalBodyOnDeathSystem.cs`](DropOriginalBodyOnDeathSystem.cs)
- [`Content.Server/_WG/Chimera/FleshPustuleComponent.cs`](FleshPustuleComponent.cs)
- [`Content.Server/_WG/Chimera/FleshPustuleSystem.cs`](FleshPustuleSystem.cs)
- [`Content.Server/_WG/Chimera/FleshPustuleTreeComponent.cs`](FleshPustuleTreeComponent.cs)
- [`Content.Server/_WG/Chimera/FleshPustuleTreeSystem.cs`](FleshPustuleTreeSystem.cs)
- [`Content.Server/_WG/Chimera/MindGreetingComponent.cs`](MindGreetingComponent.cs)
- [`Content.Server/_WG/Chimera/MindGreetingSystem.cs`](MindGreetingSystem.cs)
- [`Content.Server/_WG/Chimera/WGActionRechargeSystem.cs`](WGActionRechargeSystem.cs)
- [`Content.Server/_WG/Chimera/WGChimeraPlantSystem.cs`](WGChimeraPlantSystem.cs)
- [`Content.Server/_WG/Chimera/WGFleshTickComponent.cs`](WGFleshTickComponent.cs)
- [`Content.Server/_WG/Chimera/WGFleshTickSystem.cs`](WGFleshTickSystem.cs)

### Shared

- [`Content.Shared/_WG/Chimera/FleshPustuleActionEvent.cs`](../../../Content.Shared/_WG/Chimera/FleshPustuleActionEvent.cs)
- [`Content.Shared/_WG/Chimera/FleshTreeVisuals.cs`](../../../Content.Shared/_WG/Chimera/FleshTreeVisuals.cs)
- [`Content.Shared/_WG/Chimera/WGActionRechargeComponent.cs`](../../../Content.Shared/_WG/Chimera/WGActionRechargeComponent.cs)
- [`Content.Shared/_WG/Chimera/WGChimeraExecutionSystem.cs`](../../../Content.Shared/_WG/Chimera/WGChimeraExecutionSystem.cs)
- [`Content.Shared/_WG/Chimera/WGFleshTickPullOffDoAfterEvent.cs`](../../../Content.Shared/_WG/Chimera/WGFleshTickPullOffDoAfterEvent.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Chimera/ChimeraAbilityFeedbackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/ChimeraAbilityFeedbackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/ChimeraConversionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/ChimeraConversionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/ChimeraHivemindTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/ChimeraHivemindTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/ChimeraMedicalBountyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/ChimeraMedicalBountyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/ChimeraSelfExecutionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/ChimeraSelfExecutionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/DropOriginalBodyOnDeathTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/DropOriginalBodyOnDeathTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/FleshPustuleMovementTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/FleshPustuleMovementTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/FleshPustuleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/FleshPustuleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/FleshPustuleTreeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/FleshPustuleTreeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Chimera/FleshTickTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Chimera/FleshTickTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Chimera/flesh_pustule.yml`](../../../Resources/Prototypes/_WG/Chimera/flesh_pustule.yml)
- [`Resources/Prototypes/_WG/Chimera/flesh_tick.yml`](../../../Resources/Prototypes/_WG/Chimera/flesh_tick.yml)
- [`Resources/Prototypes/_WG/Chimera/flesh_tick_sounds.yml`](../../../Resources/Prototypes/_WG/Chimera/flesh_tick_sounds.yml)
- [`Resources/Prototypes/_WG/Chimera/flesh_trees.yml`](../../../Resources/Prototypes/_WG/Chimera/flesh_trees.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Chimera/chimera.ftl`](../../../Resources/Locale/en-US/_WG/Chimera/chimera.ftl)
- [`Resources/Locale/en-US/_WG/Chimera/flesh_pustule.ftl`](../../../Resources/Locale/en-US/_WG/Chimera/flesh_pustule.ftl)
- [`Resources/Locale/en-US/_WG/Chimera/flesh_tick.ftl`](../../../Resources/Locale/en-US/_WG/Chimera/flesh_tick.ftl)
- [`Resources/Locale/en-US/_WG/Chimera/flesh_trees.ftl`](../../../Resources/Locale/en-US/_WG/Chimera/flesh_trees.ftl)

### Audio

- [`Resources/Audio/_WG/Chimera/FleshTick/attributions.yml`](../../../Resources/Audio/_WG/Chimera/FleshTick/attributions.yml)
- [`Resources/Audio/_WG/Chimera/FleshTick/bite01.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/bite01.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/bite02.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/bite02.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/bite03.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/bite03.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/bite04.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/bite04.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/bite05.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/bite05.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/break01.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/break01.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/break02.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/break02.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/die01.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/die01.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/die02.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/die02.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/die03.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/die03.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/die04.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/die04.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/hunt01.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/hunt01.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/hunt02.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/hunt02.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/hunt03.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/hunt03.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/hunt04.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/hunt04.ogg)
- [`Resources/Audio/_WG/Chimera/FleshTick/pustule_pop.ogg`](../../../Resources/Audio/_WG/Chimera/FleshTick/pustule_pop.ogg)

## Non-modular edits

- [`Content.Client/UserInterface/Systems/Actions/Controls/ActionButton.cs`](../../../Content.Client/UserInterface/Systems/Actions/Controls/ActionButton.cs)
  - the frame stays on while the action is selected
  - frame the button of the action being aimed, not only a hovered one
  - an action with no cooldown of its own can show its gun's recharge
  - was _action.Cooldown
  - was shown on hover only
  - was always hidden here
- [`Content.Server/_DV/Execution/ExecutionSystem.cs`](../../_DV/Execution/ExecutionSystem.cs)
  - fleshbeasts can't execute themselves
  - a fleshbeast can't execute itself to get its old body back
- [`Content.Server/_White/Actions/ActionsSystem.cs`](../../_White/Actions/ActionsSystem.cs)
  - partial, for the added dependencies
  - starts the use delay of a delayed placement
  - says why a tile is refused
  - refuse a bad tile with a message before the do-after, not after it
  - its use delay starts once this is placed
  - the tile may have been taken meanwhile; say so and play no sound
  - a delayed placement never handled the action, so its use delay never started
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs)
  - hivemind text from the channel selector has no + prefix, so it goes to the default mind
  - members hear a mind before they've spoken
- [`Content.Shared/_White/Actions/Events/SpawnActionEvent.cs`](../../../Content.Shared/_White/Actions/Events/SpawnActionEvent.cs): the action whose use delay starts once this is placed
- [`Content.Shared/Chat/SharedChatSystem.cs`](../../../Content.Shared/Chat/SharedChatSystem.cs): with a default mind a key needs a space after it, so "+look" isn't sent as "ook"
- [`Content.Shared/Execution/SharedExecutionSystem.cs`](../../../Content.Shared/Execution/SharedExecutionSystem.cs)
  - fleshbeasts can't execute themselves
  - a fleshbeast can't execute itself to get its old body back
- [`Resources/Locale/en-US/_Mono/radio.ftl`](../../../Resources/Locale/en-US/_Mono/radio.ftl): the radio channel is gone; chimeras talk on the Letoferol collective mind
- [`Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml): every other playable species has it; Letoferol only turns Humanoid-tagged mobs
- [`Resources/Prototypes/_Mono/Actions/chimera.yml`](../../../Resources/Prototypes/_Mono/Actions/chimera.yml): the cursor shows the icon while it is selected
- [`Resources/Prototypes/_Mono/Entities/Mobs/Chimera/chimera.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Chimera/chimera.yml)
  - 20% more health and slowdown points to match (Mono: 500 crit, 600 dead, slow at 250/325/400)
  - one-shot flesh tick nest, validated server-side against ChimeraFleshKudzu.
  - gibs at its new death threshold; Mono had 70
  - 20% more health and slowdown points to match (Mono: 70 dead, slow at 30/40/50)
- [`Resources/Prototypes/_Mono/Entities/Mobs/Chimera/chimera_base.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Chimera/chimera_base.yml)
  - claws get through part of the armour, as Wolfmed made armoured crew too tanky
  - claws leave Wolfmed's claw laceration, which holds pain and bleeds
  - a Downed body can't struggle out of a fleshbeast's grip
  - claws turn armoured victims too; armour used to block every hit
  - was 20, which with the 1.4 Heat weakness killed a 200 HP fleshbeast in under a second
  - a converted fleshbeast drops the body it was made from when it dies
  - whoever takes a fleshbeast is told how to talk to the hivemind
- [`Resources/Prototypes/_Mono/Entities/Mobs/Chimera/chimera_weapons.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Chimera/chimera_weapons.yml): the button shows the spike gun's recharge
- [`Resources/Prototypes/_Mono/Polymorphs/polymorph.yml`](../../../Resources/Prototypes/_Mono/Polymorphs/polymorph.yml): the victim's gear stays on the stored body instead of dropping at conversion
- [`Resources/Prototypes/_Mono/radio_channels.yml`](../../../Resources/Prototypes/_Mono/radio_channels.yml): nothing carries this channel; chimeras talk on the Letoferol collective mind
- [`Resources/Prototypes/_Mono/Reagents/letoferol.yml`](../../../Resources/Prototypes/_Mono/Reagents/letoferol.yml): a body that just fell out of a dead fleshbeast can't be turned straight back
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Species/avali.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Species/avali.yml): every other playable species has it; Letoferol only turns Humanoid-tagged mobs
- [`Resources/Prototypes/_StarLight/Entities/Mobs/Species/felionoid.yml`](../../../Resources/Prototypes/_StarLight/Entities/Mobs/Species/felionoid.yml): every other playable species has it; Letoferol only turns Humanoid-tagged mobs

<!-- WOLFGATE-GENERATED END -->
