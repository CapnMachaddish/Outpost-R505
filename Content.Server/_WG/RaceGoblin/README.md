# RaceGoblin

What goblins can do that other races can't. Each part but the stew is a component on `MobGoblin`, needs
free hands and says why when it refuses. `WGScrapSystem` decides what counts as rubbish: litter or scraps with the Trash tag, empty, with nothing
written on it and no other use, and nothing sharp or that hits harder than a bare hand. The tag alone is also on crayons,
cigarettes, full cartons and cut-off arms.

## Kitbashed tools

**Rigged tools** (`WGKitbasher`, `WGRiggedTool`). Right-click rubbish, *Rig a tool*, and pick a wirecutter, screwdriver,
wrench or crowbar. It takes three pieces of rubbish in the hands or within 1.5 tiles, and six seconds.

- They work at 55% speed and last five uses. Every finished do-after with the tool as its `Used` item is a use
  (`WGKitbashSystem.Wear`, on the do-after events of `RaceHuman`), and takes longer by the tool's speed. `MindsSpeed` lists
  the do-afters that go by the speed of the tool themselves: add one there if it does.
- They fall to bits ten minutes after they were made, used or not. Work without a do-after, such as cutting a rope, is
  held to that alone. The time stops while the tool is stored.
- A close look names the pieces, the uses and the minutes left, inside a lashed tool as well.
- The rubbish stays inside. Anyone can take the tool apart in three seconds. Once it has been used, one piece is ruined, so
  rigging it again costs fresh rubbish.
- They have no melee damage, no tags, no materials and no price.

**Lashed tools** (`WGLashedTool`). With a tool in hand, right-click another in reach and choose *Lash*. It takes six
seconds and one piece of rubbish for a binding.

- Both tools are really inside, each in its own slot, so wear and everything else about them stays as it was. Taking it
  apart gives back both tools and the binding.
- The end that points outward does the work, at 90% of its own speed. Using it in hand turns it round.
  `WGLashedToolSystem` reads the job off that tool each time, on the server and the client.
- Only a tool with exactly one job can go in: cutting, screwing, wrenching, prying or honking. The blacklist on
  `WGKitbasher` keeps out fuel, charge, contents, contraband and weapons, and nothing that pries powered or bolted doors
  goes in either.
- It has no tags, so it fits no slot that asks for one of its tools. A close look names both. It takes as much room as the
  two did apart.
- The name joins the front of one tool to the back of the other (`wg-lashed-front-*`, `wg-lashed-back-*`). The client
  draws it from the pictures of both tools and the binding (`WGLashedToolVisualsSystem`).
- Only the end in use wears. When a rigged half breaks, the lashing falls apart and the other tool drops. It can't be
  turned in the middle of a job.
- A safety deposit box or a ship save keeps it whole. A recycler gets only the lashing, and the tools come out beside it.

**Quirks** (`wgToolQuirk`, `tool_quirks.yml`). Every kitbashed tool gets one at random: a sound, a line of text or a few
sparks. They change nothing about the tool. A new one needs only an entry in the file.

## Haggling

*Haggle* in the right-click menu of a shopkeeper (`WGHaggleSystem`). The goblin asks for 1 to 10 percent off, and the
shopkeeper offers two fifths of that. A push brings seven tenths and then all of it.

- The first push fails 3% of the time for each percent asked for, the second 5%. An annoyed shopkeeper adds 10% to every
  price for that player for 15 minutes.
- A deal takes at most 1,000 off one purchase within 15 minutes. It covers goods from the shop window. Refuelling, repairs,
  ships and vending machines keep their price, and so does any basket with a weapon or a vehicle in it, or packed inside
  something in it, however that is filled (`Inside`).
- There is one try with each shopkeeper every 20 minutes. It counts from the moment the goblin names a number, and walking
  off doesn't bring it back. The shopkeeper keeps the record by player (`WGHaggleShop`), whatever body they come back in.
