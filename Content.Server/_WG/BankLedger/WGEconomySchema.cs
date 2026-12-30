using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Companies;

namespace Content.Server._WG.BankLedger;

/// <summary>The <c>SCHEMA.md</c> written beside the economy dumps, for staff tools and agents reading them cold.</summary>
public static class WGEconomySchema
{
    public static string Text => $"""
        # Wolfgate economy dumps (schema version {WGEconomyDumpSystem.SchemaVersion})

        One folder per round: `round-<id>/`, holding every change to a character's bank account and to a company's
        account during that round. Money is in credits (spesos), whole numbers. Times are UTC, ISO 8601.
        `round_seconds` counts from the round's start. Files are UTF-8; field names are snake_case.

        Players are anonymous unless the server sets `wg.economy.dump_names`. While it is off, `username`, `character`,
        `actor` and `note` are empty, and `user_id` is a random id that stands for one player within one round.

        ## Files

        - `meta.json`: `schema_version`, `round`, `map`, `preset`, `started`, `ended` (null while the round runs),
          `duration_seconds`, `peak_players`.
        - `bank.jsonl`: one JSON object per line, one line per change to a character's bank account, in order.
          - `time`, `round_seconds`, `round`
          - `user_id` (the player's account GUID, or their random id for the round), `username`, `slot` (character slot), `character` (character name)
          - `kind`: what the change was for (see below); `note`: a name or detail, often empty
          - `amount`: positive is money in, negative is money out; `balance_after`: the bank balance after it
        - `company.jsonl`: one JSON object per line, one line per change to a company account.
          - `time`, `round_seconds`, `round`, `company_id`, `company` (name)
          - `kind` (see below), `actor` (the character who did it), `note`, `amount`, `balance_after`
        - `summary.json` (written when the round ends):
          - `money_in` and `money_out` across all characters, and `net`;
          - `by_kind` and `company_by_kind`: `in`, `out`, `net` and `count` per kind;
          - `top_gainers` and `top_losers`: characters by net change, with balance at their first and last change;
          - `companies`: per company, the same totals;
          - `alerts`: staff alerts raised for fast income.

        A character's or company's money that did not move in a round does not appear in it. A ledger row only covers
        the bank account: cash in hand, savings (MonoCoins) and items are not included, except where money moves
        between them and the bank (`Cash`, `Savings`).

        ## Bank kinds

        {string.Join(", ", Enum.GetNames<WGBankLedgerKind>())}

        `Deposit` and `Withdrawal` are changes no system labelled. `Admin` is a staff adjustment with the `bank`
        command. `Company` moves money between a character and their company, so it also appears in `company.jsonl`.

        ## Company kinds

        {string.Join(", ", Enum.GetNames<WGCompanyLedgerKind>())}

        ## Reading tips

        - Each `.jsonl` file can be read line by line; a round that crashed may have no `summary.json` or `ended`.
        - Concatenating `bank.jsonl` across rounds works; every line carries its `round`.
        - Money created by the game is mostly `Reward`, `Contract`, `Sale`, `Salary`, `Payroll` and `ShipSale` income;
          money removed is mostly `Purchase`, `ShipPurchase`, `Loadout`, `Fine` and `Payment`.
        """;
}
