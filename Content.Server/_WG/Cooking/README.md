# Cooking

The cooking rework: hands-on cooking after Roguetown's hearths in the owner's Paragon Moon project (code rewritten for
SS14; art CC BY-SA 3.0), with ideas from Meridian. It replaces the game's microwave-style cooking: the station
microwave becomes an oven-only hearth and the electric range a hearth with a hob and an oven (marked edits). Nothing
becomes a meal from raw ingredients in one step. A powered microwave still microwaves an artifact used on it, for the
artifact trigger that asks for that.

- **Hearth** (`WGHearthComponent`): a hob slot for one pan or pot and an oven. The hearth stove burns wood like a
  bonfire (`WGBonfireFuel`: fed planks or logs, lit with a flame); the converted microwave and range work while powered,
  and the camp stove needs neither. Use cookware
  on it to set it on the hob; use food on it to fry it, stew it or bake it. An empty hand takes food out of the pan,
  then the oven, then the cookware off.
- **Frying and baking** (`wgCookRecipe`): food takes heat each second and becomes its result after the recipe's
  seconds; left on, it smokes, then burns to a mess. Food with no such recipe still cooks if heat alone makes it
  something: a kitchen recipe of that one item and no reagents (dough into bread, cake batter into cake), or its
  construction graph's heating step (raw meat, cutlets and bacon into cooked ones, coffee beans roasting on).
  Plain clothes cook too, into dishes for moths (module `RaceMoth`), and any with something in the pockets are refused.
- **Hearth window** (`WGHearthUiKey`, `WGCookingSystem.Minding`): every hearth declares it in its `UserInterface`
  (the stove and camp stove here, the microwave and the range by marked edits; `HearthMindingTest` checks none is
  missed). It opens when a player puts food in the pan or the oven, or from the *Tend the hearth* verb, and shows what
  fries, stews, steeps and bakes: each thing in the pan or oven on a bar (cooking, done, smoking, burned) with a
  *Take out* button, and the pot's and the kettle's contents by name.
- **Minigames** (`WGMinigame` on the client; each sends a 0 to 1 score that the server clamps). All are bonuses:
  nothing needs one played, and both every-recipe audits run with none.
  - At the hearth: *Tend the oven* (`WGBakeMinigame`, hold the heat in the gold band), *Flip the pan*
    (`WGFlipMinigame`, toss when golden and catch it), *Stir the pot* (`WGStirMinigame`, three turns inside the ring)
    and *Steep the kettle* (`WGSteepMinigame`, dunk in time). A perfect round takes a fifth of the job's own time off
    it (`MindShare`), no more than that game's most (10, 8, 12 and 8 seconds), so a ten-second fry gains two seconds
    and a long bake the full ten. A well-stirred pot and a well-steeped kettle also give a quarter more.
  - On the board (`WGCookingSystem.Working`, `wgBoardWork`): *Knead* and *Whisk* for what `work.yml` lists (and any
    unbaked batter), *Roll out* for anything with a rolling-pin step in its construction graph, with a pin in hand,
    filleting in place of chopping for a `wgChopRecipe` with `fillet: true`, and chopping itself
    (`WGChopMinigame`).
  - Finishing (`WGMealSystem.Garnish`): a pepper mill (`WGMill`) grinds what it holds over a dish for up to its
    seasoning bonus again, and a serving platter (`WGPlatter`) plates a dish for extra comfort when it is eaten.
  - **Care** (`WGCareComponent`): tending, flipping, kneading, rolling and whisking add their score as care. Care goes
    with the thing through the board (the most any ingredient carries) and shows when it is cooked, or put together
    if it is ready as it is: with 0.75 or more it comes out one quality grade finer, never past gold.
  - `wg_minigame_preview [names] [shots] [quit]` on the client opens each game playing itself, and the hearth and
    prep board windows (`hearth`, `board`) filled with sample contents; with `shots` it saves frames to the user data
    folder's `WGPreview`, which is how their looks were checked. It needs a client connected to a server (the game
    clock is paused at the main menu): `Content.Client --connect --connect-address localhost:1212
    "+wg_minigame_preview board shots quit"`.
