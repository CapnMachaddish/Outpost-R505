# SideServer

Lets a second game server share the main server's database, so players keep their characters on both. Built for a social
server beside the main one. A server with its database to itself does none of what follows, and that is the default.

## Setting it up

1. Release SSymphony 1.123.0 first. It keeps what a round rollback needs to know about the second server.
2. Give each server its own `adminlogs.server_name`. Both run the same build, as they share the database's layout. After an
   update start the main server first and let it finish the migrations.
3. Set `wg.side.role` to `main` on the main server and restart it, then to `side` on the other one.

| Setting | Default | |
|---|---|---|
| `wg.side.role` | `off` | `off`, `main` or `side`. Read at startup. A server with any other word doesn't start. |
| `wg.side.money` | `shared` | The side server's money, see below. Read when a lobby opens. |
| `wg.side.wallet_start` | `75000` | What a new wallet holds. |
| `wg.side.lapse_seconds` | `60` | How long a crashed server keeps its accounts. At least 20. |

A server that was killed keeps its accounts until its sign of life runs out. Its own next run waits for that too, so nobody's
characters load there for up to a minute. After a clean stop nothing waits.

To stop sharing, take the side server down and set the main server back to `off`. A side server that finds no main server
lets nobody load a character.

## One account, one server

An account is held by one server at a time (`wolfgate_account_lease`). It is taken before anything of the player's is
loaded and let go after their last save, play time included. Somebody who joins while the other server has them waits in the
lobby, and the chat says which server that is. Changes to a player who is away take the account for as long as they last.

Each server renews a sign of life (`wolfgate_side_server`), from a thread of its own, so a frozen round doesn't look like a
crash. When it runs out, the other server may take its accounts. A server that was only slow can't save them any more: every
save of a character checks the lease in its own transaction and throws `WGLeaseLostException` without it. The players it lost
are disconnected at its next beat. Play time and the selected character are left out of such a save instead. All times are the
database's.

Augments and cyborg modules lost on the main server are taken off the character also while a side server holds the account
(`EditHardware`). No side server writes those two columns, so the lease can stay where it is.

## Money

| `wg.side.money` | Balance | Saved |
|---|---|---|
| `shared` | The character's bank | The bank and its ledger |
| `separate` | A wallet of this server's own | `wolfgate_side_wallet` |
| `none` | Always enough. Withdrawals are free, deposits do nothing, ATMs give no cash | Nothing |

Any other word means `none`. A character's balance carries its purse (`HumanoidCharacterProfile.Purse`) and is only ever
saved to that one, so a change of money moves nothing, also for a character that is saved late.

Money for somebody the other server holds goes into `wolfgate_side_mail`: bank deposits for players who are away, contract
payments and company payouts. The server that holds the account pays it in when the player joins, and every few seconds
while they play. The balance, the ledger row and the end of the mail are one save. Only a server that uses the shared bank
pays. Nothing is taken from somebody the other server holds, and money that isn't the bank's is never sent.

The account of a client or signer of a V.NET contract stays with its server after they leave the game. Joining the other server
(`wolfgate_account_lease.wanted`) cancels their contracts first: confirmed work is paid, by a client who moved also work only reported done, a signer who moved pays back the
advance for the rest, and a client who moved leaves the advance with the crew. What can't be paid after three tries stays a
debt or is written to the admin log. An account whose money a Blackwire skimmer took stays until that is over.

What a side server changes in a bank is added to `wolfgate_side_total` in the same save. The panel's rollback uses that
total to undo one server's round and leave the other's alone.

There is no limit yet on what a character can earn on a side server. `BankSystem.WgSideEarning` is the place for it: every
deposit there passes through.

## What a side server can't do

It writes nothing of value but money. Refused with a message: deposit boxes, savings, companies, contracts with their favours
and call-ins, augments, chemicals and cyborg modules in the editor and at ATMs, learned programs, and deleting or renaming
a character. Silent: rank retainers and savings interest, which the main server pays, persistent items, which stay in
storage, and new faction locks. Company tags and ranks don't show there, as companies aren't loaded.

`WGSideWriteGuard` stops the rest: it reads every statement a side server sends to the database and throws for one that
would write a table or column of value. `RollbackCoverageTest` fails when a new one isn't in its lists.

Rollback: mail, totals and wallets are rolled back. All leases end with it, so a server that only hung can't save over it. The
list of servers is left alone.

## Tests

