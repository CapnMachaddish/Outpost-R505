# Traders

Dialogue NPCs that front real game systems: a vending machine's stock, shipyard console listings, a used ship lot,
generator refuelling and parcel packing. A customer talks to the trader, picks from the dialogue menu and pays; the
trader opens a shop, shipyard or used ships window, or answers in speech. A trader behind a table can be reached
across it. Goods that aren't hand items, such as luggage tugs and trolleys, are set down on clear floor beside the
buyer rather than on the desk (`TraderShopSystem.Delivery.cs`), and go out in a parcel when there is none.

Entry points: `TraderSystem` (dialogue, barter zone, payment and receipts), the services `TraderShopSystem`,
`TraderShipyardSystem`, `TraderUsedShipsSystem`, `TraderRefuelSystem` and `TraderParcelSystem`, `TraderComponent` and
`TraderDialoguePrototype`, and the client `TraderBoundUserInterface` with its windows. Traders are defined in
`Resources/Prototypes/_WG/Traders`. `IdCardOwnerSystem` (stamps an ID card with its owner at spawn) and
`InteractionRangeBonusEvent` (reach across the table) exist for traders only.

Payment is cash on the counter first, then the customer's bank for the rest, with the bank charged before any cash
is taken. The shipyard dealer's hosted console counts the counter as its cash slot. An Ironman's account is frozen,
so only the cash pays for them: a short counter is refused and nothing is taken.

Every living trader wears a question mark status icon in the SSD indicator's spot (`TraderIconSystem`, client).
Station traders are invulnerable and rooted. A killable trader (the wanderers, `killable: true`) keeps the body
that dies and runs: the wound system ignores damage totals, so it only kills through blood, breath and the organs,
and `MakeInert` leaves those alone for him. He has an HTN (`WGTraderCompound`) that never fights, and numob runs it:
the `Traders` family (`Resources/Prototypes/_WG/Numob/mob_families.yml`, `always: true`) converts every HTN mob with a
`Trader` component and gives him `WGTraderBody` and `WGTraderWary` (`Resources/Prototypes/_WG/Traders/numob.yml`). He is
wary of monsters, and `TraderFleeSystem` spooks him at whoever hurts him: it notes them (`TraderFleeComponent`), ends
any conversation, refuses to trade with them again and startles his wary state (`MobWarySystem.Startle`), even at
someone of his own faction. Numob's morale flee state runs him off, he holds and watches, then walks back to his
stall. `TraderFleeSystem.Spook` is also how Cowardice runs him from a drawn gun.

The planet roadside traders add three services. `TraderVehicleRepairSystem` (the mechanic, `RepairVehicle`) quotes the
nearest damaged vehicle parked within 16 m by its missing integrity times a share of its appraised value, and makes
the frame and every fitted part whole once paid. `TraderGoodsPaymentComponent` (the innkeeper) lets goods on the
counter, organs here, pay at half their appraisal for whatever cash leaves, with the rest back as change.
`TraderDevourSystem` (the innkeeper again) picks anyone dead or downed within 12 m of his post (his numob leash home,
which moves with his grid); the Approach and Eat devour branches of `WGTraderCompound` walk him there and eat them
with his `Devourer`, he stays awake for it with no player near (`NPCStayAwakeEvent`), and he gives them all back up
when he dies.

`TraderShelfComponent` gives a shop shelves: as many of each item as its machines list, or `TraderShopComponent.MaxPerLine` where a machine has no end of it.
They run out, fill up again over `FillHours` and cost up to `Scarce` more the emptier they are, rounded up to a whole thaler, so a cheap item can go up by more than that. `TraderBuyerComponent` lets a trader buy: for the `SellGoods` action he makes an offer for the goods on the counter that fit one
of his `wants`, pays in cash, and gives less for each one he already has until he has used them up. An offer
stands while the customer thinks it over, and he takes nothing that holds something else. Neither is saved.

On a commanded ship (ShipCommand), the shop quotes each customer through its price rules (the Counter service):
the catalogue shows each line's quoted price, checkout charges the sum of the lines as shown and lists them so on the
receipt, goods are taxed at what they sold for and carry the ship's bargain mark when that is below the line's price,
so they resell for no more, and each sale is recorded as service use.

