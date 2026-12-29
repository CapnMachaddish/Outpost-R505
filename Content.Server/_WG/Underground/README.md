# Underground

The Filthy Grail, a hidden cantina in space with its own jobs, market and contracts.

The Filthy Grail is a hidden cantina in the Outer Cloud. Vagrants and Mercenaries (`IsIndependent`) can visit the bar, find work through the Fixer and spend telecrystals at the market. The station keeps its neutral Reaver flag. Visiting does not enlist a character or put a bounty on them.

Ask Reeva at Central's salvage stall for directions or take Mara Vale's delivery job, Last Orders, from the public board. Mara sells drinks and reports live shortages, inbound freight and the current drop. Ellis Rook offers work beside the ledger and sells a travelling case for 12 TC at 750 standing. The ledger, the traders and the introductory delivery give both jobs market access for this round.

A `TelecomServerFilledSyndicate` in the Grail's server room (`Resources/Maps/_Mono/POI/underground.yml`, -18.5, 2.5) carries the Underground radio channel for the whole sector. #1160 removed it, and the channel went silent. That may have been intentional: nothing documents whether it was. It was put back as a fix for report 2878.

## Last Orders and access

The active contract on the PDA shows the parcel's location while it is at the pickup station. Once the parcel leaves, the same field shows the centre of the Grail. The station stays unlabelled on radar.

The shipyard requires Rook standing for the Excelsior (250), Bluefin (750), Mudskipper (1750) and Lurker (3500). The shipyard shows each viewer their own standing and the required rank. Locked ships can still be previewed. Contractor hull rules apply before payment, including used hulls with a known design and Grail voucher redemptions. Those hulls stay on the Syndicate shipyard list and have no faction access requirement. Their airlocks use ordinary ship access, including after repairs. Buying one grants no Underground ID access or Godfather privileges. The Grail has no faction requisitions or command console. The standard Codespeak translator listing costs 10 TC and is open to all buyers.

The cargo bay's order console (`WGComputerCargoOrdersHollow`) is linked to the telepad. Anyone can order from the public `market` list with their own money. Ten percent of the price goes to the black market account, as at the Grail's shipyard. Upstream's `ComputerCargoOrdersUnderground` isn't used: it needs Underground ID access, which no player role has, and sells supply crates for an UndergroundVend the Grail no longer has.

## Blackwire

Rook sells a skimmer for 5 TC at Trusted standing. A Vagrant or Mercenary activates it with another crew's issued PDA in the other hand. That read takes 30 seconds. Alternatively, using the skimmer on a fully cuffed player warns them immediately. A successful 10-second scan alerts on-duty Judges and the Overseer to the approximate location. The reader can move during the next 30 seconds of processing but must keep the skimmer in the active hand.

Both methods recheck the account before consuming the reader, raising Customs heat and creating a transferable token. The bank alerts the owner directly. A powered ATM's context menu starts a five-minute reversal.

WGContractSystem.Blackwire reserves 20% of available checking and account-wide savings combined above a single protected 100,000, capped at 2,000,000. It draws from checking above 100,000 before using savings. Both holds are fixed at extraction. V.NET commits both debits and the recipient credit together with one fee. One successful read per victim account per shift is allowed even if the hold is later released.

WGContractSystem.BlackwireSettlement posts a Bench response with 15% base pay. Judges and the responder get a position rounded to 100 metres every 45 seconds, every 30 at 250,000 and every 15 at the 2,000,000 cap. The original crews cannot claim it. Hand delivery to Central, token loss, expiry at 15 minutes or reversal releases the hold. After two minutes another Vagrant or Mercenary can spend 15 seconds presenting the token to Rook or the assigned chute. The shared V.NET transfer commits both balances and the 15% fee together. Server logs identify the original reader and final recipient.

## Alternate drops

WGContractSystem.DeadDrops rotates recovery, supply, freight and Blackwire handoffs across open cargo ports. Each job keeps one chute. Central, hidden markets, blockaded ports and exempt grids are excluded when choosing. Everyone on the job sees the alternative in their briefing. Token holders examine the token in hand and use the chute's cash-out verb. The Grail still accepts deliveries.

## Private contracts

Rook has 22 templates. The seven circulating offers draw from 20 templates, including two distinct starter jobs where available and at most one premium bounty. The second vault order is a follow-up. Dead letter is an Inner Circle commission. At 3500 standing Rook also passes on the coordinates of an available freight run. At 250 standing Rook can reserve a spare job for 15 minutes, once per half hour.

