---
name: wg-persistence
description: Rules for anything kept after a round ends, including money. Use when a feature saves to the database, a character or a company, adds a table, column or migration, or moves money between accounts.
---

# Saving between rounds

Read `Docs/_WG/Persistence/README.md` before writing the feature. Staff roll the economy and characters back after a bad round, and anything the rollback doesn't know about stays wrong.

- Whatever has a value for a player has to be part of the panel's round rollback before it is merged: it was paid for, earned, can be sold or spent, or would be asked back from staff.
- Prefer storage that is already covered: an entry in the character's `augments`, or a flag, item or component through `PersistentProfileSystem`.
- A new table, or a new column of `profile` or `preference`, fails `RollbackCoverageTest` until it is listed as rolled back or as left alone. "Nobody will mind" is no reason to leave it alone.
- Rolled back needs a change to the panel (SSymphony) as well. If you can't make that change, say so to the owner and don't list it as rolled back.
- Move money only through the bank and company systems. A transfer needs a ledger row on both sides, else a rollback doubles it.
- Key saved rows by the character's profile ID. Names change.
- State what a rollback does in the module README and in the pull request, in a line that starts with `Rollback:`.

Migrations go in `Content.Server.Database/Migrations`, for both Postgres and SQLite, named `Wolfgate<Change>`.

Check with `Tools/_WG/Testing/test.ps1 -Test RollbackCoverageTest`.
