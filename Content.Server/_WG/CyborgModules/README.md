# CyborgModules

Modules a character buys once in the creator and then starts every shift with when they play a cyborg, or in the cyborg of the
ship whose AI they start as. The Augments tab has
a second page for them, Cyborg Modules, with a card for each module, the ones that are switched on in the order they go in,
and the bill.

- **On sale** (`modules.yml`, `wgCyborgModule`): a module, its price and, for advanced surgery, the standard module it
  replaces. Nothing is sold that a safety deposit box refuses; `OnlyStorableModulesAreSoldTest` checks that. The musique and
  clowning modules carry the tag that lets any type fit them.
- **Buying and selling** (`ServerPreferencesManager.CyborgModules.cs`): the client sends what to buy (`CyborgModuleOrder`) and
  sell (`CyborgModuleSales`) with the profile, and the server settles both against the stored one after the augments. What is
  owned is never bought again and what is gone never sold again, so a save that is sent twice changes nothing. All sales, of
  modules and augments, come before all purchases, as the page adds them up. A sale pays half, as with augments, and nothing
  for a module staff gave away (`CyborgModulesFree`). A module out of its cyborg, or in a dead one, can't be sold that shift.
- **Fitting** (`WGCyborgModuleSystem`): a cyborg spawned by one of the four cyborg jobs gets the modules that are switched on
  when it picks its type, on `WGBorgSubtypeSelectedEvent`. They go in in order until the type's spare slots are full
  (`WGCyborgModuleRules.Evaluate`, which the page uses too), and the player is told which did not. Ghost roles, cyborgs built
  in the round and ones that spawn with a type get nothing.
- **Ship AIs**: whoever takes the job Ship AI (`WGShipAi`), as the ship's owner or through a crew's opening, gets the same modules in
  the cyborg the ship comes with, when they pick its type (`FillShipCyborg`, called by `WGShipCyborgSystem`). One selection serves
  both lives: that cyborg has a player's types and spare slots, as its munitions module has a slot of its own. Ghosts who take a
  core, station AIs (their cores come with no cyborg) and cyborgs an AI links later get nothing. Nor does an AI whose ship's
  cyborg already has a type.
- **One set a shift**: a character whose modules went into an AI's cyborg gets no others, as an AI of another ship or as a
  cyborg. One that played a cyborg gets none as an AI. A cyborg that respawns as a cyborg gets its set again, in place of
  the old one.
- **Losing**: a fitted module carries `WGCyborgModulePaid`. Sold or destroyed outside its cyborg, it is lost at once. At the
  end of the round, or when the cyborg goes into cryo, every module that isn't in its cyborg is lost, and all of them if
  the cyborg is dead or somebody else is in it (`IsSafe`). One moved to another cyborg its owner plays counts as in place, and so
  does one in a cyborg an AI has linked. Where the cyborg is doesn't matter, nor what became of the AI: with its core
  destroyed or its brain carded, the modules stay while the cyborg is whole and nobody else is in it. The owner is told when a module comes
  out. A module bought or switched on after the cyborg picked its type was never in it, so it can't be lost.
- **Theft**: outside its cyborg a marked module is worth half its price on top of what any module is worth. The thief sells or uses
  it, but never owns it. The deposit box refuses it, and a saved ship keeps it without the mark. One that was free, or whose
  character has been saved as owning it (at the end of the round, or in cryo), is worth no more than any module. When the
  character spawns as a new cyborg, its old modules are deleted wherever they are, so dying doesn't make modules.

- **Selling the ship**: the modules in its AI's cyborg add nothing to the price (`WGShipCyborgSystem.Unprice`). If the cyborg goes with
  the ship, its character keeps them (`OnShipSold`), whoever sells it. A module lying loose aboard is sold with the ship for half its
  price, and lost. Cyborgs aren't saved with ships, so a buyer or a saved copy gets none.

Rollback: covered. What is owned is stored in the profile's `augment_unlocks` column and what is switched on in
`augments`, as `CyborgModule:` entries beside the augments (`CyborgModule:<id>:Free` for one that was given), and prices go through the bank ledger as Cyberware. Changes to
an owner's profile take their turn with the augments' (`WGAugmentSystem.QueueProfileWrite`), and wait for a pending contract
payment before they read it (`EditCyborgModules`; for a player who is away it is ProfileSaves' `EditProfile`, for one who is
online it also takes a failed change back). A loss that can't be saved is tried again every minute, at the end of the
round and in the next one if need be. Until it is saved, the module can't be sold, bought again or fitted. A server that stops
before then forgets the loss.