- **Stews** (`wgStewRecipe`): a pot of water boils on a lit hob; an ingredient added to boiling water becomes a portion
  of soup, and ingredients stewing together that make a stew of several (`combine`) become it instead. An ingredient
  that only stews with others (garlic, a heart) goes in with no soup of its own and waits for the rest, then boils
  away. Soup shows in pots and bowls in its colour; ladle it out with a bowl.
- **Prep board** (`wgPrepRecipe`, `wgChopRecipe`, and every kitchen recipe): lay ingredients on it, chop them with a
  knife, then *Put together* (alt-click). A recipe's reagents come from containers on the board and from a vessel it
  uses up, such as a bowl of water; a recipe of reagents alone (pancake batter) needs nothing solid, and food drained
  dry for a reagent, such as an egg, is used up. Our cookware stands in for kitchen ware a recipe asks for
  (`WGStandIn`: the wooden bowl for `FoodBowlBig`, the platter for plates and tins, the cup for a glass), and a caught
  fish's fillet for carp, which the food-o-mat takes too (`MicrowaveSystem.StandIns.cs`). A stand-in's `without` names
  reagents the recipe's dish leaves out when none of the real ingredient went in: carp's toxin for the fillet. The window's
  *Make* button puts together one dish by name when the board holds enough for several. Our raw dishes and the
  game's assembler recipes come out ready to cook or eat; every game oven or microwave recipe comes out as an unbaked
  dish (`WGRawKitchenDish`) that still has to be cooked in a hearth's oven or pan. A secret recipe (`secretRecipe`) is offered only by a board within reach of a hearth that
  provides it (`FoodRecipeProvider`, such as the Donk Co. microwave and range), and only such a hearth takes and cooks
  it.
- **One recipe book**: the game's `microwaveMealRecipe`s cook by hand as above, and each of our raw dishes is also a
  `microwaveMealRecipe`.
- **Brewing** (`wgBrewRecipe`, `brewing.yml`, `WGCookingSystem.Brewing`): only a kettle (`WGPot` with `kettle: true`)
  brews, and it makes no soup. Items steep like a stew's ingredients; tea powders and coffee grounds steep a little
  each second. A kettle that still has powder and water in it pours the drink and the water and keeps the powder.
  Mono's and Frontier's powder-and-hot-water reactions are commented out (marked edits), so pouches brew only in
  a kettle, and the barista vendor sells our kettle, teapot, cups and a camp stove. Kettle tea and coffee
  stand in for the plain reagents in every mixed drink and recipe that asks for them (`brew_mixes.yml`).
- **Cup buff** (`WGMealSystem.Cup`, `WGWarmCupComponent`): a kettle drink's `WGMealBuff` with `cup: true` fills a
  second slot beside the meal's; a trait both give works once, at the stronger. Each sip gives comfort, and a sip near
  someone who ate or drank lately shares it like a meal, once a while.

- **Mess kit** (`messkit.yml`): a camp stove, a pan, a pot, a cutting board, a bowl, utensils and seasoning, in every
  job's loadout. It packs only cooking gear (the `WGMessKitGear` tag, kitchen knives) and food, drink and
  ingredients. Forks, spoons and chopsticks carry the tag through marked upstream edits; the `Utensil` component is no
  guide, since swords, scalpels and fighting knives have it.

The crew's chef (`NpcCrew`, `WGCrewChefSystem`) bakes his menu in a hearth's oven through `HasOven`, `OvenReady`,
`BakeFrom`, `BakeSeconds` and `TakeFromOven`. What he puts in is marked his (`WGBakedForComponent`) through baking,
so he takes out his own dish and leaves what a player slid in beside it.

Every minigame's score goes through `WGCookingSystem.Score` on the server, which takes 0 to 1 and counts a number
that isn't one as nothing; a plain clamp lets NaN through, and a NaN score finished any cook at once.

`EveryRecipeCooksTest` and `EveryHearthRecipeTest` make every kitchen recipe and every recipe of ours the way a player
does, and fail on any that can't be made; run them after adding a recipe.

Content comes from `Tools/_WG/Cooking/port_paragon_kitchen.py`. `kitchen.yml` has since been edited by hand as well
(construction graphs, chopped-piece tweaks), so a re-run no longer reproduces it: make a change in both, or bring
the script back in line first.