`TraderLitterSystem` clears what is left lying within 3 tiles of a trader: receipts, and the ID cards and PDAs of NPCs,
after `wg.traders.litter_time` (120 seconds, 0 is off). The time starts again whenever one is put down. An NPC's card
dropped anywhere else goes after `wg.traders.npc_card_time` (600 seconds, 0 is off) with no player within 16 tiles.
`TraderLitterComponent` marks these items when they are made: `PrintReceipt`, any mob dressed by a `Loadout` component,
and NPC crews in `WGCrewAccessSystem`. ID cards hold no money. Most of the cards at the used ship salesman come off sold
ships, since the shipyard puts every ID card, PDA and banknote aboard at the feet of whoever buys the ship. Kept are
cards stamped to a player, renamed, or that have held a ship deed, agent and syndicate cards, contract items, and PDAs
with anything added or an uplink balance. The marks are never saved with a map or ship.
A cyborg ID card nobody has used counts as an NPC's once the module it came with is gone.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Traders/IdCardOwnerSystem.cs`](IdCardOwnerSystem.cs)
- [`Content.Server/_WG/Traders/TraderBuyerSystem.cs`](TraderBuyerSystem.cs)
- [`Content.Server/_WG/Traders/TraderDevourSystem.cs`](TraderDevourSystem.cs)
- [`Content.Server/_WG/Traders/TraderEvents.cs`](TraderEvents.cs)
- [`Content.Server/_WG/Traders/TraderFleeComponent.cs`](TraderFleeComponent.cs)
- [`Content.Server/_WG/Traders/TraderFleeSystem.cs`](TraderFleeSystem.cs)
- [`Content.Server/_WG/Traders/TraderLitterComponent.cs`](TraderLitterComponent.cs)
- [`Content.Server/_WG/Traders/TraderLitterSystem.cs`](TraderLitterSystem.cs)
- [`Content.Server/_WG/Traders/TraderParcelSystem.cs`](TraderParcelSystem.cs)
- [`Content.Server/_WG/Traders/TraderRefuelSystem.cs`](TraderRefuelSystem.cs)
- [`Content.Server/_WG/Traders/TraderShipyardSystem.cs`](TraderShipyardSystem.cs)
- [`Content.Server/_WG/Traders/TraderShopSystem.cs`](TraderShopSystem.cs)
- [`Content.Server/_WG/Traders/TraderShopSystem.Delivery.cs`](TraderShopSystem.Delivery.cs)
- [`Content.Server/_WG/Traders/TraderShopSystem.Shelf.cs`](TraderShopSystem.Shelf.cs)
- [`Content.Server/_WG/Traders/TraderSystem.cs`](TraderSystem.cs)
- [`Content.Server/_WG/Traders/TraderUsedShipsSystem.cs`](TraderUsedShipsSystem.cs)
- [`Content.Server/_WG/Traders/TraderVehicleRepairSystem.cs`](TraderVehicleRepairSystem.cs)

### Shared

- [`Content.Shared/_WG/Traders/IdCardOwnerComponent.cs`](../../../Content.Shared/_WG/Traders/IdCardOwnerComponent.cs)
- [`Content.Shared/_WG/Traders/InteractionRangeBonusEvent.cs`](../../../Content.Shared/_WG/Traders/InteractionRangeBonusEvent.cs)
- [`Content.Shared/_WG/Traders/TraderBuyerComponent.cs`](../../../Content.Shared/_WG/Traders/TraderBuyerComponent.cs)
- [`Content.Shared/_WG/Traders/TraderComponent.cs`](../../../Content.Shared/_WG/Traders/TraderComponent.cs)
- [`Content.Shared/_WG/Traders/TraderCVars.cs`](../../../Content.Shared/_WG/Traders/TraderCVars.cs)
- [`Content.Shared/_WG/Traders/TraderDevourComponent.cs`](../../../Content.Shared/_WG/Traders/TraderDevourComponent.cs)
- [`Content.Shared/_WG/Traders/TraderDialoguePrototype.cs`](../../../Content.Shared/_WG/Traders/TraderDialoguePrototype.cs)
- [`Content.Shared/_WG/Traders/TraderGoodsPaymentComponent.cs`](../../../Content.Shared/_WG/Traders/TraderGoodsPaymentComponent.cs)
- [`Content.Shared/_WG/Traders/TraderParcelComponent.cs`](../../../Content.Shared/_WG/Traders/TraderParcelComponent.cs)
- [`Content.Shared/_WG/Traders/TraderReachSystem.cs`](../../../Content.Shared/_WG/Traders/TraderReachSystem.cs)
- [`Content.Shared/_WG/Traders/TraderRefuelComponent.cs`](../../../Content.Shared/_WG/Traders/TraderRefuelComponent.cs)
- [`Content.Shared/_WG/Traders/TraderShelfComponent.cs`](../../../Content.Shared/_WG/Traders/TraderShelfComponent.cs)
- [`Content.Shared/_WG/Traders/TraderShipyardComponent.cs`](../../../Content.Shared/_WG/Traders/TraderShipyardComponent.cs)
- [`Content.Shared/_WG/Traders/TraderShopComponent.cs`](../../../Content.Shared/_WG/Traders/TraderShopComponent.cs)
- [`Content.Shared/_WG/Traders/TraderUi.cs`](../../../Content.Shared/_WG/Traders/TraderUi.cs)
- [`Content.Shared/_WG/Traders/TraderUsedShipsComponent.cs`](../../../Content.Shared/_WG/Traders/TraderUsedShipsComponent.cs)
- [`Content.Shared/_WG/Traders/TraderVehicleRepairComponent.cs`](../../../Content.Shared/_WG/Traders/TraderVehicleRepairComponent.cs)

