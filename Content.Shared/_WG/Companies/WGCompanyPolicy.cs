using System.Globalization;
using System.Linq;

namespace Content.Shared._WG.Companies;

/// <summary>What a company rank may do. The owner holds all of them.</summary>
[Flags]
public enum WGCompanyPermissions
{
    None = 0,
    Invite = 1 << 0,
    Kick = 1 << 1,
    SetRanks = 1 << 2,
    EditRanks = 1 << 3,
    Withdraw = 1 << 4,
    FieldCrew = 1 << 5,
    Launch = 1 << 6,
    Design = 1 << 7,
    EditDetails = 1 << 8,
    ManageHangar = 1 << 9,
    CommandRadio = 1 << 10,
    All = Invite | Kick | SetRanks | EditRanks | Withdraw | FieldCrew | Launch | Design | EditDetails | ManageHangar | CommandRadio,
}

/// <summary>Kinds of credit movement recorded in a company's ledger.</summary>
public enum WGCompanyLedgerKind : byte
{
    Deposit, Withdraw, Wage, Cut, LicenceBuy, LicenceUpkeep, RegistryFee, LaunchFee, AdminAdjust, AdminRefund, Payment, Loadout,
}

/// <summary>What a staff notice to a company is. Stored as its number, so only add to the end.</summary>
public enum WGCompanyNoticeKind : byte
{
    Warning, Lock,
}

/// <summary>Limits and validation shared by the company server and window.</summary>
public static class WGCompanyPolicy
{
    public const int MaximumNameLength = 32;
    public const int MinimumTagLength = 2;
    public const int MaximumTagLength = 5;
    public const int MaximumDescriptionLength = 1024;
    public const int MaximumRankTitleLength = 32;
    public const int MaximumRanks = 12;
    public const int MaximumMembers = 200;
    public const int MaximumCut = 50;
    public const int DefaultCut = 10;
    public const int MaximumWage = 1_000_000;
    public const int LedgerPage = 50;

    /// <summary>Longest staff warning or reason, as the database holds it.</summary>
    public const int MaximumNoticeLength = 500;

    /// <summary>A staff warning or reason, trimmed; false if it is empty, too long or has control characters.</summary>
    public static bool TryNormalizeNotice(string? text, out string notice)
    {
        notice = (text ?? string.Empty).Trim();
        return notice.Length is > 0 and <= MaximumNoticeLength && !notice.Any(char.IsControl);
    }

    /// <summary>Logos are square, this many pixels a side.</summary>
    public const int LogoSize = 32;

    /// <summary>A logo's raw RGBA size in bytes.</summary>
    public const int LogoBytes = LogoSize * LogoSize * 4;

    /// <summary>Rank job icons match the HUD's job icons, this many pixels a side.</summary>
    public const int IconSize = 8;

    /// <summary>A rank icon's raw RGBA size in bytes.</summary>
    public const int IconBytes = IconSize * IconSize * 4;

    /// <summary>How many characters one player may have in a company.</summary>
    public const int MaximumCharactersPerPlayer = 3;

    /// <summary>Players a company needs before it can buy or launch fleet licences, however many characters each has in it.</summary>
    public const int MinimumFleetMembers = 3;

    /// <summary>The longest message on an application to join.</summary>
    public const int MaximumApplicationLength = 500;

    /// <summary>The most loadouts a rank can be issued.</summary>
    public const int MaximumRankLoadouts = 20;

    /// <summary>The longest note on a direct payment.</summary>
    public const int MaximumPaymentNote = 64;

    /// <summary>Ship access tags whose designs only companies can license, on top of the civilian shipyard.</summary>
    public static readonly string[] CompanyVesselAccess = { "Mercenary", "Mieyo", "MieyoSecurity" };

    /// <summary>The job with no role of its own, shown as Vagrant; a member spawning in it shows their rank instead.</summary>
    public const string OverflowJob = "Contractor";

    /// <summary>The most fleet licences a company may hold.</summary>
    public const int MaximumLicences = 3;

    /// <summary>A licence costs this many times the design's shipyard price.</summary>
    public const int LicenceMultiplier = 35;

    /// <summary>The least any licence costs.</summary>
    public const long LicenceMinimum = 2_000_000;

    /// <summary>Registry fee per launch as a percent of the shipyard price, by how many company ships are already out.</summary>
    public static readonly int[] RegistryFeePercents = { 5, 15, 30 };