- Rook uses the shared contract standing table, including rank pay, streaks and deposit waivers. A new signer can take tiers 1 and 2. Tiers 3 to 5 open at 250, 750 and 1750. Only the signer needs the rank. Public referrals cannot buy Rook standing. Everyone on a job waits 20 minutes to repeat a template after completion, failure or abandonment. A voided job costs no standing, deposit or cooldown.
- WGContractSystem.Underground handles signatures, settlement and the fence. One signature takes the job for the crew. `PrivateCrew` fixes who is on it (`WGContract.Signatures`) at signing: `PaidCrew`, as on ordinary contracts, less crewmates with another employer, those already on a job of Rook's, those still waiting to repeat this one and those disconnected. `PaidCrew` reads each crewmate's current body (`CrewCharacters`), so a clone or a cyborg is counted. The offer names them and says that all of them take the heat, and each is told in chat. Someone who joins the crew later is not on the job.
- `OnCrewLeft` takes a crewmate who leaves the crew the job was signed in (`WGCrewLeftEvent`, raised only for the Leave button) off the job, without pay, standing or heat, unless `ObserveCrime`, the fence or a freighter's hit record has marked them in `Involved`. Nobody comes off when the lead leaves, respawns or kicks them. A finished job pays and heats everyone still on it. An abandoned or failed one pays nobody, so `ChargeUnfinished` heats only the lead and those marked. Together these keep heat off a player who took no part and had no pay from it.
- Each template sets the heat added per crew member. Top-tier hits can trigger a warrant on their own. Each player has one private slot, separate from the public crew limit. The lead receives any prize and 3-4, 5-6, 7-10, 11-14 or 18-22 TC by tier. Chute payments count against the fee and still feed the Reaver campaign.
- Short shipment also takes storage crates sealed when a routed NPC hauler loads them. Opening the crate or changing its contents breaks the seal. Someone on the job pulls the crate to the fence or assigned drop and uses the chute. Rook pays through the contract with no separate advance for storage crates.
- Each sealed NPC crate sold at the fence adds 75,000 heat immediately, including sales outside a contract. Settlement deducts only the heat already charged to that player on that job. Base heat by tier runs from 60-90k, 100-200k, 180-280k, 300-450k and 550-600k.
- On tiers 3 through 5, each crew member who is already hot with a live Customs warrant when the job is signed earns 10% extra on their final cash share and 1, 2 or 3 personal TC respectively. Advances and deposits earn no bonus. The warrant is based on the share earned, including the bonus.
- WGContractSystem.Contacts handles trader requests and personal reservations. WGHollowStandingCondition checks restricted listings at display and purchase. The night window inherits its catalogue from `VendingMachineSyndieContraband` (UndergroundVend). Listings costing 25 TC or more cycle in three groups every half hour, with two groups available at once. Examining the window up close says how many are out and when they come back (`WGHollowVendorSystem`). On map init, only this machine's listings gain standing requirements of 250, 750, 1750 and 3500 at base prices of 15, 25, 40 and 70 TC.
- WGContractSystem.Opportunities checks handoffs to players at staffed ports and tracks individual crates on NPC runs. Under the counter and Second-hand goods use manifest parcels so players can source goods through trade or other RP. Under the counter and Private order require the full original doses in the pens and bricks. The contract system checks them again at delivery.

WGContractSystem.Evidence checks witnesses and recorded ship hits. The lead's own crew are never witnesses. A quiet recovery, courier run or download against a named client incurs 25% less heat. Witnesses add 125,000, as do tier-five hits. Destroying a targeted freighter with combat credit adds 400,000. Identified work costs 25 standing per tier with the affected client. A crew member who is away keeps account heat even when there is no body for a warrant.

Spare keys uses WGContractRecovery. Rook needs both marked MMC communications keys from the wreck. A responder can intercept either key and return it to Central. Ordinary radio keys do not count.

The Contracts app and ledger summary show personal heat, time to cool and live Customs warrants. Sellers see the radio tip only when Customs sends one. Competing offers warn about player involvement, and both crews hear when a response is taken.

WGContractSystem.Responses pairs Bench work with a live Rook job. `ResponseTo` posts no protection job for a target that would fire on a Judge's ship unprovoked (`FiresOnJudges`: an attack zone, or a ship that hunts, extorts or abducts), so only Overdue loan and The hired ace bring one. A responder's crew are the encounter's `Guards`, and a target that runs from player ships doesn't run from theirs. The two sides use the same encounter, evidence or manifest. Winning closes the other assignment before settlement. If the private job is abandoned, fails or is called off while a living responder has a marked item on them or in tow, other than a crate still aboard its hauler (`HeldEvidence`), the response completes at full pay; otherwise it is withdrawn. Public offers and PDA tracking keep the criminal crew's identity private. Neither assignment permits attacking players outside the usual rules.

