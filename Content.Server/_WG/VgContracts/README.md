# VgContracts

V.NET, a PDA app for hiring the Viper Group as mercenaries, with offers, payment holds and quotes.

V.NET lets players hire the Viper Group through a PDA. Download it from Utility in the App Store.
Viper jobs and Viper cyborgs start with it. The Viper contract board at Camelot also offers **V.NET dispatch**
from its context menu. The board keeps its usual faction missions.

The Grail also uses the character holds and atomic payment batch for Blackwire. A debit may explicitly include a withheld fee. V.NET contracts continue to transfer the full debit to their recipients.

## Hiring a crew

Post a fee between 1,000 and 20,000,000 thalers. An offer lasts 45 minutes. A client can have three live
jobs and post six per minute. A Viper can quote a different price before signing. Both parties must
accept the terms shown on their own screen. A change to an offer invalidates old quotes and signatures.

Search the dropdown or choose **Type name** to enter a full name. Add up to six targets. The PDA and
dispatch request names only for the selected service. Crew suggestions use the public manifest and
require a job, except that clients can always request their own rescue. Hull suggestions require a
player ship with a deed or vessel ID and a visible radar label. Ambiguous names are omitted. The server
checks each name again when posted. New players with the learner tag use secured payment. They and
their ships are ineligible for hostile jobs.

For other work, pick a service or type a title. Use the details and the private thread to agree on the
destination, schedule and what counts as completion. The Viper reports the work and the client approves
or disputes it. Waiting or disputing a report never authorizes collection. An advance already paid
stays with the signer if the client cancels an active custom job.

## Payment

- **Secured** is the default. The bank reserves the price at signing. The balance still includes the hold.
  Only earned shares are transferred. Unused funds are released on cancellation, expiry or round cleanup.
- **Upfront** pays the signer in full at signing.
- **50 / 50** pays the signer half, rounded up, at signing. The crew shares the rest.
- **On finish** pays the crew as the client approves work or the server verifies objectives.

The signer and eligible Vipers in their Crew Setup crew at signing share final payments. The client
and any concealed target are excluded. The signer handles advance refunds when dropping a job.
Each account is tied to its character slot. A rename keeps the hold, and the character's contracts and
flag follow the new name, as contract standing does (`WGContractHolderRenamedEvent`). A live contract
prevents deletion of that slot. The bank saves the debit and every crew credit together. Persistent characters
can receive payment offline. If any share cannot be delivered, the payment stays due for retry.
After five minutes a Viper can flag overdue unsecured debt. Flagging announces the debt on Viper radio
and blocks new posts. The flag clears once all debts are settled. A lieutenant or commander can waive
a flagged client's outstanding balances.

Where two servers share a database (module `SideServer`), moving to the other server cancels the contracts a player is the
client or signer of. Confirmed work is paid first. A client who moves also pays for a job the signer has reported done, confirmed
or disputed or neither, and the admin log has a high-impact line for each such payment, so staff can undo a false one. A signer
who moves pays back the advance for the rest; a client who moves leaves it with the signer, as with any cancellation. A crew
member who moves changes nothing and still gets their share.

Work expires four hours after signing. Emergency shift end stops new work, retries confirmed payments,
releases unused holds and attempts to return unearned advances. A failed advance refund is logged for
admins. Neither messages nor unpaid balances carry into the next round.

## Verification and dispatch

- A cull tracks the body at signing. Only damage that lands counts as participation.
- A hull hit counts when a signing crew member is aboard the attacking ship, including as a passenger.
  A sale removes the ship, even during review. If an unsigned offer loses a ship, the total price stays
  the same and any quote is cleared. A destroyed ship qualifies for review. A wreck must have had a
  powered helm since signing, then spent two uninterrupted hours undocked with no powered helm.
- A rescue requires a living arrival on Central after time away. A living crew member within six metres
  at arrival counts as escort. Docked ships do not count as Central.
- Without participation evidence, the client can approve or decline each result. A contract never
  overrides server escalation rules.

