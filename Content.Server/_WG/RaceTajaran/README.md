# RaceTajaran

What a Tajaran does as a cat of the caravans. Each part is a component on `BaseMobTajaran`, so any body can be given one.

- **Own eyes** (`WGEyeShine`, `WGEyeShineSystem`): the night vision on the mob is one clear picture in silver. The free
  quirk `WGGoldenNightEyes` recolors it through `WGEyeShineTint`. While it is on, the eyes shine in a light the body
  doesn't carry itself, for anyone in plain sight within 8 tiles in front, and a flash blinds for 1.5 times as long. The
  client works the shine out five times a second and draws it as an unshaded layer over the eyes.
- **Caravan signs** (`WGCaravanScratcher`, `WGCaravanSignSystem`): right-click a wall, rock or shut door. The signs are
  `wgCaravanSign` prototypes and there is no free text.
- **Guest tea** (`WGTeaHost`, `WGGuestTeaSystem`): caravan tea is brewed with the Cooking module. A cup taken through
  `WGItemOfferSystem` and drunk makes the drinker the pourer's guest.
- **Snow and sand bath** (`WGDustBath`, `WGDustBathSystem`): an action for snow, sand or ash on a world. The kinds of
  ground are `wgDustGround` prototypes.

## Eyes

`lightingColor` and the amplification are those of the third and fourth generation goggles, and both colors have the
relative luminance of the third generation's `#00FF00`, so the dark is lit no better. What changed is the edge: the goggles draw four round lenses, and this draws one that is wider than the screen, as
the Tapetum implant does. Goggles have no price of their own; this has two.

The lights near the viewer come from the client's light tree, once a pass and only when some body could shine. Thermal
vision and the xeno sight draw a body through walls with all its layers, so the shine also needs a clear line to the
viewer. The glow thermal vision puts on its own viewer exists only on that client and sets no eyes off.

The longer blindness comes from `WGFlashDurationEvent` (Species), which the flash system raises before it adds the time. The
slowdown keeps its length.

## Signs

A sign is `WGScratchedSurfaceComponent` on the wall itself, not an entity. It goes when the wall does, moves with a ship,
and is never saved. Each player has five whatever body they are in, and a surface holds one. A ship with a deed holds
`MaxPerShip`, of which one maker has `MaxPerMakerOnShip`, and any other place holds `MaxPerPlace`. The sign that would
fade to make room isn't counted. Making and removing one is logged as `CrayonDraw` at low impact, with the
player, the sign, the surface and where it is. An admin can also read `Maker` on the surface with View Variables, and
removing the component removes the sign.

Every sign looks the same. Clients are told only that a surface has scratches, and the do-after leaves out which sign it
is for, so the meaning reaches a client only in the examine text of someone who can read it.

Readers are those with the scratcher component and those whose own `LanguageKnowledgeComponent` has one of the languages
listed in the system. What a translator or an implant lends isn't in it. An ID that doesn't exist here is harmless in the
list, so a renamed language only has to be added.

A sign takes no clan name while the maker's face is covered, by the rule that shows them as "Unknown".

Soap and rags leave a sign alone while the surface has prints, fibers or DNA, mops and rags while there is blood or another
splat on its tile to wash, so a first click cleans what it did before.

A welder takes a sign off from the right-click menu only. A click with one would otherwise start on the scratches when
someone wants to weld a door or a hull.

## Guest tea

The shared pot's comfort goes through `WGMealSystem.ShareGuestTea`, with the same amount, cap and two minute limit as
sharing a cup. The wait for the next guest is kept on both the body and the player, and the later one counts. The mark belongs to the body that drank, so it doesn't
follow a player to another character, and it isn't shown while the guest's face is covered.

## Bath

It takes water and fresh blood off the body itself (`WGCoatingSystem.RubOffFresh`), and nothing else. What the body wears
keeps its stains. On `WGCoatingComponent`, `FreshUntil` says when the last new blood dries, and alcohol and oil don't move
it. When new blood falls on dried, `DriedBlood` keeps how much was dry. `Mixed` keeps count of what else is in the stain. A
bath leaves those two behind, a wash takes the same share of everything, and contact passes the same share on. Acid, fuel,
bloody soles and scents are left alone. DNA is on `ForensicsComponent`, which no bath touches. A bath isn't a wash, so it must not raise the
Vulpkanin nose's `WGScentWashedEvent`: a bather's trail goes on, and a tracker can still follow it from where they rolled.

It says nothing about how warm the fur is. It sets `Wetness` to zero, as a fire does in time, and snow only takes heat from
a body over its normal temperature. Both hold whatever insulation or cold damage a Tajaran has.