- **By hand**: bowls, cups, platters, rolling pins, pepper mills, pans, pots, kettles and teapots are built from the
  construction menu (`handcraft.yml`). A `wgChopRecipe` can carry a lucky `bonus` (a pearl from an oyster, roe from a fish).
  A kettle brews a quarter more for each quality step of what went in.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Cooking/MicrowaveSystem.StandIns.cs`](MicrowaveSystem.StandIns.cs)
- [`Content.Server/_WG/Cooking/MoverController.WGHelm.cs`](MoverController.WGHelm.cs)
- [`Content.Server/_WG/Cooking/WGCookingComponents.cs`](WGCookingComponents.cs)
- [`Content.Server/_WG/Cooking/WGCookingSystem.Brewing.cs`](WGCookingSystem.Brewing.cs)
- [`Content.Server/_WG/Cooking/WGCookingSystem.cs`](WGCookingSystem.cs)
- [`Content.Server/_WG/Cooking/WGCookingSystem.Microwaving.cs`](WGCookingSystem.Microwaving.cs)
- [`Content.Server/_WG/Cooking/WGCookingSystem.Minding.cs`](WGCookingSystem.Minding.cs)
- [`Content.Server/_WG/Cooking/WGCookingSystem.StandIns.cs`](WGCookingSystem.StandIns.cs)
- [`Content.Server/_WG/Cooking/WGCookingSystem.Working.cs`](WGCookingSystem.Working.cs)
- [`Content.Server/_WG/Cooking/WGMealSystem.Combat.cs`](WGMealSystem.Combat.cs)
- [`Content.Server/_WG/Cooking/WGMealSystem.Comfort.cs`](WGMealSystem.Comfort.cs)
- [`Content.Server/_WG/Cooking/WGMealSystem.cs`](WGMealSystem.cs)
- [`Content.Server/_WG/Cooking/WGMealSystem.Cup.cs`](WGMealSystem.Cup.cs)
- [`Content.Server/_WG/Cooking/WGMealSystem.Feast.cs`](WGMealSystem.Feast.cs)
- [`Content.Server/_WG/Cooking/WGMealSystem.Garnish.cs`](WGMealSystem.Garnish.cs)
- [`Content.Server/_WG/Cooking/WGMealSystem.Seasoning.cs`](WGMealSystem.Seasoning.cs)
- [`Content.Server/_WG/Cooking/WGMealSystem.Tending.cs`](WGMealSystem.Tending.cs)
- [`Content.Server/_WG/Cooking/WGOrganMendSystem.cs`](WGOrganMendSystem.cs)
- [`Content.Server/_WG/Cooking/WGStewIngredientEvent.cs`](WGStewIngredientEvent.cs)

### Shared

- [`Content.Shared/_WG/Cooking/WGCookingPrototypes.cs`](../../../Content.Shared/_WG/Cooking/WGCookingPrototypes.cs)
- [`Content.Shared/_WG/Cooking/WGGarnishUi.cs`](../../../Content.Shared/_WG/Cooking/WGGarnishUi.cs)
- [`Content.Shared/_WG/Cooking/WGHearthUi.cs`](../../../Content.Shared/_WG/Cooking/WGHearthUi.cs)
- [`Content.Shared/_WG/Cooking/WGMealBuff.cs`](../../../Content.Shared/_WG/Cooking/WGMealBuff.cs)
- [`Content.Shared/_WG/Cooking/WGMendOrgans.cs`](../../../Content.Shared/_WG/Cooking/WGMendOrgans.cs)
- [`Content.Shared/_WG/Cooking/WGPrepBoardUi.cs`](../../../Content.Shared/_WG/Cooking/WGPrepBoardUi.cs)
- [`Content.Shared/_WG/Cooking/WGStirUi.cs`](../../../Content.Shared/_WG/Cooking/WGStirUi.cs)
- [`Content.Shared/_WG/Cooking/WGStowableKitComponent.cs`](../../../Content.Shared/_WG/Cooking/WGStowableKitComponent.cs)
- [`Content.Shared/_WG/Cooking/WGUniversalLoadoutSystem.cs`](../../../Content.Shared/_WG/Cooking/WGUniversalLoadoutSystem.cs)

### Client

- [`Content.Client/_WG/Cooking/WGBakeMinigame.cs`](../../../Content.Client/_WG/Cooking/WGBakeMinigame.cs)
- [`Content.Client/_WG/Cooking/WGChopMinigame.cs`](../../../Content.Client/_WG/Cooking/WGChopMinigame.cs)
- [`Content.Client/_WG/Cooking/WGFilletMinigame.cs`](../../../Content.Client/_WG/Cooking/WGFilletMinigame.cs)
- [`Content.Client/_WG/Cooking/WGFlipMinigame.cs`](../../../Content.Client/_WG/Cooking/WGFlipMinigame.cs)
- [`Content.Client/_WG/Cooking/WGGarnishBoundUserInterface.cs`](../../../Content.Client/_WG/Cooking/WGGarnishBoundUserInterface.cs)
- [`Content.Client/_WG/Cooking/WGGrindMinigame.cs`](../../../Content.Client/_WG/Cooking/WGGrindMinigame.cs)
- [`Content.Client/_WG/Cooking/WGHearthBoundUserInterface.cs`](../../../Content.Client/_WG/Cooking/WGHearthBoundUserInterface.cs)
- [`Content.Client/_WG/Cooking/WGHearthWindow.cs`](../../../Content.Client/_WG/Cooking/WGHearthWindow.cs)
- [`Content.Client/_WG/Cooking/WGKneadMinigame.cs`](../../../Content.Client/_WG/Cooking/WGKneadMinigame.cs)
- [`Content.Client/_WG/Cooking/WGMinigame.cs`](../../../Content.Client/_WG/Cooking/WGMinigame.cs)
- [`Content.Client/_WG/Cooking/WGMinigamePreviewCommand.cs`](../../../Content.Client/_WG/Cooking/WGMinigamePreviewCommand.cs)
- [`Content.Client/_WG/Cooking/WGPlateMinigame.cs`](../../../Content.Client/_WG/Cooking/WGPlateMinigame.cs)
- [`Content.Client/_WG/Cooking/WGPrepBoardBoundUserInterface.cs`](../../../Content.Client/_WG/Cooking/WGPrepBoardBoundUserInterface.cs)
- [`Content.Client/_WG/Cooking/WGPrepBoardWindow.cs`](../../../Content.Client/_WG/Cooking/WGPrepBoardWindow.cs)
- [`Content.Client/_WG/Cooking/WGRecipeEmbed.cs`](../../../Content.Client/_WG/Cooking/WGRecipeEmbed.cs)
- [`Content.Client/_WG/Cooking/WGRollMinigame.cs`](../../../Content.Client/_WG/Cooking/WGRollMinigame.cs)
- [`Content.Client/_WG/Cooking/WGSteepMinigame.cs`](../../../Content.Client/_WG/Cooking/WGSteepMinigame.cs)
- [`Content.Client/_WG/Cooking/WGStirMinigame.cs`](../../../Content.Client/_WG/Cooking/WGStirMinigame.cs)
- [`Content.Client/_WG/Cooking/WGWhiskMinigame.cs`](../../../Content.Client/_WG/Cooking/WGWhiskMinigame.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Cooking/BatterAndMessKitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/BatterAndMessKitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/BrewingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/BrewingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/ChopMinigameTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/ChopMinigameTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/EveryHearthRecipeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/EveryHearthRecipeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/EveryRecipeCooksTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/EveryRecipeCooksTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/FoodBuffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/FoodBuffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/HandworkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/HandworkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/HearthCookingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/HearthCookingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/HearthMindingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/HearthMindingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/HomesteadFeedbackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/HomesteadFeedbackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/KettlePourTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/KettlePourTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/KitchenFixesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/KitchenFixesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/KitchenUiTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/KitchenUiTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/MealBuffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/MealBuffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/MessKitAndCraftingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/MessKitAndCraftingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/MessKitStowingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/MessKitStowingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/MicrowaveArtifactTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/MicrowaveArtifactTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/MinigameGuardsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/MinigameGuardsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/PlaytestFeedbackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/PlaytestFeedbackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/RecipeGuideTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/RecipeGuideTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/ReviewFixesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/ReviewFixesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cooking/WGHearthFire.cs`](../../../Content.IntegrationTests/Tests/_WG/Cooking/WGHearthFire.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Cooking/brew_mixes.yml`](../../../Resources/Prototypes/_WG/Cooking/brew_mixes.yml)
- [`Resources/Prototypes/_WG/Cooking/brewing.yml`](../../../Resources/Prototypes/_WG/Cooking/brewing.yml)
- [`Resources/Prototypes/_WG/Cooking/cargo.yml`](../../../Resources/Prototypes/_WG/Cooking/cargo.yml)
- [`Resources/Prototypes/_WG/Cooking/cooking_base.yml`](../../../Resources/Prototypes/_WG/Cooking/cooking_base.yml)
- [`Resources/Prototypes/_WG/Cooking/crafting.yml`](../../../Resources/Prototypes/_WG/Cooking/crafting.yml)
- [`Resources/Prototypes/_WG/Cooking/guidebook.yml`](../../../Resources/Prototypes/_WG/Cooking/guidebook.yml)
- [`Resources/Prototypes/_WG/Cooking/handcraft.yml`](../../../Resources/Prototypes/_WG/Cooking/handcraft.yml)
- [`Resources/Prototypes/_WG/Cooking/kitchen.yml`](../../../Resources/Prototypes/_WG/Cooking/kitchen.yml)
- [`Resources/Prototypes/_WG/Cooking/messkit.yml`](../../../Resources/Prototypes/_WG/Cooking/messkit.yml)
- [`Resources/Prototypes/_WG/Cooking/mocktails.yml`](../../../Resources/Prototypes/_WG/Cooking/mocktails.yml)
- [`Resources/Prototypes/_WG/Cooking/seasoning.yml`](../../../Resources/Prototypes/_WG/Cooking/seasoning.yml)
- [`Resources/Prototypes/_WG/Cooking/work.yml`](../../../Resources/Prototypes/_WG/Cooking/work.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Cooking/brewing.ftl`](../../../Resources/Locale/en-US/_WG/Cooking/brewing.ftl)
- [`Resources/Locale/en-US/_WG/Cooking/cooking.ftl`](../../../Resources/Locale/en-US/_WG/Cooking/cooking.ftl)
- [`Resources/Locale/en-US/_WG/Cooking/kitchen.ftl`](../../../Resources/Locale/en-US/_WG/Cooking/kitchen.ftl)
- [`Resources/Locale/en-US/_WG/Cooking/mocktails.ftl`](../../../Resources/Locale/en-US/_WG/Cooking/mocktails.ftl)
- [`Resources/Locale/en-US/_WG/Cooking/recipes.ftl`](../../../Resources/Locale/en-US/_WG/Cooking/recipes.ftl)