- Prices go through `WGServiceTermsEvent`, after the contracts have answered it. A deal takes the place of a smaller contract
  discount and never adds to it. While a chit applies, the deal waits.
- The trader shop marks the goods with `WGBargain` as it does for every discount, so they resell for no more than was paid.
- Aboard a commanded ship the owner sets the prices, and there is no haggling.

## Bottom of the bin stew

Five pieces of rubbish in a pot of boiling water, for 60 seconds (`bin_stew.yml`). Anyone can cook it.

- It feeds a goblin as a plain soup does, with no meal bonus. Anyone else takes a little poison and may throw up.
- The pot makes it from its water alone. Rubbish with a foreign reagent, an item or writing in it is refused
  (`WGStewIngredientEvent`), so nothing in the rubbish gets into the stew or is lost in it.
- The reagent is recognizable, so examining a bowl names it. It has no price.
- `WGBinStewSystem` picks one of nine flavours for every mouthful.

## Digging to the bottom

*Dig to the bottom* in the right-click menu of a toilet or disposal unit (`WGDeepDigSystem`). It takes 15 seconds. The
digger is blind meanwhile, and the rustling carries 8 tiles.

- Each bin gives one find a round, from `WGGoblinDeepDig`. Everything in that table is worth less than 200.
- Only a bin that came with its map counts (`WGDeepBin`), and only while it is anchored on the grid it came with. One that was
  built or unpacked in the round has nothing in it. A ship that ever had a deed is marked (`WGOnceOwnedShip`), and its bins
  never pay.