A sign is three strokes of the crayon slash and the bath's mark is the crayon splatter, all recolored. The herbs are the dried tea
leaves, recolored.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceTajaran/WGCaravanScratcherComponent.cs`](WGCaravanScratcherComponent.cs)
- [`Content.Server/_WG/RaceTajaran/WGCaravanSignSystem.cs`](WGCaravanSignSystem.cs)
- [`Content.Server/_WG/RaceTajaran/WGCoatingSystem.DustBath.cs`](WGCoatingSystem.DustBath.cs)
- [`Content.Server/_WG/RaceTajaran/WGDustBathComponent.cs`](WGDustBathComponent.cs)
- [`Content.Server/_WG/RaceTajaran/WGDustBathSystem.cs`](WGDustBathSystem.cs)
- [`Content.Server/_WG/RaceTajaran/WGEyeShineSystem.cs`](WGEyeShineSystem.cs)
- [`Content.Server/_WG/RaceTajaran/WGGuestTeaComponents.cs`](WGGuestTeaComponents.cs)
- [`Content.Server/_WG/RaceTajaran/WGGuestTeaSystem.cs`](WGGuestTeaSystem.cs)
- [`Content.Server/_WG/RaceTajaran/WGMealSystem.GuestTea.cs`](WGMealSystem.GuestTea.cs)

### Shared

- [`Content.Shared/_WG/RaceTajaran/SharedWGEyeShineSystem.cs`](../../../Content.Shared/_WG/RaceTajaran/SharedWGEyeShineSystem.cs)
- [`Content.Shared/_WG/RaceTajaran/WGCaravanSigns.cs`](../../../Content.Shared/_WG/RaceTajaran/WGCaravanSigns.cs)
- [`Content.Shared/_WG/RaceTajaran/WGDustBath.cs`](../../../Content.Shared/_WG/RaceTajaran/WGDustBath.cs)
- [`Content.Shared/_WG/RaceTajaran/WGEyeShineComponent.cs`](../../../Content.Shared/_WG/RaceTajaran/WGEyeShineComponent.cs)

### Client

- [`Content.Client/_WG/RaceTajaran/WGCaravanSignVisualsSystem.cs`](../../../Content.Client/_WG/RaceTajaran/WGCaravanSignVisualsSystem.cs)
- [`Content.Client/_WG/RaceTajaran/WGEyeShineSystem.cs`](../../../Content.Client/_WG/RaceTajaran/WGEyeShineSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceTajaran/CaravanSignTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceTajaran/CaravanSignTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceTajaran/DustBathTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceTajaran/DustBathTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceTajaran/GuestTeaTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceTajaran/GuestTeaTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceTajaran/TajaranEyesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceTajaran/TajaranEyesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceTajaran/TajaranTestKit.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceTajaran/TajaranTestKit.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceTajaran/caravan_signs.yml`](../../../Resources/Prototypes/_WG/RaceTajaran/caravan_signs.yml)
- [`Resources/Prototypes/_WG/RaceTajaran/dust_bath.yml`](../../../Resources/Prototypes/_WG/RaceTajaran/dust_bath.yml)
- [`Resources/Prototypes/_WG/RaceTajaran/guest_tea.yml`](../../../Resources/Prototypes/_WG/RaceTajaran/guest_tea.yml)
- [`Resources/Prototypes/_WG/RaceTajaran/traits.yml`](../../../Resources/Prototypes/_WG/RaceTajaran/traits.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceTajaran/caravan_signs.ftl`](../../../Resources/Locale/en-US/_WG/RaceTajaran/caravan_signs.ftl)
- [`Resources/Locale/en-US/_WG/RaceTajaran/dust_bath.ftl`](../../../Resources/Locale/en-US/_WG/RaceTajaran/dust_bath.ftl)
- [`Resources/Locale/en-US/_WG/RaceTajaran/eyes.ftl`](../../../Resources/Locale/en-US/_WG/RaceTajaran/eyes.ftl)
- [`Resources/Locale/en-US/_WG/RaceTajaran/guest_tea.ftl`](../../../Resources/Locale/en-US/_WG/RaceTajaran/guest_tea.ftl)

## Non-modular edits

- [`Resources/Prototypes/_Goobstation/Entities/Mobs/Species/tajaran.yml`](../../../Resources/Prototypes/_Goobstation/Entities/Mobs/Species/tajaran.yml): a cat's own eyes instead of the third generation goggles' green lenses

<!-- WOLFGATE-GENERATED END -->
