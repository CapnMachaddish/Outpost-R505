using System.Linq;
using System.Threading.Tasks;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Companies;
using Robust.Shared.Player;

namespace Content.Server._WG.Companies;

public sealed partial class WGCompanySystem
{
    /// <summary>Labels payroll deposits in the bank ledger (#1347).</summary>
    [Dependency] private Content.Server._WG.BankLedger.WGBankLedgerSystem _bankLedger = default!;

    /// <summary>Writes every company transaction to the round's economy dump.</summary>
    [Dependency] private Content.Server._WG.BankLedger.WGEconomyDumpSystem _economyDump = default!;

    /// <summary>
    /// The company ledger as the company window shows it to the session's character, for the PDA (#1347): every row for
    /// ranks that may withdraw or edit ranks, else only their own. Null when the character is in no company.
    /// </summary>
    public List<WGCompanyLedgerEntry>? LedgerFor(ICommonSession session)
    {
        if (CurrentCharacter(session) is not { } character
            || CompanyOf(character.ProfileId) is not { } company
            || !company.Members.TryGetValue(character.ProfileId, out var you))
            return null;

        var sees = (Permissions(company, you) & (WGCompanyPermissions.Withdraw | WGCompanyPermissions.EditRanks)) != 0;
        return company.Ledger.Where(entry => sees || entry.ActorProfileId == you.Profile)
            .Take(WGCompanyPolicy.LedgerPage)
            .Select(entry => new WGCompanyLedgerEntry(entry.Time, (WGCompanyLedgerKind) entry.Kind, entry.Amount,
                entry.BalanceAfter, entry.ActorName, entry.Note))
            .ToList();
    }

    /// <summary>
    /// The character's company as its owner would see it, for staff: balance, members and the newest ledger rows from
    /// the database, unfiltered. Null when the character is in no company.
    /// </summary>
    public async Task<WGBankLedgerAdminCompany?> AdminCompany(int profileId, int count)
    {
        if (CompanyOf(profileId) is not { } company)
            return null;

        var view = new WGBankLedgerAdminCompany
        {
            Name = company.Name,
            Tag = company.Tag,
            Balance = company.Balance,
            Members = company.Members.Values
                .OrderBy(member => member.Profile == company.Owner ? -1 : RankOrder(company, member) ?? int.MaxValue)
                .Select(member => new WGBankLedgerCompanyMember(member.Name, TitleOf(company, member),
                    member.Profile == company.Owner))
                .ToList(),
        };

        var rows = await _db.GetCompanyLedgerAsync(company.Id, count);
        view.Ledger = rows.Select(row => new WGCompanyLedgerEntry(row.Time, (WGCompanyLedgerKind) row.Kind, row.Amount,
            row.BalanceAfter, row.ActorName, row.Note)).ToList();
        return view;
    }
}