- Each player waits five minutes between digs that reached the bottom.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceGoblin/BinStew/WGBinStewSystem.cs`](BinStew/WGBinStewSystem.cs)
- [`Content.Server/_WG/RaceGoblin/DigDeep/WGDeepDigComponents.cs`](DigDeep/WGDeepDigComponents.cs)
- [`Content.Server/_WG/RaceGoblin/DigDeep/WGDeepDigSystem.cs`](DigDeep/WGDeepDigSystem.cs)
- [`Content.Server/_WG/RaceGoblin/Haggle/WGHaggleComponents.cs`](Haggle/WGHaggleComponents.cs)
- [`Content.Server/_WG/RaceGoblin/Haggle/WGHaggleSystem.cs`](Haggle/WGHaggleSystem.cs)
- [`Content.Server/_WG/RaceGoblin/Kitbash/WGKitbashComponents.cs`](Kitbash/WGKitbashComponents.cs)
- [`Content.Server/_WG/RaceGoblin/Kitbash/WGKitbashSystem.cs`](Kitbash/WGKitbashSystem.cs)
- [`Content.Server/_WG/RaceGoblin/Kitbash/WGKitbashSystem.Lashing.cs`](Kitbash/WGKitbashSystem.Lashing.cs)
- [`Content.Server/_WG/RaceGoblin/Kitbash/WGKitbashSystem.Rigging.cs`](Kitbash/WGKitbashSystem.Rigging.cs)
- [`Content.Server/_WG/RaceGoblin/Kitbash/WGKitbashSystem.Wear.cs`](Kitbash/WGKitbashSystem.Wear.cs)
- [`Content.Server/_WG/RaceGoblin/Kitbash/WGToolQuirkSystem.cs`](Kitbash/WGToolQuirkSystem.cs)
- [`Content.Server/_WG/RaceGoblin/WGGoblinBodySystem.cs`](WGGoblinBodySystem.cs)
- [`Content.Server/_WG/RaceGoblin/WGScrapSystem.cs`](WGScrapSystem.cs)

### Shared

- [`Content.Shared/_WG/RaceGoblin/DigDeep/WGDeepDigDoAfterEvent.cs`](../../../Content.Shared/_WG/RaceGoblin/DigDeep/WGDeepDigDoAfterEvent.cs)
- [`Content.Shared/_WG/RaceGoblin/DigDeep/WGDeepDiggingComponent.cs`](../../../Content.Shared/_WG/RaceGoblin/DigDeep/WGDeepDiggingComponent.cs)
- [`Content.Shared/_WG/RaceGoblin/DigDeep/WGDeepDigSightSystem.cs`](../../../Content.Shared/_WG/RaceGoblin/DigDeep/WGDeepDigSightSystem.cs)
- [`Content.Shared/_WG/RaceGoblin/Kitbash/SharedToolSystem.Kitbash.cs`](../../../Content.Shared/_WG/RaceGoblin/Kitbash/SharedToolSystem.Kitbash.cs)
- [`Content.Shared/_WG/RaceGoblin/Kitbash/WGKitbashEvents.cs`](../../../Content.Shared/_WG/RaceGoblin/Kitbash/WGKitbashEvents.cs)
- [`Content.Shared/_WG/RaceGoblin/Kitbash/WGLashedToolComponent.cs`](../../../Content.Shared/_WG/RaceGoblin/Kitbash/WGLashedToolComponent.cs)
- [`Content.Shared/_WG/RaceGoblin/Kitbash/WGLashedToolSystem.cs`](../../../Content.Shared/_WG/RaceGoblin/Kitbash/WGLashedToolSystem.cs)
- [`Content.Shared/_WG/RaceGoblin/Kitbash/WGToolQuirkPrototype.cs`](../../../Content.Shared/_WG/RaceGoblin/Kitbash/WGToolQuirkPrototype.cs)

### Client

- [`Content.Client/_WG/RaceGoblin/Kitbash/WGLashedToolVisualsSystem.cs`](../../../Content.Client/_WG/RaceGoblin/Kitbash/WGLashedToolVisualsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceGoblin/BinStewTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceGoblin/BinStewTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceGoblin/DeepDigTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceGoblin/DeepDigTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceGoblin/GoblinTestKit.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceGoblin/GoblinTestKit.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceGoblin/HaggleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceGoblin/HaggleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceGoblin/LashedToolTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceGoblin/LashedToolTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceGoblin/RiggedToolTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceGoblin/RiggedToolTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceGoblin/bin_stew.yml`](../../../Resources/Prototypes/_WG/RaceGoblin/bin_stew.yml)
- [`Resources/Prototypes/_WG/RaceGoblin/dig_deep.yml`](../../../Resources/Prototypes/_WG/RaceGoblin/dig_deep.yml)
- [`Resources/Prototypes/_WG/RaceGoblin/kitbash.yml`](../../../Resources/Prototypes/_WG/RaceGoblin/kitbash.yml)
- [`Resources/Prototypes/_WG/RaceGoblin/tool_quirks.yml`](../../../Resources/Prototypes/_WG/RaceGoblin/tool_quirks.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceGoblin/bin-stew.ftl`](../../../Resources/Locale/en-US/_WG/RaceGoblin/bin-stew.ftl)
- [`Resources/Locale/en-US/_WG/RaceGoblin/body.ftl`](../../../Resources/Locale/en-US/_WG/RaceGoblin/body.ftl)
- [`Resources/Locale/en-US/_WG/RaceGoblin/dig-deep.ftl`](../../../Resources/Locale/en-US/_WG/RaceGoblin/dig-deep.ftl)
- [`Resources/Locale/en-US/_WG/RaceGoblin/haggle.ftl`](../../../Resources/Locale/en-US/_WG/RaceGoblin/haggle.ftl)
- [`Resources/Locale/en-US/_WG/RaceGoblin/kitbash.ftl`](../../../Resources/Locale/en-US/_WG/RaceGoblin/kitbash.ftl)

## Non-modular edits

- [`Resources/Prototypes/_NF/Entities/Mobs/Player/goblin_player.yml`](../../../Resources/Prototypes/_NF/Entities/Mobs/Player/goblin_player.yml): what only a goblin does with rubbish and shopkeepers

<!-- WOLFGATE-GENERATED END -->