Admins can use `contractlist` to inspect jobs and `contractpost WGContractHollowNoQuestions` to post a delivery. Check the action log for who was on a job and for payouts. Old Underground locks are cleared at login. Legacy role IDs remain available for saved data and have no slots or starting equipment.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Underground/MonoCoinsManager.Blackwire.cs`](MonoCoinsManager.Blackwire.cs)
- [`Content.Server/_WG/Underground/WGBlackwireComponents.cs`](WGBlackwireComponents.cs)
- [`Content.Server/_WG/Underground/WGHollowComponents.cs`](WGHollowComponents.cs)
- [`Content.Server/_WG/Underground/WGHollowStandingCondition.cs`](WGHollowStandingCondition.cs)
- [`Content.Server/_WG/Underground/WGHollowVendorSystem.cs`](WGHollowVendorSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Underground/BlackwireTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Underground/BlackwireTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Underground/GrailCargoOrdersTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Underground/GrailCargoOrdersTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Underground/GrailRadioTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Underground/GrailRadioTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Underground/GrailShipAccessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Underground/GrailShipAccessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Underground/GrailShipPurchaseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Underground/GrailShipPurchaseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Underground/HollowCrewTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Underground/HollowCrewTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Underground/HollowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Underground/HollowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Underground/HollowVendorExamineTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Underground/HollowVendorExamineTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Underground/blackwire.yml`](../../../Resources/Prototypes/_WG/Underground/blackwire.yml)
- [`Resources/Prototypes/_WG/Underground/cantina.yml`](../../../Resources/Prototypes/_WG/Underground/cantina.yml)
- [`Resources/Prototypes/_WG/Underground/contracts.yml`](../../../Resources/Prototypes/_WG/Underground/contracts.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Underground/blackwire.ftl`](../../../Resources/Locale/en-US/_WG/Underground/blackwire.ftl)
- [`Resources/Locale/en-US/_WG/Underground/cantina.ftl`](../../../Resources/Locale/en-US/_WG/Underground/cantina.ftl)
- [`Resources/Locale/en-US/_WG/Underground/contracts.ftl`](../../../Resources/Locale/en-US/_WG/Underground/contracts.ftl)

### Guidebook

- [`Resources/ServerInfo/_WG/Underground/hollow.md`](../../../Resources/ServerInfo/_WG/Underground/hollow.md)

## Non-modular edits

- [`Content.Server/_Mono/MonoCoins/MonoCoinsManager.cs`](../../_Mono/MonoCoins/MonoCoinsManager.cs): exclude Blackwire holds from spendable savings
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs): Rook requires standing even with a voucher
- [`Content.Server/Database/ServerDbManager.cs`](../../Database/ServerDbManager.cs)
  - serialize savings writes with Blackwire transfers
  - order savings adjustments with Blackwire transfers
- [`Resources/Locale/en-US/_Mono/job/department.ftl`](../../../Resources/Locale/en-US/_Mono/job/department.ftl): retire the Underground department description
- [`Resources/Locale/en-US/_Mono/poi/stations.ftl`](../../../Resources/Locale/en-US/_Mono/poi/stations.ftl): replace the wanted-role notice with the cantina listing
- [`Resources/Maps/_Mono/POI/underground.yml`](../../../Resources/Maps/_Mono/POI/underground.yml): Refit the southern cantina, private ledger and meeting rooms, remove faction spawns and locks, and link a cargo order console to the telepad.
- [`Resources/Prototypes/_Mono/Catalogs/uplink_catalog.yml`](../../../Resources/Prototypes/_Mono/Catalogs/uplink_catalog.yml): sell the Codespeak translator without the retired Godfather job
- [`Resources/Prototypes/_Mono/Guidebook/factions.yml`](../../../Resources/Prototypes/_Mono/Guidebook/factions.yml): point the existing guide ID to the cantina
- [`Resources/Prototypes/_Mono/PointsOfInterest/underground.yml`](../../../Resources/Prototypes/_Mono/PointsOfInterest/underground.yml)
  - rename the cantina
  - retire faction requisitions
  - no cantina spawn slots
  - retire Underground spawn slots
- [`Resources/Prototypes/_Mono/Roles/Jobs/departments.yml`](../../../Resources/Prototypes/_Mono/Roles/Jobs/departments.yml): hide the retired department
- [`Resources/Prototypes/_Mono/Roles/Jobs/Underground/fugitive.yml`](../../../Resources/Prototypes/_Mono/Roles/Jobs/Underground/fugitive.yml): retain the legacy ID without access, gear or role effects
- [`Resources/Prototypes/_Mono/Roles/Jobs/Underground/godfather.yml`](../../../Resources/Prototypes/_Mono/Roles/Jobs/Underground/godfather.yml): retain the legacy ID without access, gear or role effects
- [`Resources/Prototypes/_Mono/Shipyard/Underground/bluefin.yml`](../../../Resources/Prototypes/_Mono/Shipyard/Underground/bluefin.yml): replace Underground faction access with Rook standing
- [`Resources/Prototypes/_Mono/Shipyard/Underground/mudskipper.yml`](../../../Resources/Prototypes/_Mono/Shipyard/Underground/mudskipper.yml): replace Underground faction access with Rook standing
- [`Resources/Prototypes/_NF/Maps/debug.yml`](../../../Resources/Prototypes/_NF/Maps/debug.yml): retire Underground spawn slots

<!-- WOLFGATE-GENERATED END -->
