# ShipAi

Playing the AI of your own ship. In [Crew Setup](../RoundSetup/README.md) the leader of a Ship crew can take the job
Ship AI (`WGShipAi`). They are offered only ships with an AI core, buy one with their character's money and wake up in
its core as the owner. Others join in their usual jobs. The job asks for 50 hours of play, as the vessel AI's ghost
role does, and a job ban on the station AI bars it too.

- **Ships**: a vessel whose map has an AI core carries the tag `WGAiVessel`. A new one needs the tag, and the cyborg
  described in the [Cyborgs](../Cyborgs/README.md) module, since an AI alone can't refuel or trade.
  `AiShipTagMatchesTheMaps` checks the tag against the maps.
- **Waking up** (`WGShipScenarioSystem.ShipAi.cs` in RoundSetup): the brain waiting in the core is deleted and the
  player's own (`WGShipAiBrain`) goes in, in the tick that loads the hull, so no ghost can take the core first. That the
  core is free is checked before anyone pays, and a launch that fails later refunds everyone and deletes the hull.
- **Leaving**: `WGShipAiBrain` has no ghost role, so a core whose player ghosted stays empty for the rest of the round.
  A player who only disconnects keeps it.
- **A crew looking for an AI**: a leader who isn't the AI can add one Ship AI opening once their ship has a core nobody has
  played. The core is kept from ghosts while the opening is up (`WGAiCoreReserved`) and offered to them again as soon as it
  is removed, the crew ends or the leader changes ship; `WGRoundSetupSystem.SyncShipAi` settles all of it. An opening
  whose core is gone is closed. The AI who takes it joins the leader's ship, so it has the Vessel laws and no deed.
- **Laws**: an AI that owns its ship has none. The laws window says so. A law board used aboard gives it some, as it
  does any AI. The leader of a company's hangar crew can be the AI too, on the same terms.
- **Deed**: the ship's deed is on an ID card kept in the core (`WGAiDeedCard`, `WGAiDeedSystem`), which counts as the
  AI's own wherever a worn card would: the ship's lock, the access tab, the crew ship page. The AI has no hand to swipe
  it with, so the helm's lock verb works without a swipe. A cyborg the AI drives opens the ship's doors with that card,
  and once it has its own ID card out, it can lock the helm and edit the ship's access as well
  (`WGShipAccessServerSystem.OwnerKeys`, read again every two seconds).
- **Copies**: the card is made once, when the AI buys the ship, and nothing copies it while it is in the core: a records
  console refuses a deed that is kept there. Once it has dropped it can be copied like any other deed. Its prototype isn't
  saved, so a copied or saved ship comes without it. An ID reissue for the buyer neither voids it nor moves its deed, even
  once the card is gone (`WGAiBoughtShip` on the hull). An intellicard takes the AI and leaves the card: an AI on an
  intellicard doesn't own the ship, and an AI put into the core does.
- **Naming the ship** (`WGAiShipNameSystem`): the Ship Systems window of an AI that owns its ship renames it, by the rules
  of a shipyard console: up to 30 characters, free, logged, with the ship's number kept. Deeds, records, the radar and the
  station list follow.
- **Losing the core**: a core that is destroyed ([AiCores](../AiCores/README.md)) or deleted while its ship lives leaves
  the card where it stood. Whoever holds it owns the ship by the rules of any deed card. Nothing takes the card out of a
  whole core. A core with a deed in it can be unwrenched and carried off once its AI lets go of the floor, and keeps the card ([AiCoreCell](../AiCoreCell/README.md)).
- **Selling up** (`WGAiSellUpSystem`): from the helm's Sell Ship verb, docked at a station whose shipyard would buy
  the ship from a person with the AI's card and company, and with nobody else aboard. That is a console that is on and
  lets them in, or a used ship salesman (`TraderUsedShips`), who asks for neither access nor company but turns away
  whoever he wouldn't deal with (`TraderSystem.Serves`). A new ship dealer buys nothing. The best price wins. Only the AI of the player who bought the ship can:
  any other AI put into the core flies it and runs it, but can't sell it. A company's hangar ship can't be sold, and a
  shipyard that would refuse something aboard makes no offer. The sale is the console's own, run on a hidden stand-in
  (`WGShipAiSaleHost`) through `ShipyardSystem.TryHostedSell` with the console's listing or the one the salesman buys
  under, so its price, tax, refusals and radio notice are the same. A refusal puts the card back in the core. A sale uses the card up, pays once into the character's account and
  ends the AI's round as cryo would, end of shift survey (module Feedback) and all. However it is sold, a ship gets back the brain its core is made with if the core is
  empty or its AI was a player's own, so the used lot doesn't resell a core nobody can play. A player gets one quote and one
  attempt every two seconds; the window shows the last answer meanwhile, and one that said no asks again by itself. While
  the bank takes no deposits (`mono.deposit.enabled`), an AI's sale is refused and it keeps the ship.
- **At the end of the shift** the same AI also gets the shift-end panel, with the ship's sale and nothing else on it
  (`TryShiftEndSell`). It sells from anywhere by the rules of any owner's sale there: everyone else aboard is moved to the
  main station first. An AI out in its cyborg returns to its core to be paid.
