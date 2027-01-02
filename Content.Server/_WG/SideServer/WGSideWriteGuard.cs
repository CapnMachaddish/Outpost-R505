using System.Data.Common;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Content.Server._WG.SideServer;

/// <summary>
/// The last line on a side server: refuses every statement that would write something of value that the main server
/// owns, whichever code it comes from. Features are refused before they get here, so what this stops is a gap in them.
/// </summary>
/// <remarks>
/// <see cref="Refused"/>, <see cref="RefusedColumns"/> and <see cref="Allowed"/> together are what a round rollback puts
/// back. RollbackCoverageTest fails for a table or column of value that is in none of them.
/// </remarks>
public sealed partial class WGSideWriteGuard : DbCommandInterceptor
{
    /// <summary>Tables a side server never writes.</summary>
    public static readonly string[] Refused =
    {
        "profile_component", "profile_item", "wayfarer_safety_deposit_box", "wayfarer_safety_deposit_box_item",
        "wolfgate_character_faction", "wolfgate_company", "wolfgate_company_ledger", "wolfgate_company_licence",
        "wolfgate_company_member", "wolfgate_company_rank", "wolfgate_contract_standing", "wolfgate_contract_story",
    };

    /// <summary>Columns it never changes. The rest of these tables it may write, but it deletes no rows from them.</summary>
    public static readonly Dictionary<string, string[]> RefusedColumns = new()
    {
        ["profile"] = new[] { "augments", "augment_unlocks", "flags" },
        ["preference"] = new[] { "mono_coins" },
    };

    /// <summary>
    /// What it does write: the banks it shares with the main server and what goes with them, the zones on its own disk, and who walks over.
    /// </summary>
    public static readonly string[] Allowed =
    {
        "profile.bank_balance", "wolfgate_bank_ledger", "wolfgate_crossing", "wolfgate_shard", "wolfgate_side_mail", "wolfgate_side_total",
        "wolfgate_side_wallet",
    };

    /// <summary>Off until the server knows its database is ready, as migrations go through the same options.</summary>
    public volatile bool Armed;

    [GeneratedRegex("""\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM)\s+"?(\w+)"?""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Writes();

    [GeneratedRegex("""\bSET\b(.*?)(?:\bWHERE\b|\bFROM\b|\bRETURNING\b|;|$)""", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex SetClause();

    [GeneratedRegex("""(?:^|,)\s*"?(\w+)"?\s*=""", RegexOptions.CultureInvariant)]
    private static partial Regex SetColumn();

    /// <summary>What a statement writes that it may not, or null.</summary>
    public static string? Offence(string sql)
    {
        foreach (Match write in Writes().Matches(sql))
        {
            var table = write.Groups[2].Value.ToLowerInvariant();
            if (Refused.Contains(table))
                return table;

            if (!RefusedColumns.TryGetValue(table, out var columns))
                continue;

            var verb = char.ToUpperInvariant(write.Value[0]);
            if (verb == 'D')
                return table;

            if (verb != 'U')
                continue;

            var set = SetClause().Match(sql, write.Index + write.Length);
            foreach (Match column in SetColumn().Matches(set.Groups[1].Value))
            {
                if (columns.Contains(column.Groups[1].Value.ToLowerInvariant()))
                    return $"{table}.{column.Groups[1].Value}";
            }
        }

        return null;
    }

    private void Check(DbCommand command)
    {
        if (Armed && Offence(command.CommandText) is { } offence)
            throw new WGSideRefusedException($"A side server may not write {offence}: it belongs to the main server.");
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData data, InterceptionResult<int> result)
    {
        Check(command);
        return result;
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData data, InterceptionResult<DbDataReader> result)
    {
        Check(command);
        return result;
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData data, InterceptionResult<object> result)
    {
        Check(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData data,
        InterceptionResult<int> result, CancellationToken cancel = default)
    {
        Check(command);
        return new ValueTask<InterceptionResult<int>>(result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData data,
        InterceptionResult<DbDataReader> result, CancellationToken cancel = default)
    {
        Check(command);
        return new ValueTask<InterceptionResult<DbDataReader>>(result);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData data,
        InterceptionResult<object> result, CancellationToken cancel = default)
    {
        Check(command);
        return new ValueTask<InterceptionResult<object>>(result);
    }
}