For staff tools, `WGCyborgModuleSystem.Api.cs` has `FittedNow`, `WhyNot`, `Give`, `Take`, `FitForShift` and `RemoveForShift`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/CyborgModules/ServerPreferencesManager.CyborgModules.cs`](ServerPreferencesManager.CyborgModules.cs)
- [`Content.Server/_WG/CyborgModules/WGCyborgModulesComponent.cs`](WGCyborgModulesComponent.cs)
- [`Content.Server/_WG/CyborgModules/WGCyborgModuleSystem.Api.cs`](WGCyborgModuleSystem.Api.cs)
- [`Content.Server/_WG/CyborgModules/WGCyborgModuleSystem.cs`](WGCyborgModuleSystem.cs)

### Shared

- [`Content.Shared/_WG/CyborgModules/HumanoidCharacterProfile.CyborgModules.cs`](../../../Content.Shared/_WG/CyborgModules/HumanoidCharacterProfile.CyborgModules.cs)
- [`Content.Shared/_WG/CyborgModules/WGCyborgModuleFit.cs`](../../../Content.Shared/_WG/CyborgModules/WGCyborgModuleFit.cs)
- [`Content.Shared/_WG/CyborgModules/WGCyborgModulePaidComponent.cs`](../../../Content.Shared/_WG/CyborgModules/WGCyborgModulePaidComponent.cs)
- [`Content.Shared/_WG/CyborgModules/WGCyborgModulePrototype.cs`](../../../Content.Shared/_WG/CyborgModules/WGCyborgModulePrototype.cs)
- [`Content.Shared/_WG/CyborgModules/WGCyborgModuleRules.cs`](../../../Content.Shared/_WG/CyborgModules/WGCyborgModuleRules.cs)

### Client

- [`Content.Client/_WG/CyborgModules/HumanoidProfileEditor.CyborgModules.cs`](../../../Content.Client/_WG/CyborgModules/HumanoidProfileEditor.CyborgModules.cs)
- [`Content.Client/_WG/CyborgModules/WGCyborgModuleColumns.cs`](../../../Content.Client/_WG/CyborgModules/WGCyborgModuleColumns.cs)
- [`Content.Client/_WG/CyborgModules/WGCyborgModuleEditor.cs`](../../../Content.Client/_WG/CyborgModules/WGCyborgModuleEditor.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModuleOwnershipTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModuleOwnershipTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModuleOwnershipTest.Saves.cs`](../../../Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModuleOwnershipTest.Saves.cs)
- [`Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModuleOwnershipTest.ShipAi.cs`](../../../Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModuleOwnershipTest.ShipAi.cs)
- [`Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModulePageLayoutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModulePageLayoutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModuleRulesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CyborgModules/CyborgModuleRulesTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/CyborgModules/modules.yml`](../../../Resources/Prototypes/_WG/CyborgModules/modules.yml)

### Localization

- [`Resources/Locale/en-US/_WG/CyborgModules/cyborg-modules.ftl`](../../../Resources/Locale/en-US/_WG/CyborgModules/cyborg-modules.ftl)
- [`Resources/Locale/en-US/_WG/CyborgModules/modules.ftl`](../../../Resources/Locale/en-US/_WG/CyborgModules/modules.ftl)

## Non-modular edits

- [`Content.Client/Lobby/ClientPreferencesManager.cs`](../../../Content.Client/Lobby/ClientPreferencesManager.cs): the same for modules bought and sold
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
  - entries of their own beside the augments
  - entries of their own in the augment columns, which a round rollback covers
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs): modules sold pay for augments too, and modules are bought out of what is left
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs)
- [`Resources/Prototypes/Entities/Objects/Specific/Robotics/borg_modules.yml`](../../../Resources/Prototypes/Entities/Objects/Specific/Robotics/borg_modules.yml): any type can fit it

<!-- WOLFGATE-GENERATED END -->