    /// <summary>What a fleet licence for a design of this shipyard price costs.</summary>
    public static long LicencePrice(int shipyardPrice) => Math.Max(LicenceMinimum, (long) shipyardPrice * LicenceMultiplier);

    /// <summary>The registry fee for launching another ship when <paramref name="launched"/> are already out this round.</summary>
    public static int RegistryFee(int shipyardPrice, int launched) =>
        (int) ((long) shipyardPrice * RegistryFeePercents[Math.Clamp(launched, 0, RegistryFeePercents.Length - 1)] / 100);

    /// <summary>Played seconds per wage.</summary>
    public const int PayrollHourSeconds = 3600;

    /// <summary>The percent of due wages the account can pay: 100 when it covers them all, otherwise the same share for everyone.</summary>
    public static int PayrollShare(long balance, long due) =>
        due <= 0 || balance >= due ? 100 : (int) Math.Max(0, balance * 100 / due);

    /// <summary>The company's cut of an amount, rounded down.</summary>
    public static int CutOf(int amount, int cut) =>
        amount <= 0 || cut <= 0 ? 0 : (int) ((long) amount * Math.Min(cut, MaximumCut) / 100);

    /// <summary>Ranks a new company starts with, each under the one before it.</summary>
    public static readonly (string Title, WGCompanyPermissions Permissions, string BaseJob)[] DefaultRanks =
    {
        ("Officer", WGCompanyPermissions.Invite | WGCompanyPermissions.Kick | WGCompanyPermissions.SetRanks |
                    WGCompanyPermissions.FieldCrew | WGCompanyPermissions.Launch | WGCompanyPermissions.CommandRadio, "Contractor"),
        ("Member", WGCompanyPermissions.FieldCrew, "Contractor"),
        ("Recruit", WGCompanyPermissions.None, "Contractor"),
    };

    /// <summary>A plain name of letters, digits and simple punctuation, with single spaces.</summary>
    public static bool TryNormalizeName(string? input, out string name) =>
        TryNormalizeLabel(input, MaximumNameLength, out name) && name.Length > 0;

    /// <summary>A rank title, using the same rules as company names.</summary>
    public static bool TryNormalizeRankTitle(string? input, out string title) =>
        TryNormalizeLabel(input, MaximumRankTitleLength, out title) && title.Length > 0;

    /// <summary>Two to five upper-case letters or digits.</summary>
    public static bool TryNormalizeTag(string? input, out string tag)
    {
        tag = string.Empty;
        if (input == null)
            return false;
        var trimmed = input.Trim().ToUpperInvariant();
        if (trimmed.Length is < MinimumTagLength or > MaximumTagLength)
            return false;
        foreach (var character in trimmed)
        {
            if (character is not (>= 'A' and <= 'Z' or >= '0' and <= '9'))
                return false;
        }
        tag = trimmed;
        return true;
    }

    /// <summary>Plain text with paragraphs and no control or formatting characters.</summary>
    public static bool TryNormalizeDescription(string? input, out string description) =>
        TryNormalizeText(input, MaximumDescriptionLength, out description);

    /// <summary>An applicant's reasons for joining: plain lines of text, empty allowed.</summary>
    public static bool TryNormalizeApplication(string? input, out string message) =>
        TryNormalizeText(input, MaximumApplicationLength, out message);

    private static bool TryNormalizeText(string? input, int maximum, out string description)
    {
        description = string.Empty;
        if (input == null)
            return true;
        if (input.Length > maximum * 2)
            return false;
        var normalized = input.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (normalized.Length > maximum)
            return false;
        for (var index = 0; index < normalized.Length; index++)
        {
            if (char.IsControl(normalized[index]) && normalized[index] != '\n' ||
                char.GetUnicodeCategory(normalized, index) == UnicodeCategory.Format)
                return false;
        }
        description = normalized;
        return true;
    }

    /// <summary>The place of a member whose rank no longer exists: below every rank.</summary>
    public const int NoRank = int.MaxValue;

    /// <summary>
    /// Whether one place in the rank tree manages another: the owner (null) everyone else, a rank only the ranks under it.
    /// <paramref name="parents"/> holds the rank each one answers to, null for directly under the owner.
    /// </summary>
    public static bool Outranks(IReadOnlyDictionary<int, int?> parents, int? actor, int? target)
    {
        if (target is not { } place || actor == place)
            return false;
        if (place == NoRank)
            return actor is not { } ranked || parents.ContainsKey(ranked);
        if (actor is not { } editor)
            return parents.ContainsKey(place);
        return Climb(parents, place, editor) is (true, true);
    }