- **When someone else sells the ship** from the panel, an AI in its core becomes a ghost at the station (`GhostAi`). A
  console refuses such a ship, as it does any ship with someone aboard. An AI that is out in a cyborg stays in it as a
  plain cyborg after either sale, as it does when its core is destroyed (`WGAiCoreLossSystem.LetGo`), and the panel moves
  the cyborg to the station if it was aboard. A sold hull waits some ticks to be taken apart, and nothing sells it
  again meanwhile (`WGHullRetireSystem.IsRetiring`).

Entry points: `WGShipAiRules` (the job and the tag), `WGAiDeedSystem` and `WGAiDeedServerSystem` (the card),
`WGAiSellUpSystem` (the sale), and the `ShipAi` partials of `WGRoundSetupSystem` and `WGShipScenarioSystem`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/ShipAi/ShipyardSystem.ShipAi.cs`](ShipyardSystem.ShipAi.cs)
- [`Content.Server/_WG/ShipAi/WGAiBoughtShipComponent.cs`](WGAiBoughtShipComponent.cs)
- [`Content.Server/_WG/ShipAi/WGAiCoreReservedComponent.cs`](WGAiCoreReservedComponent.cs)
- [`Content.Server/_WG/ShipAi/WGAiDeedCoreComponent.cs`](WGAiDeedCoreComponent.cs)
- [`Content.Server/_WG/ShipAi/WGAiDeedServerSystem.cs`](WGAiDeedServerSystem.cs)
- [`Content.Server/_WG/ShipAi/WGAiOwnedShipSystem.cs`](WGAiOwnedShipSystem.cs)
- [`Content.Server/_WG/ShipAi/WGAiSellUpEui.cs`](WGAiSellUpEui.cs)
- [`Content.Server/_WG/ShipAi/WGAiSellUpSystem.cs`](WGAiSellUpSystem.cs)
- [`Content.Server/_WG/ShipAi/WGAiShipNameSystem.cs`](WGAiShipNameSystem.cs)

### Shared

- [`Content.Shared/_WG/ShipAi/WGAiDeedCardComponent.cs`](../../../Content.Shared/_WG/ShipAi/WGAiDeedCardComponent.cs)
- [`Content.Shared/_WG/ShipAi/WGAiDeedSystem.cs`](../../../Content.Shared/_WG/ShipAi/WGAiDeedSystem.cs)
- [`Content.Shared/_WG/ShipAi/WGAiOwnedShipComponent.cs`](../../../Content.Shared/_WG/ShipAi/WGAiOwnedShipComponent.cs)
- [`Content.Shared/_WG/ShipAi/WGAiSellUpEuiState.cs`](../../../Content.Shared/_WG/ShipAi/WGAiSellUpEuiState.cs)
- [`Content.Shared/_WG/ShipAi/WGShipAiBrainComponent.cs`](../../../Content.Shared/_WG/ShipAi/WGShipAiBrainComponent.cs)
- [`Content.Shared/_WG/ShipAi/WGShipAiRules.cs`](../../../Content.Shared/_WG/ShipAi/WGShipAiRules.cs)

### Client

- [`Content.Client/_WG/ShipAi/WGAiSellUpEui.cs`](../../../Content.Client/_WG/ShipAi/WGAiSellUpEui.cs)
- [`Content.Client/_WG/ShipAi/WGAiSellUpWindow.cs`](../../../Content.Client/_WG/ShipAi/WGAiSellUpWindow.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/ShipAi/WGAiDeedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ShipAi/WGAiDeedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/ShipAi/WGAiSellUpTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ShipAi/WGAiSellUpTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/ShipAi/deed_card.yml`](../../../Resources/Prototypes/_WG/ShipAi/deed_card.yml)
- [`Resources/Prototypes/_WG/ShipAi/sale.yml`](../../../Resources/Prototypes/_WG/ShipAi/sale.yml)
- [`Resources/Prototypes/_WG/ShipAi/ship_ai.yml`](../../../Resources/Prototypes/_WG/ShipAi/ship_ai.yml)

### Localization

- [`Resources/Locale/en-US/_WG/ShipAi/ship-ai.ftl`](../../../Resources/Locale/en-US/_WG/ShipAi/ship-ai.ftl)

## Non-modular edits

- [`Content.Client/Silicons/Laws/Ui/SiliconLawMenu.xaml.cs`](../../../Content.Client/Silicons/Laws/Ui/SiliconLawMenu.xaml.cs): an AI that owns its ship has none, which looked like a window that failed to load
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs)
  - an AI selling its ship is told what it got
  - an AI selling its own ship is aboard it
- [`Content.Server/_NF/ShuttleRecords/ShuttleRecordsSystem.Console.cs`](../../_NF/ShuttleRecords/ShuttleRecordsSystem.Console.cs): a deed kept in an AI's core isn't copied; one that dropped out of it is, like any other
- [`Content.Server/Silicons/Laws/SiliconLawSystem.cs`](../../Silicons/Laws/SiliconLawSystem.cs)
  - split out, so that an open window follows a change of laws
  - was args.Entity, the same one
  - an open window shows the new laws
  - a silent change still shows in an open window
- [`Resources/Prototypes/_Mono/Shipyard/TSF/luda.yml`](../../../Resources/Prototypes/_Mono/Shipyard/TSF/luda.yml): has an AI core
- [`Resources/Prototypes/Roles/Jobs/departments.yml`](../../../Resources/Prototypes/Roles/Jobs/departments.yml): a department ban covers the ship AI job

<!-- WOLFGATE-GENERATED END -->