Dispatch officers can reserve open jobs for a named Viper. Clear the name to release an assignment.
The assigned lead still signs for their crew. Vipers have a **History** tab with the Group's last ten closed contracts,
whatever closed them. Contract details show the other party's record this shift.
The private thread is visible to the client and eligible Vipers. Admins can inspect the log, list contracts
with `vgcontractlist` and settle disputed reports with `vgcontractresolve <id> <approve|dismiss>`.

## Code

`WGVgContractSystem` owns the round's contracts and validates the shared actions. Its `Objectives`,
`Dispatch` and `Settlement` partials handle participation, board access and payments. `BankSystem.Holds`
tracks reserved balances. `VgContractsFragment` renders both the PDA and the dispatch window. The
PDA state is empty because a normal screen update can be visible to nearby players.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/VgContracts/BankSystem.Holds.cs`](BankSystem.Holds.cs)
- [`Content.Server/_WG/VgContracts/ServerDbManager.VgContracts.cs`](ServerDbManager.VgContracts.cs)
- [`Content.Server/_WG/VgContracts/ServerPreferencesManager.VgContracts.cs`](ServerPreferencesManager.VgContracts.cs)
- [`Content.Server/_WG/VgContracts/WGVgContract.cs`](WGVgContract.cs)
- [`Content.Server/_WG/VgContracts/WGVgContractSystem.cs`](WGVgContractSystem.cs)
- [`Content.Server/_WG/VgContracts/WGVgContractSystem.Dispatch.cs`](WGVgContractSystem.Dispatch.cs)
- [`Content.Server/_WG/VgContracts/WGVgContractSystem.Moving.cs`](WGVgContractSystem.Moving.cs)
- [`Content.Server/_WG/VgContracts/WGVgContractSystem.Objectives.cs`](WGVgContractSystem.Objectives.cs)
- [`Content.Server/_WG/VgContracts/WGVgContractSystem.Settlement.cs`](WGVgContractSystem.Settlement.cs)

### Shared

- [`Content.Shared/_WG/VgContracts/WGVgContractUi.cs`](../../../Content.Shared/_WG/VgContracts/WGVgContractUi.cs)

### Client

- [`Content.Client/_WG/VgContracts/VgContractsControls.cs`](../../../Content.Client/_WG/VgContracts/VgContractsControls.cs)
- [`Content.Client/_WG/VgContracts/VgContractsUi.cs`](../../../Content.Client/_WG/VgContracts/VgContractsUi.cs)
- [`Content.Client/_WG/VgContracts/WGVgDispatchEui.cs`](../../../Content.Client/_WG/VgContracts/WGVgDispatchEui.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/VgContracts/WGVgContractTest.cs`](../../../Content.IntegrationTests/Tests/_WG/VgContracts/WGVgContractTest.cs)

### Unit tests

- [`Content.Tests/_WG/VgContracts/WGVgContractRulesTest.cs`](../../../Content.Tests/_WG/VgContracts/WGVgContractRulesTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/VgContracts/cartridge.yml`](../../../Resources/Prototypes/_WG/VgContracts/cartridge.yml)

### Localization

- [`Resources/Locale/en-US/_WG/VgContracts/vg-contracts.ftl`](../../../Resources/Locale/en-US/_WG/VgContracts/vg-contracts.ftl)

## Non-modular edits

- [`Content.Server/_NF/Bank/BankSystem.cs`](../../_NF/Bank/BankSystem.cs)
  - keep signed contracts covered until the bank releases their holds
  - reserved funds remain in the account
  - reject overflowing credits and concurrent balance changes
- [`Content.Server/Preferences/Managers/IServerPreferencesManager.cs`](../../Preferences/Managers/IServerPreferencesManager.cs): declare payment methods in the contract module
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs)
  - a new character's save waits for the payment, so picking it does too
  - serialize character edits with a pending contract payment
  - a live contract stays with its original profile slot
  - load a returning crew member after their payment

<!-- WOLFGATE-GENERATED END -->