    /// <summary>
    /// Whether an editor may put a rank under a parent (null for the owner): the parent has to be the editor or in the editor's
    /// branch, and neither the rank itself nor below it. A null <paramref name="rank"/> is one not made yet.
    /// </summary>
    public static bool CanPlaceUnder(IReadOnlyDictionary<int, int?> parents, int? actor, int? rank, int? parent)
    {
        if (parent is not { } above)
            return actor == null;
        if (above == rank || actor is { } editor && editor != above && !Outranks(parents, editor, above))
            return false;
        // An unknown parent, such as another company's, never leads to the owner.
        return Climb(parents, above, rank ?? NoRank) is (false, true);
    }

    /// <summary>Each rank's parent, with null in place of one that isn't in the list or that closes a loop.</summary>
    public static Dictionary<int, int?> MendParents(IReadOnlyList<(int Id, int? Parent)> ranks)
    {
        var parents = new Dictionary<int, int?>();
        foreach (var (id, parent) in ranks)
            parents[id] = parent;
        foreach (var (id, parent) in ranks)
        {
            if (parent is { } above && (!parents.ContainsKey(above) || Climb(parents, id, id).Passed))
                parents[id] = null;
        }
        return parents;
    }

    /// <summary>
    /// The places in the list, level by level from the owner, with siblings in the order they came. The last is the rank
    /// furthest from the owner, where new members start.
    /// </summary>
    public static List<int> LevelOrder(IReadOnlyList<(int Id, int? Parent)> ranks)
    {
        var order = new List<int>();
        AddUnder(null);
        for (var next = 0; next < order.Count; next++)
            AddUnder(ranks[order[next]].Id);
        // Nothing is dropped, even a rank that never leads to the owner.
        for (var index = 0; index < ranks.Count; index++)
        {
            if (!order.Contains(index))
                order.Add(index);
        }
        return order;

        void AddUnder(int? parent)
        {
            for (var index = 0; index < ranks.Count; index++)
            {
                if (ranks[index].Parent == parent)
                    order.Add(index);
            }
        }
    }

    /// <summary>Follows a rank's parents up: whether they pass a given rank, and whether they end at the owner.</summary>
    private static (bool Passed, bool Rooted) Climb(IReadOnlyDictionary<int, int?> parents, int rank, int sought)
    {
        var passed = false;
        // No line is longer than the number of ranks, so a loop runs out of steps.
        for (var step = 0; step < parents.Count; step++)
        {
            if (!parents.TryGetValue(rank, out var parent))
                return (passed, false);
            if (parent is not { } above)
                return (passed, true);
            passed |= above == sought;
            rank = above;
        }
        return (passed, false);
    }

    /// <summary>Whether a rank's withdrawal today stays within its daily cap; the owner has none.</summary>
    public static bool WithinWithdrawCap(bool owner, int cap, int withdrawnToday, int amount) =>
        owner || amount <= cap - withdrawnToday;

    /// <summary>The darkest perceived brightness a company colour may show on radar.</summary>
    public const float MinimumRadarLuminance = 0.4f;

    /// <summary>A company colour lifted toward white until it reads on the dark radar; brighter colours are unchanged.</summary>
    public static Color RadarColour(Color colour)
    {
        var luminance = Luminance(colour);
        if (luminance >= MinimumRadarLuminance)
            return colour;
        var lift = (MinimumRadarLuminance - luminance) / (1f - luminance);
        return Color.InterpolateBetween(colour, new Color(1f, 1f, 1f, colour.A), lift);
    }

    /// <summary>Perceived brightness of a colour, from 0 to 1.</summary>
    public static float Luminance(Color colour) => colour.R * 0.299f + colour.G * 0.587f + colour.B * 0.114f;

    private static bool TryNormalizeLabel(string? input, int maximum, out string label)
    {
        label = string.Empty;
        if (input == null || input.Length > maximum * 2)
            return false;
        foreach (var character in input)
        {
            if (!char.IsLetterOrDigit(character) && " -'.,&/()!".IndexOf(character) < 0)
                return false;
        }
        var cleaned = string.Join(' ', input.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length > maximum)
            return false;
        if (cleaned.Length > 0)
        {
            var hasText = false;
            foreach (var character in cleaned)
                hasText |= char.IsLetterOrDigit(character);
            if (!hasText)
                return false;
        }
        label = cleaned;
        return true;
    }
}
