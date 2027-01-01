# SafetyDepositBox

Safety deposit boxes, ported from Wayfarer and inherited through upstream Monolith (#4424). A console sells small,
medium and large boxes paid from the player's bank accounts, keeps a deposited box between rounds and hands it back
on withdrawal. A lost box can be reclaimed: its record gets a new ID and a new empty box is spawned. Items that have
been in a box say so on examine.

Entry points: `SafetyDepositBoxSystem` (purchase, deposit, withdraw, reclaim), `SafetyDepositConsoleComponent` and
`SafetyDepositBoxComponent`, `SafetyDepositStoredSystem` (examine text), and `SafetyDepositConsoleWindow`.

## Wolfgate changes

The C# under `Content.Server/_WG/SafetyDepositBox`, `Content.Client/_WG/SafetyDepositBox` and
`Content.Shared/_WG/SafetyDepositBox` is upstream Monolith's, at the same paths. It sits under `_WG`, so these edits
carry no markers; check them on an upstream merge:

- `SafetyDepositBoxSystem.cs`: hard-coded popups converted to Fluent.
- If an item or its contents fail to serialize, the deposit stops before the box moves or the database changes.
  The console names the affected item so the player can remove it and retry.
- `SafetyDepositConsoleWindow.xaml.cs`: the unnamed box label uses `safety-deposit-console-box-unnamed`.
- `SafetyDepositBoxSystem.Rename.cs` and `SafetyDepositConsoleWindow.Rename.cs` are Wolfgate's own: the pen in a stored box's
  row renames it, 50 characters at most, and an empty name brings the default one back. It writes the same nickname a hand
  label leaves on deposit, so the box comes out with that label. A box that is out can't be renamed at the console.
- The locale moved from `Resources/Locale/en-US/_WG/` into `Resources/Locale/en-US/_WG/SafetyDepositBox/`, and the
  prototype, the `SafetyDepositBox` tag and the textures moved from the `_WG` roots into `SafetyDepositBox` module
  folders.
- A stored item that fails to load keeps its database row unchanged, and the rest of the box comes out
  (`SafetyDepositBoxSystem.Loading.cs`). The log has the item's data, box and row, and the player is told how many
  items stayed stored. Blank rows, which nothing can come out of, are kept and logged but not counted in that message.
  So a box that is out may still have rows; a deposit adds to them, a reclaim moves them to the new box, and the next
  withdrawal tries them again.
- `WithdrawBoxAsync` fills the box first and holds it in null space until `WithdrawSafetyDepositBoxItems` has deleted
  the rows that loaded and marked the box as out, in one save. If that fails, the box is deleted and the database still
  has everything. A box already out gives up nothing, a stored box takes no second deposit
  (`DepositSafetyDepositBoxItems` throws and the player gets the box back), and `_pendingBoxes` allows one operation on
  a box at a time.
- `SafetyDepositBoxSystem.cs`: in `WithdrawBoxAsync`, a stored item the box no longer takes (blacklist, size) goes to
  `DropRefusedItem` where upstream deleted it, and the popup comes from `WithdrawPopup`, which counts those items.
- `SafetyDepositBoxSystem.Refused.cs` is Wolfgate's own: `DropRefusedItem` puts a refused item down at the box, and
  `WithdrawPopup` tells the player.
- `SafetyDepositBoxSystem.Timers.cs` is Wolfgate's own: `ClearSavedCooldowns`, called in `WithdrawBoxAsync`, ends the
  `UseDelay` cooldowns an item was saved with, which held the old round's clock.
- `SafetyDepositBoxSystem.cs`: `OnPurchase` calls `BankSystem.RefreshBalance` (`BankSystem.Refresh.cs`, Wolfgate's own)
  after charging. The charge goes through the session, which leaves the bank component and the ATM showing the old
  balance. The bank is spent before savings (the Savings module changed the order in `BankSystem.TryBankWithdraw`).
- Box sizes are three times upstream's: small 4x3 up to Normal items, medium 6x4 and large 9x4 up to Huge, so armour
  vests and hardsuits fit. Job backpacks, satchels and messenger bags (7x4) fit only the large box, and job duffels
  (8x6) fit none. Storage refuses a bag that holds items as big as its own limit, so the medium and large boxes'
  storage takes Ginormous and the allow list's `maxItemSize` keeps single items to Huge. A box's item size matches its
  storage (`StorageSizeArbitrageTest`), so those two are Ginormous.
- Hardsuits are Huge (4x4) where upstream's base made them Ginormous (6x6), which no box's grid or allow list took;
  the RD hardsuit lost its 5x5 shape for the same reason. They now also fit any bag that takes Huge items.
- `SafetyDepositAllowListComponent` and `SafetyDepositAllowListSystem` are Wolfgate's own. The storage blacklist
  no longer refuses storage, containers or solutions, so bags, boxes, guns, powered tools, food and drink go in.
  Currency, contraband and machine parts moved to the box's `restricted` list, which refuses them unless the allow
  list names them: thalers by stack type, tier 1 faction suits and webbing by prototype, and the rest by `allowances`
  (faction weapons up to tier 3 and armour up to tier 2 by contraband severity, tier 1 faction gear, power cells, tier 1 and 2
  stock parts by exact prototype). An allowance naming severities takes only contraband of them; one naming none takes
  no contraband. An allowance with a `limit` lets in that many items, stacks counted, across the whole box. `refused`
  groups name launchers, bluespace storage, nuclear delivery beacons, warhead keys, dead-man switches, built-in, mech,
  magic and admin items, abstract bases included, and refuse everything inheriting from them whatever else lets them
  in. An item's solutions may hold the `reagents` (welding fuel) and `reagentGroups` (food and drink) freely, the
  `reagentLimits` groups (medicine) past what it spawns with up to a total across the box, and other reagents only up
  to what its prototype spawns with.
  Headsets, handheld radios, radio microphones, radio jammers, living things, minds, plant analyzers, seeds, emags, body parts, organs and machine parts in raw form (boards,
  electronics, reactor parts, mech equipment, vehicle hardpoints) joined the blacklist or the
  restricted list.
- Cyborg modules are `restricted`, and each is classed by name: civilian ones in the `safety-deposit-allowed-borg-modules`
  allowance, by exact prototype, and weapon, munitions, military and faction ones in the
  `safety-deposit-refused-borg-modules` group. No other allowance lets a module in, so an unclassed one is refused, and
  `EveryModuleIsClassedTest` fails until it is in one of the two. A module is stored whole. Its tools have to be ones its
  prototype lists, and each hand empty or holding the unused item it came with (`IsModuleAsIssued`): taking something out
  of a hand would leave the module to be topped up later. The reagents in its tools count as the module's own, and what is in
  its bags is held to the same rules as in any other bag. Stacks, empty hands and spent tools come back as they were stored.
- `SafetyDepositAllowListSystem.FindRefused`, called by `EjectNestedRefused` on deposit, holds everything in the box,
  however deep, to the blacklist, the allow list and the limits, and hands back what fails. Stored items count first,
  so what goes over a limit comes out of the bags. A hardsuit's helmet is exempt, as it belongs to the suit. Inserting
  counts the same way, against what the box already holds, and an item with something refused inside stays out
  (`FindRefusedInside`); the popup names it, through `WGStorageRefusedEvent`. What a deposit takes out goes to the player's
  hands or the floor, never to another container on the way (`TakeOut`), and the box is checked again before it is saved.
- On withdrawal `TakeOutRefusedInside` takes what the box no longer takes out of the loaded items and leaves it at the box
  like a refused item, so an item inside another is never lost and can't go back in.
- Rollback: covered. Boxes and their items are in the panel's round snapshot, and nothing new is saved.
- A client doesn't run the insert check while it applies server state: the server has already decided, and what is in the
  box may have arrived without its solutions' contents. For the same reason `SharedStorageSystem` doesn't throw an item
  out of a bag it finds no room in then; its place comes with the storage's state. `SafetyDepositStateTest` covers both.
- `SafetyDepositBoxSystem.Layout.cs` is Wolfgate's own. On deposit each item is saved with its place in the grid
  (`SafetyDepositSlotComponent`, removed again once saved); on withdrawal `PutBackStoredItems` puts each back in that
  place, then anything without one largest first. Upstream filled the box first-fit in saved order, so small items
  could take the room a suit or bag had, and it was dropped as refused.
- Unopened drone blackbox recorders and rogue unit bundles (`RogueSiliconGiftBox`) are refused: they hold the stock
  parts, boards and flatpacks the box refuses.
- The guidebook lists the refused and allowed items from the box prototype (`SafetyDepositRefusedEmbed`,
  `List="Allowed"`). The implant string's key now matches its component, `SubdermalImplant`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/SafetyDepositBox/BankSystem.Refresh.cs`](BankSystem.Refresh.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositBoxSystem.cs`](SafetyDepositBoxSystem.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositBoxSystem.Devices.cs`](SafetyDepositBoxSystem.Devices.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositBoxSystem.Hands.cs`](SafetyDepositBoxSystem.Hands.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositBoxSystem.Layout.cs`](SafetyDepositBoxSystem.Layout.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositBoxSystem.Loading.cs`](SafetyDepositBoxSystem.Loading.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositBoxSystem.Refused.cs`](SafetyDepositBoxSystem.Refused.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositBoxSystem.Rename.cs`](SafetyDepositBoxSystem.Rename.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositBoxSystem.Timers.cs`](SafetyDepositBoxSystem.Timers.cs)
- [`Content.Server/_WG/SafetyDepositBox/SafetyDepositSlotComponent.cs`](SafetyDepositSlotComponent.cs)

### Shared

- [`Content.Shared/_WG/SafetyDepositBox/BUI/SafetyDepositConsoleState.cs`](../../../Content.Shared/_WG/SafetyDepositBox/BUI/SafetyDepositConsoleState.cs)
- [`Content.Shared/_WG/SafetyDepositBox/BUI/SafetyDepositConsoleUiKey.cs`](../../../Content.Shared/_WG/SafetyDepositBox/BUI/SafetyDepositConsoleUiKey.cs)
- [`Content.Shared/_WG/SafetyDepositBox/Components/SafetyDepositAllowListComponent.cs`](../../../Content.Shared/_WG/SafetyDepositBox/Components/SafetyDepositAllowListComponent.cs)
- [`Content.Shared/_WG/SafetyDepositBox/Components/SafetyDepositBoxComponent.cs`](../../../Content.Shared/_WG/SafetyDepositBox/Components/SafetyDepositBoxComponent.cs)
- [`Content.Shared/_WG/SafetyDepositBox/Components/SafetyDepositConsoleComponent.cs`](../../../Content.Shared/_WG/SafetyDepositBox/Components/SafetyDepositConsoleComponent.cs)
- [`Content.Shared/_WG/SafetyDepositBox/Components/SafetyDepositStoredComponent.cs`](../../../Content.Shared/_WG/SafetyDepositBox/Components/SafetyDepositStoredComponent.cs)
- [`Content.Shared/_WG/SafetyDepositBox/Events/SafetyDepositMessages.cs`](../../../Content.Shared/_WG/SafetyDepositBox/Events/SafetyDepositMessages.cs)
- [`Content.Shared/_WG/SafetyDepositBox/SafetyDepositAllowListSystem.cs`](../../../Content.Shared/_WG/SafetyDepositBox/SafetyDepositAllowListSystem.cs)
- [`Content.Shared/_WG/SafetyDepositBox/SafetyDepositAllowListSystem.Modules.cs`](../../../Content.Shared/_WG/SafetyDepositBox/SafetyDepositAllowListSystem.Modules.cs)
- [`Content.Shared/_WG/SafetyDepositBox/SafetyDepositStoredSystem.cs`](../../../Content.Shared/_WG/SafetyDepositBox/SafetyDepositStoredSystem.cs)
- [`Content.Shared/_WG/SafetyDepositBox/SharedStorageSystem.Refused.cs`](../../../Content.Shared/_WG/SafetyDepositBox/SharedStorageSystem.Refused.cs)
- [`Content.Shared/_WG/SafetyDepositBox/WGStorageRefusedEvent.cs`](../../../Content.Shared/_WG/SafetyDepositBox/WGStorageRefusedEvent.cs)

### Client

- [`Content.Client/_WG/SafetyDepositBox/SafetyDepositConsoleBoundUserInterface.cs`](../../../Content.Client/_WG/SafetyDepositBox/SafetyDepositConsoleBoundUserInterface.cs)
- [`Content.Client/_WG/SafetyDepositBox/SafetyDepositConsoleWindow.Rename.cs`](../../../Content.Client/_WG/SafetyDepositBox/SafetyDepositConsoleWindow.Rename.cs)
- [`Content.Client/_WG/SafetyDepositBox/SafetyDepositConsoleWindow.xaml`](../../../Content.Client/_WG/SafetyDepositBox/SafetyDepositConsoleWindow.xaml)
- [`Content.Client/_WG/SafetyDepositBox/SafetyDepositConsoleWindow.xaml.cs`](../../../Content.Client/_WG/SafetyDepositBox/SafetyDepositConsoleWindow.xaml.cs)
- [`Content.Client/_WG/SafetyDepositBox/SafetyDepositPurchaseConfirmWindow.xaml`](../../../Content.Client/_WG/SafetyDepositBox/SafetyDepositPurchaseConfirmWindow.xaml)
- [`Content.Client/_WG/SafetyDepositBox/SafetyDepositPurchaseConfirmWindow.xaml.cs`](../../../Content.Client/_WG/SafetyDepositBox/SafetyDepositPurchaseConfirmWindow.xaml.cs)
- [`Content.Client/_WG/SafetyDepositBox/SafetyDepositRefusedEmbed.cs`](../../../Content.Client/_WG/SafetyDepositBox/SafetyDepositRefusedEmbed.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositAllowListTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositAllowListTest.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBorgModuleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBorgModuleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxDamoclesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxDamoclesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxPurchaseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxPurchaseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.Contents.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.Contents.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.Cyborgs.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.Cyborgs.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.Modules.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.Modules.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.Rename.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositBoxWithdrawTest.Rename.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositRenameWindowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositRenameWindowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositStateTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafetyDepositBox/SafetyDepositStateTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/SafetyDepositBox/Entities/Structures/Machines/safety_deposit_box.yml`](../../../Resources/Prototypes/_WG/SafetyDepositBox/Entities/Structures/Machines/safety_deposit_box.yml)
- [`Resources/Prototypes/_WG/SafetyDepositBox/tags.yml`](../../../Resources/Prototypes/_WG/SafetyDepositBox/tags.yml)

### Localization

- [`Resources/Locale/en-US/_WG/SafetyDepositBox/safety-deposit-box.ftl`](../../../Resources/Locale/en-US/_WG/SafetyDepositBox/safety-deposit-box.ftl)

### Textures

- [`Resources/Textures/_WG/SafetyDepositBox/Objects/Economy/depositboxlarge.rsi/`](../../../Resources/Textures/_WG/SafetyDepositBox/Objects/Economy/depositboxlarge.rsi/)
- [`Resources/Textures/_WG/SafetyDepositBox/Objects/Economy/depositboxmedium.rsi/`](../../../Resources/Textures/_WG/SafetyDepositBox/Objects/Economy/depositboxmedium.rsi/)
- [`Resources/Textures/_WG/SafetyDepositBox/Objects/Economy/depositboxsmall.rsi/`](../../../Resources/Textures/_WG/SafetyDepositBox/Objects/Economy/depositboxsmall.rsi/)
- [`Resources/Textures/_WG/SafetyDepositBox/Structures/Machines/atm/depositatm.rsi/`](../../../Resources/Textures/_WG/SafetyDepositBox/Structures/Machines/atm/depositatm.rsi/)

## Non-modular edits

- [`Content.Client/UserInterface/Systems/Storage/Controls/StorageWindow.cs`](../../../Content.Client/UserInterface/Systems/Storage/Controls/StorageWindow.cs): a deposit box names what it refuses inside the held item
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
  - the caller deletes the box once this returns, so it throws if nothing is saved
  - a withdrawal takes only the rows that loaded, and a reclaim keeps the rest
- [`Content.Server/Database/ServerDbManager.cs`](../../Database/ServerDbManager.cs): a withdrawal takes only the rows that loaded, and a reclaim keeps the rest
- [`Content.Server/Power/EntitySystems/BatterySystem.cs`](../../Power/EntitySystems/BatterySystem.cs)
  - a stored item keeps the clock of the round it was saved in, so a wait longer than its own pause is stale
  - a wait longer than the item's own pause is from an old round's clock, so it is replaced
- [`Content.Shared/Chemistry/EntitySystems/SharedSolutionContainerSystem.cs`](../../../Content.Shared/Chemistry/EntitySystems/SharedSolutionContainerSystem.cs)
  - on a client a new solution can be in its slot before its state is applied
  - was Comp\<SolutionComponent>(solutionId), which threw
- [`Content.Shared/Storage/EntitySystems/SharedStorageSystem.cs`](../../../Content.Shared/Storage/EntitySystems/SharedStorageSystem.cs)
  - the server already placed it, and its position comes with the storage's state
  - a deposit box names what it refuses inside the item
- [`Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Pistols/pistol.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Weapons/Guns/Pistols/pistol.yml): the Godfather's exclusive sidearm can't be banked
- [`Resources/Prototypes/Entities/Clothing/OuterClothing/base_clothingouter.yml`](../../../Resources/Prototypes/Entities/Clothing/OuterClothing/base_clothingouter.yml): was Ginormous; a hardsuit fits a medium or large deposit box
- [`Resources/Prototypes/Entities/Clothing/OuterClothing/hardsuits.yml`](../../../Resources/Prototypes/Entities/Clothing/OuterClothing/hardsuits.yml): the default 4x4 Huge shape, so the suit fits a deposit box like the rest
- [`Resources/ServerInfo/_NF/Guidebook/SafetyDepositBox.md`](../../../Resources/ServerInfo/_NF/Guidebook/SafetyDepositBox.md)
  - how to name a box
  - which bags fit which box

<!-- WOLFGATE-GENERATED END -->