`SideLeaseTest` and `SideMoneyTest` run two database layers on one database. They use SQLite. Set `WG_TEST_PG` to the connection
string of a throwaway Postgres to run them there.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/SideServer/BankSystem.SideServer.cs`](BankSystem.SideServer.cs)
- [`Content.Server/_WG/SideServer/PlayTimeTrackingManager.SideServer.cs`](PlayTimeTrackingManager.SideServer.cs)
- [`Content.Server/_WG/SideServer/ServerDbBase.SideServer.cs`](ServerDbBase.SideServer.cs)
- [`Content.Server/_WG/SideServer/ServerDbManager.SideServer.cs`](ServerDbManager.SideServer.cs)
- [`Content.Server/_WG/SideServer/ServerPreferencesManager.SideServer.cs`](ServerPreferencesManager.SideServer.cs)
- [`Content.Server/_WG/SideServer/WGSideIdentity.cs`](WGSideIdentity.cs)
- [`Content.Server/_WG/SideServer/WGSideServerManager.cs`](WGSideServerManager.cs)
- [`Content.Server/_WG/SideServer/WGSideServerSystem.cs`](WGSideServerSystem.cs)
- [`Content.Server/_WG/SideServer/WGSideWriteGuard.cs`](WGSideWriteGuard.cs)

### Shared

- [`Content.Shared/_WG/SideServer/HumanoidCharacterProfile.Purse.cs`](../../../Content.Shared/_WG/SideServer/HumanoidCharacterProfile.Purse.cs)
- [`Content.Shared/_WG/SideServer/WGSideServerCVars.cs`](../../../Content.Shared/_WG/SideServer/WGSideServerCVars.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/SideServer/SideDatabase.cs`](../../../Content.IntegrationTests/Tests/_WG/SideServer/SideDatabase.cs)
- [`Content.IntegrationTests/Tests/_WG/SideServer/SideGameTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SideServer/SideGameTest.cs)
- [`Content.IntegrationTests/Tests/_WG/SideServer/SideLeaseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SideServer/SideLeaseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/SideServer/SideMoneyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SideServer/SideMoneyTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/SideServer/side-server.ftl`](../../../Resources/Locale/en-US/_WG/SideServer/side-server.ftl)

## Non-modular edits

- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - two game servers on one database
  - money on its way, wallets and shares go with their character
  - who shares the database, who holds each account, and the money between servers
- [`Content.Server/_Goobstation/Administration/TimeTransferPanelEui.cs`](../../_Goobstation/Administration/TimeTransferPanelEui.cs): the other server would save its own figures over these
- [`Content.Server/_Mono/MonoCoins/CurrencyAddCommand.cs`](../../_Mono/MonoCoins/CurrencyAddCommand.cs): savings change on the main server only
- [`Content.Server/_Mono/MonoCoins/CurrencyTransferCommand.cs`](../../_Mono/MonoCoins/CurrencyTransferCommand.cs): savings move on the main server only
- [`Content.Server/_Mono/MonoCoins/MonoCoinsManager.cs`](../../_Mono/MonoCoins/MonoCoinsManager.cs): savings are the main server's, so the figure shown here must not move either
- [`Content.Server/_Mono/Persistence/PersistentProfileSystem.Flags.cs`](../../_Mono/Persistence/PersistentProfileSystem.Flags.cs): flags, items and components are the main server's to save
- [`Content.Server/_Mono/Persistence/PersistentProfileSystem.Items.cs`](../../_Mono/Persistence/PersistentProfileSystem.Items.cs): nothing can be kept from a round on a side server
- [`Content.Server/_Mono/Persistence/PersistentProfileSystem.Serialization.cs`](../../_Mono/Persistence/PersistentProfileSystem.Serialization.cs): what is handed out here couldn't be taken out of storage, and would be there twice
- [`Content.Server/_NF/Bank/ATMSystem.cs`](../../_NF/Bank/ATMSystem.cs): no cash comes out of a bank that never runs dry
- [`Content.Server/_NF/Bank/BankSystem.cs`](../../_NF/Bank/BankSystem.cs)
  - it can't save the share that goes to savings, so the bank gets all of it
  - everything is free where money doesn't count
  - savings are spent on the main server
  - nothing pays where money doesn't count, and a side server can limit what is earned there
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
  - augments are the main server's to save
  - the balance of the money used this round
  - a server that lost the account keeps its choice to itself
  - a save from a server that no longer holds the account is refused
  - the balance goes to its own purse, and a side server leaves the rest of value as stored
  - only the server that holds the account deletes, and never a side server
  - these are whole figures, so only the server that holds the account may save them
- [`Content.Server/Database/ServerDbManager.cs`](../../Database/ServerDbManager.cs): a side server can't write what is the main server's
- [`Content.Server/Database/UserDbDataManager.cs`](../../Database/UserDbDataManager.cs)
  - the account is free after the saves the lines above began
  - nothing is read while another server may still write it
- [`Content.Server/Entry/EntryPoint.cs`](../../Entry/EntryPoint.cs)
  - right after the database, before anyone can join
  - lets go of its accounts while the database is still there
- [`Content.Server/IoC/ServerContentIoC.cs`](../../IoC/ServerContentIoC.cs): shares the database with another server
- [`Content.Server/Players/PlayTimeTracking/PlayTimeTrackingManager.cs`](../../Players/PlayTimeTracking/PlayTimeTrackingManager.cs): a player who left while another server still held their account has none yet
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs)
  - the purse is the server's to say, and a side server keeps names and what is of value
  - a character is deleted on the main server, with all it has there
  - read back, as the balance may be one of another purse
  - a balance still on its way to its old purse is read after it got there
  - unless what it has is a balance of the last round's money, which has to go
- [`Content.Server/Station/Systems/StationSpawningSystem.cs`](../../Station/Systems/StationSpawningSystem.cs): savings can't be charged there, so they don't count as cover
- [`Content.Server/Voting/Managers/VoteManager.cs`](../../Voting/Managers/VoteManager.cs): one whose data still waits for another server has no vote, and stops nobody else's
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): the balance stays one of the same purse

<!-- WOLFGATE-GENERATED END -->
