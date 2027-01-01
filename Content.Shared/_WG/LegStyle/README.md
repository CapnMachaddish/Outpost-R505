# LegStyle

Digitigrade or plantigrade legs per character, after the Legs preference on Meridian Rift (Nova Sector). Species
with both kinds get a "Digitigrade legs" checkbox in the character editor's Body card, saved with the profile.
Human, Dwarf, Felinid, Oni, Feroxi, Goblin, Rodentia, Shadekin, Skrell, Slime Person, Tajaran, Thaven and Moyo can
switch to digitigrade; Vulpkanin, Canine, Reptilians and Synths, who are digitigrade by default, can switch to plantigrade.
Other species have no toggle.

A `wgLegStyle` prototype (`Resources/Prototypes/_WG/LegStyle/leg_styles.yml`) lists the species that may pick it,
the stance it gives, the base sprites that replace the species' leg and foot layers, and the clothing slots it
reshapes with their displacement maps. A species listed under a style stands the other way by default. A style
marked `default` is instead the legs the species draws itself: it swaps no sprites and only fits clothing to them,
so the species' entity needs no displacement maps of its own.

The profile saves a `LegStance` (`Default` is the species' own legs, so characters made before this keep theirs),
and `LegStyleRules` turns it into a style. `ApplyLegStyle` runs inside `LoadProfile` on the body and on the editor
doll: it writes the style's sprites into the humanoid's custom base layers, tinted with the skin colour, and stores
the style on `HumanoidAppearanceComponent.LegStyle`. It runs before body parts copy their sprites, so a severed or
transplanted leg keeps its shape. On the client `LegStyleSystem` hands `ClientClothingSystem` the style's
displacement map for each slot it reshapes, the female one where the style has it; a slot it reshapes without a map
gets none.

## Art and clothing maps

`Tools/_WG/LegStyle/port.py` makes everything under `Resources/Textures/_WG/LegStyle` and the base sprite
prototypes, from a Meridian Rift checkout and a Starlight one. To give a species the toggle, add a set to its `SETS` (and a map to `SUIT_MAPS` if the species has a
jumpsuit map of its own), run it, and add a style.

- Vulpkanin and Canine wear Starlight's whole Vulpkanin body (the Species module holds it, legs left out) and
  stand on its legs by default; their plantigrade option is the DeltaV legs they had, with the hip those were drawn
  for. The body's torsos are cut below the hip to the DeltaV outline so each stance's legs draw their own hip.
- Rodentia and Tajaran wear Starlight's Vulpkanin legs too, as their digitigrade option. The rest wear
  Meridian Rift's, cut into leg and foot layers: the aquatic set for Feroxi, the smooth one for Goblin, Skrell and
  Thaven, and the human, Shadekin and slime sets for those species; Synths get the plantigrade synthetic lizard
  legs. Every set is tinted to the species' torso, and where a narrower torso would leave a gap above the new legs,
  the species' own hip pixels fill it.
- Shoes get a displacement map per paw shape, made from the outline of the legs. Starlight's legs fit the White
  Dream shoe map Reptilians already had, which is the one Starlight ships.
- Jumpsuits and outer clothing (hardsuits, coats) use the leg rows of the White Dream jumpsuit map, mended per paw
  shape so no leg pixel is left bare under cloth that covers a human's legs. Starlight's legs take Starlight's own
  outer clothing map, mended the same way. The foot rows of every map made from the White Dream one are then fitted to
  the two feet (`port.py --feet`, which needs no checkout): that map was drawn for jumpsuits without boots and samples
  straight through between the feet, so a hardsuit seen from the side smeared its boots into one long foot (reported
  2026-12-11; `LegStyleSuitMapTest`). From the side each foot now wears a whole boot, fitted from the pixels every
  stock hardsuit draws, and nothing is drawn between the feet from any side. A species whose own map
  fits the upper body (the human female chest, Thaven, Synth, female Reptilians) gets a map with its own rows above
  the hip and those leg rows, or untouched leg rows for a plantigrade option, below.

Reptilians on their own digitigrade legs keep the upstream maps, which don't fit outer clothing. A skin colour
changed after spawning doesn't reach the legs, as with any reattached limb. Leg and foot markings on digitigrade legs, the species' own included,
are reshaped with the jumpsuit and shoe maps, as clothing is (`LegStyleSystem.FitMarking`), since nearly all of them
are drawn for plantigrade legs. The `WGLegMarkingDisplaced` shader also cuts each one to the outline of its own leg and
foot: a side view's two digitigrade legs both come from where the one plantigrade leg stood, so an uncut left-leg
marking showed on both legs. Art reaching past the leg is cut off with it.
A marking whose one sprite covers both legs goes in the style's `pairedMarkings` and is not cut, or only one leg shows it. A style's `fittedMarkings` lists sprite folders drawn for its legs, which are left
alone (Starlight's vulpkanin markings). A style's `markingSwaps` maps a marking RSI to one redrawn for its legs under
the same state names: on those legs a leg or foot marking takes its state from the redrawn RSI where it has it
(`LegStyleSystem.SwapMarking`, called from the client's `HumanoidAppearanceSystem` before the sprite is set), and the
redrawn art is not reshaped. The Moyo use it (the Moyo module's `leg_style.yml`), since thin rings and seams broke
up when reshaped. Wolfmed bandages and custom markings are not reshaped, and a marking with a
shader of its own keeps it instead.

Leg and foot markings of either side draw above both base layers of their pair (`LegStyleSystem.MarkingAnchor`), on
any legs: in a side view the two limbs overlap, so the far limb's bare skin hid the near limb's marking. Layers can't
reorder by direction, so a marking that draws its whole limb on the far side also shows over the near limb.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Shared

- [`Content.Shared/_WG/LegStyle/HumanoidAppearanceComponent.LegStyle.cs`](HumanoidAppearanceComponent.LegStyle.cs)
- [`Content.Shared/_WG/LegStyle/HumanoidCharacterProfile.LegStyle.cs`](HumanoidCharacterProfile.LegStyle.cs)
- [`Content.Shared/_WG/LegStyle/LegStance.cs`](LegStance.cs)
- [`Content.Shared/_WG/LegStyle/LegStylePrototype.cs`](LegStylePrototype.cs)
- [`Content.Shared/_WG/LegStyle/LegStyleRules.cs`](LegStyleRules.cs)
- [`Content.Shared/_WG/LegStyle/SharedHumanoidAppearanceSystem.LegStyle.cs`](SharedHumanoidAppearanceSystem.LegStyle.cs)

### Client

- [`Content.Client/_WG/LegStyle/HumanoidProfileEditor.LegStyle.cs`](../../../Content.Client/_WG/LegStyle/HumanoidProfileEditor.LegStyle.cs)
- [`Content.Client/_WG/LegStyle/LegStyleSystem.cs`](../../../Content.Client/_WG/LegStyle/LegStyleSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleBodyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleBodyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleMarkingOrderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleMarkingOrderTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleMarkingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleMarkingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LegStyle/LegStylePreviewTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LegStyle/LegStylePreviewTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleRulesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleRulesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleSuitMapTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleSuitMapTest.cs)
- [`Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleVulpMarkingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/LegStyle/LegStyleVulpMarkingTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/LegStyle/base_sprites.yml`](../../../Resources/Prototypes/_WG/LegStyle/base_sprites.yml)
- [`Resources/Prototypes/_WG/LegStyle/leg_styles.yml`](../../../Resources/Prototypes/_WG/LegStyle/leg_styles.yml)
- [`Resources/Prototypes/_WG/LegStyle/shaders.yml`](../../../Resources/Prototypes/_WG/LegStyle/shaders.yml)

### Localization

- [`Resources/Locale/en-US/_WG/LegStyle/leg-style.ftl`](../../../Resources/Locale/en-US/_WG/LegStyle/leg-style.ftl)

### Textures

- [`Resources/Textures/_WG/LegStyle/digitigrade_feroxi.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_feroxi.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_goblin.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_goblin.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_human.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_human.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_rodentia.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_rodentia.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_shadekin.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_shadekin.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_skrell.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_skrell.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_slime.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_slime.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_tajaran.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_tajaran.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_thaven.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_thaven.rsi/)
- [`Resources/Textures/_WG/LegStyle/digitigrade_vulpkanin.rsi/`](../../../Resources/Textures/_WG/LegStyle/digitigrade_vulpkanin.rsi/)
- [`Resources/Textures/_WG/LegStyle/displacement.rsi/`](../../../Resources/Textures/_WG/LegStyle/displacement.rsi/)
- [`Resources/Textures/_WG/LegStyle/plantigrade_synth.rsi/`](../../../Resources/Textures/_WG/LegStyle/plantigrade_synth.rsi/)
- [`Resources/Textures/_WG/LegStyle/plantigrade_vulpkanin.rsi/`](../../../Resources/Textures/_WG/LegStyle/plantigrade_vulpkanin.rsi/)
- [`Resources/Textures/_WG/LegStyle/Shaders/leg_marking_displaced.swsl`](../../../Resources/Textures/_WG/LegStyle/Shaders/leg_marking_displaced.swsl)

### Tools

- [`Tools/_WG/LegStyle/port.py`](../../../Tools/_WG/LegStyle/port.py)

## Non-modular edits

- [`Content.Client/Clothing/ClientClothingSystem.cs`](../../../Content.Client/Clothing/ClientClothingSystem.cs): picked legs decide the map for the slots they reshape
- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs)
  - leg markings follow the picked legs
  - the picked legs replace the species' leg layers
  - side views overlap the limb pair, so its markings draw above both
  - leg markings redrawn for the picked legs
  - reshape leg markings like clothing
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): digitigrade or plantigrade legs, for species with both (HumanoidProfileEditor.LegStyle.cs)
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs): legs the new species lacks fall back to its own
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs): the legs picked in the creator, 0 for the species' own.
- [`Content.Server/Database/ServerDbBase.cs`](../../../Content.Server/Database/ServerDbBase.cs)
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../Humanoid/SharedHumanoidAppearanceSystem.cs)
  - copies keep the clothing fit of the copied legs
  - the picked legs replace the species' leg layers
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../Preferences/HumanoidCharacterProfile.cs): legs the species doesn't have fall back to its own
- [`Resources/Prototypes/Entities/Mobs/Species/reptilian.yml`](../../../Resources/Prototypes/Entities/Mobs/Species/reptilian.yml): suits fit the digitigrade legs, with the jumpsuit's leg map

<!-- WOLFGATE-GENERATED END -->