### Client

- [`Content.Client/_WG/Traders/TraderBoundUserInterface.cs`](../../../Content.Client/_WG/Traders/TraderBoundUserInterface.cs)
- [`Content.Client/_WG/Traders/TraderClickSystem.cs`](../../../Content.Client/_WG/Traders/TraderClickSystem.cs)
- [`Content.Client/_WG/Traders/TraderDialogueWindow.xaml`](../../../Content.Client/_WG/Traders/TraderDialogueWindow.xaml)
- [`Content.Client/_WG/Traders/TraderDialogueWindow.xaml.cs`](../../../Content.Client/_WG/Traders/TraderDialogueWindow.xaml.cs)
- [`Content.Client/_WG/Traders/TraderIconSystem.cs`](../../../Content.Client/_WG/Traders/TraderIconSystem.cs)
- [`Content.Client/_WG/Traders/TraderShopWindow.xaml`](../../../Content.Client/_WG/Traders/TraderShopWindow.xaml)
- [`Content.Client/_WG/Traders/TraderShopWindow.xaml.cs`](../../../Content.Client/_WG/Traders/TraderShopWindow.xaml.cs)
- [`Content.Client/_WG/Traders/TraderUsedShipsWindow.xaml`](../../../Content.Client/_WG/Traders/TraderUsedShipsWindow.xaml)
- [`Content.Client/_WG/Traders/TraderUsedShipsWindow.xaml.cs`](../../../Content.Client/_WG/Traders/TraderUsedShipsWindow.xaml.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Traders/TraderDamageTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/TraderDamageTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/TraderIronmanTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/TraderIronmanTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/TraderLitterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/TraderLitterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/TraderRoadsideServicesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/TraderRoadsideServicesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/TraderShelfTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/TraderShelfTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/TraderShipTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/TraderShipTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/TraderStockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/TraderStockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/TraderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/TraderTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/UsedShipListingReadyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/UsedShipListingReadyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/UsedShipRetaliationSaveTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/UsedShipRetaliationSaveTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/UsedShipSaveTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/UsedShipSaveTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/UsedShipUnsavableTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/UsedShipUnsavableTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Traders/VendingCashTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Traders/VendingCashTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Traders/astro_trader.yml`](../../../Resources/Prototypes/_WG/Traders/astro_trader.yml)
- [`Resources/Prototypes/_WG/Traders/base.yml`](../../../Resources/Prototypes/_WG/Traders/base.yml)
- [`Resources/Prototypes/_WG/Traders/Catalog/VendingMachines/Inventories/wolfgate.yml`](../../../Resources/Prototypes/_WG/Traders/Catalog/VendingMachines/Inventories/wolfgate.yml)
- [`Resources/Prototypes/_WG/Traders/clothes_trader.yml`](../../../Resources/Prototypes/_WG/Traders/clothes_trader.yml)
- [`Resources/Prototypes/_WG/Traders/Entities/Structures/Machines/vending_machines.yml`](../../../Resources/Prototypes/_WG/Traders/Entities/Structures/Machines/vending_machines.yml)
- [`Resources/Prototypes/_WG/Traders/exotic_flatpacks.yml`](../../../Resources/Prototypes/_WG/Traders/exotic_flatpacks.yml)
- [`Resources/Prototypes/_WG/Traders/flatpack_trader.yml`](../../../Resources/Prototypes/_WG/Traders/flatpack_trader.yml)
- [`Resources/Prototypes/_WG/Traders/fuel_technician.yml`](../../../Resources/Prototypes/_WG/Traders/fuel_technician.yml)
- [`Resources/Prototypes/_WG/Traders/htn.yml`](../../../Resources/Prototypes/_WG/Traders/htn.yml)
- [`Resources/Prototypes/_WG/Traders/numob.yml`](../../../Resources/Prototypes/_WG/Traders/numob.yml)
- [`Resources/Prototypes/_WG/Traders/numob_family.yml`](../../../Resources/Prototypes/_WG/Traders/numob_family.yml)
- [`Resources/Prototypes/_WG/Traders/parcel.yml`](../../../Resources/Prototypes/_WG/Traders/parcel.yml)
- [`Resources/Prototypes/_WG/Traders/salvage_trader.yml`](../../../Resources/Prototypes/_WG/Traders/salvage_trader.yml)
- [`Resources/Prototypes/_WG/Traders/shipyard_dealer.yml`](../../../Resources/Prototypes/_WG/Traders/shipyard_dealer.yml)
- [`Resources/Prototypes/_WG/Traders/status_icons.yml`](../../../Resources/Prototypes/_WG/Traders/status_icons.yml)
- [`Resources/Prototypes/_WG/Traders/tools_trader.yml`](../../../Resources/Prototypes/_WG/Traders/tools_trader.yml)
- [`Resources/Prototypes/_WG/Traders/used_ship_salesman.yml`](../../../Resources/Prototypes/_WG/Traders/used_ship_salesman.yml)
- [`Resources/Prototypes/_WG/Traders/wandering_trader.yml`](../../../Resources/Prototypes/_WG/Traders/wandering_trader.yml)
- [`Resources/Prototypes/_WG/Traders/wolfgate_trader.yml`](../../../Resources/Prototypes/_WG/Traders/wolfgate_trader.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Traders/traders-cc.ftl`](../../../Resources/Locale/en-US/_WG/Traders/traders-cc.ftl)
- [`Resources/Locale/en-US/_WG/Traders/traders.ftl`](../../../Resources/Locale/en-US/_WG/Traders/traders.ftl)