### Textures

- [`Resources/Textures/_WG/Cooking/brewing.rsi/`](../../../Resources/Textures/_WG/Cooking/brewing.rsi/)
- [`Resources/Textures/_WG/Cooking/cookware.rsi/`](../../../Resources/Textures/_WG/Cooking/cookware.rsi/)
- [`Resources/Textures/_WG/Cooking/dishes.rsi/`](../../../Resources/Textures/_WG/Cooking/dishes.rsi/)
- [`Resources/Textures/_WG/Cooking/hearth_stove.rsi/`](../../../Resources/Textures/_WG/Cooking/hearth_stove.rsi/)
- [`Resources/Textures/_WG/Cooking/prep_board.rsi/`](../../../Resources/Textures/_WG/Cooking/prep_board.rsi/)
- [`Resources/Textures/_WG/Cooking/props.rsi/`](../../../Resources/Textures/_WG/Cooking/props.rsi/)
- [`Resources/Textures/_WG/Cooking/raw.rsi/`](../../../Resources/Textures/_WG/Cooking/raw.rsi/)

### Guidebook

- [`Resources/ServerInfo/_WG/Cooking/Guidebook/Brewing.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/Brewing.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/Cooking.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/Cooking.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/Recipes.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/Recipes.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesBreads.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesBreads.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesBrews.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesBrews.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesClassics.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesClassics.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesOdds.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesOdds.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesSavory.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesSavory.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesSoups.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesSoups.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesSoupsPasta.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesSoupsPasta.md)
- [`Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesSweets.md`](../../../Resources/ServerInfo/_WG/Cooking/Guidebook/RecipesSweets.md)

### Tools

- [`Tools/_WG/Cooking/chop_inventory.py`](../../../Tools/_WG/Cooking/chop_inventory.py)
- [`Tools/_WG/Cooking/port_paragon_brewing.py`](../../../Tools/_WG/Cooking/port_paragon_brewing.py)
- [`Tools/_WG/Cooking/port_paragon_kitchen.py`](../../../Tools/_WG/Cooking/port_paragon_kitchen.py)

## Non-modular edits

- [`Content.Server/_NF/Kitchen/EntitySystems/MicrowaveSystem.Assembler.cs`](../../_NF/Kitchen/EntitySystems/MicrowaveSystem.Assembler.cs): a fish fillet counts as carp
- [`Content.Server/Construction/ConstructionSystem.Initial.cs`](../../Construction/ConstructionSystem.Initial.cs): left the material container behind, blocking every later craft
- [`Content.Server/Kitchen/EntitySystems/MicrowaveSystem.cs`](../../Kitchen/EntitySystems/MicrowaveSystem.cs)
  - a fish fillet counts as carp
  - what stood in decides what the dish leaves out
  - the contents of a deleted machine are deleted with it
  - a caught fish's dish has no carp toxin
- [`Content.Shared/Chemistry/EntitySystems/SolutionTransferSystem.cs`](../../../Content.Shared/Chemistry/EntitySystems/SolutionTransferSystem.cs)
  - a source can keep some of its reagents back from the pour
  - what the source keeps stays in it
  - a kettle keeps its steeping powder
- [`Content.Shared/Storage/EntitySystems/SharedStorageSystem.cs`](../../../Content.Shared/Storage/EntitySystems/SharedStorageSystem.cs): a mess kit packs by its own size
- [`Resources/migration.yml`](../../../Resources/migration.yml): Mono's kettle gives way to ours, the only one that brews
- [`Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/barista.yml`](../../../Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/barista.yml)
  - our kettle, teapot and cups, and a camp stove to heat the kettle; only a kettle brews
  - the leaflet tells the kettle way
- [`Resources/Prototypes/_Mono/Recipes/Reactions/drinks.yml`](../../../Resources/Prototypes/_Mono/Recipes/Reactions/drinks.yml): tea and coffee powders brew only in a kettle on a hob, as wgBrewRecipe
- [`Resources/Prototypes/_NF/Entities/Structures/Machines/microwave_recipe_assemblers.yml`](../../../Resources/Prototypes/_NF/Entities/Structures/Machines/microwave_recipe_assemblers.yml)
  - the range cooks hands-on as a hearth with a hob and an oven (Cooking module)
  - show the pan or pot on the hob
  - no microwave screen; it cooks by hand
  - the pan or pot on the hob
  - the hearth's hob and oven, declared so spawning doesn't add them
  - taken apart, the range drops what was on its hob and in its oven
  - a faster hearth like its parent; it alone bakes its secret recipes
  - the food-o-mat only assembles; no oven from the microwave it is built on
  - automation keeps feeding the assembler's own container, not the oven its parent's now feeds
- [`Resources/Prototypes/_NF/Recipes/Reactions/drinks.yml`](../../../Resources/Prototypes/_NF/Recipes/Reactions/drinks.yml): coffee grounds brew only in a kettle on a hob
- [`Resources/Prototypes/Entities/Objects/Misc/chopsticks.yml`](../../../Resources/Prototypes/Entities/Objects/Misc/chopsticks.yml): an eating utensil packs into the mess kit
- [`Resources/Prototypes/Entities/Objects/Misc/utensils.yml`](../../../Resources/Prototypes/Entities/Objects/Misc/utensils.yml): an eating utensil packs into the mess kit
- [`Resources/Prototypes/Entities/Structures/Machines/microwave.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/microwave.yml)
  - the microwave cooks hands-on as an oven-only hearth (Cooking module)
  - no microwave screen; it cooks by hand
  - no microwave screen; it cooks by hand, with the hearth window to watch and tend the bake
  - the hearth's hob and oven, declared so spawning doesn't add them
  - automation feeds the hearth's oven; nothing cooks in the old microwave container
  - taken apart, the microwave drops what was in its oven
  - a faster oven-only hearth like its parent; it alone bakes its secret recipes
- [`Resources/Prototypes/Recipes/Reactions/drinks.yml`](../../../Resources/Prototypes/Recipes/Reactions/drinks.yml): tea powder brews only in a kettle on a hob

<!-- WOLFGATE-GENERATED END -->