### Textures

- [`Resources/Textures/_WG/Traders/barter_zone.rsi/`](../../../Resources/Textures/_WG/Traders/barter_zone.rsi/)
- [`Resources/Textures/_WG/Traders/trader_mark.rsi/`](../../../Resources/Textures/_WG/Traders/trader_mark.rsi/)

## Non-modular edits

- [`Content.Client/_NF/Shipyard/BUI/ShipyardConsoleBoundUserInterface.cs`](../../../Content.Client/_NF/Shipyard/BUI/ShipyardConsoleBoundUserInterface.cs): an NPC dealer only sells; the card is theirs to hold and the server refuses both buttons.
- [`Content.Client/_NF/Shipyard/UI/ShipyardConsoleMenu.xaml.cs`](../../../Content.Client/_NF/Shipyard/UI/ShipyardConsoleMenu.xaml.cs): an NPC dealer only sells ships; the server refuses these two anyway.
- [`Content.IntegrationTests/Tests/PrototypeSaveTest.cs`](../../../Content.IntegrationTests/Tests/PrototypeSaveTest.cs): traders are skipped; they are humanoids kept savable so mappers can place them
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs)
  - a hosting trader's counter is the cash slot
  - the cash share comes off a hosting trader's counter
  - a trader hosting this console may refuse to buy ships back.
  - a trader hosting this console pays the cash out on its counter
  - a trader hosting this console has no ActivatableUI, so check the key that was opened.
  - hosting traders read back why a sale was refused
  - a trader hosting this console has no ActivatableUI, so fall back to whichever shipyard key is open on it.
  - shipyard key lookup for trader-hosted consoles
  - a trader hosting this console may refuse to touch an existing deed.
- [`Content.Server/KillTracking/KillTrackerComponent.cs`](../../KillTracking/KillTrackerComponent.cs): not saved; its class keys can't be YAML keys, so it failed the ship copy
- [`Content.Server/NPC/Components/NPCRetaliationComponent.cs`](../../NPC/Components/NPCRetaliationComponent.cs): not saved; missing attackers collide as "invalid" keys and fail the ship copy
- [`Content.Server/NPC/HTN/HTNSystem.cs`](../../NPC/HTN/HTNSystem.cs)
  - one broken NPC must not take the whole update loop down with it.
  - NPCs from a loaded grid need their blackboard Owner set on startup
- [`Content.Shared/_Shitmed/Body/Part/BodyPartAppearanceComponent.cs`](../../../Content.Shared/_Shitmed/Body/Part/BodyPartAppearanceComponent.cs): saved as layerType; "type" is the key the save uses for the component itself, so it failed
- [`Content.Shared/Interaction/SharedInteractionSystem.cs`](../../../Content.Shared/Interaction/SharedInteractionSystem.cs): let the target extend the reach range (e.g. traders trading across a table)
- [`Resources/Maps/_Mono/Outpost/caelestinus_central.yml`](../../../Resources/Maps/_Mono/Outpost/caelestinus_central.yml): NPC traders, ATMs, deposit consoles and vents placed on the Central Command map.

<!-- WOLFGATE-GENERATED END -->
