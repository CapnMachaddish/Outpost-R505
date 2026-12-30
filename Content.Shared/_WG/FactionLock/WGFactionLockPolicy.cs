using System.Linq;
using Content.Shared._Mono.Company;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Access;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.FactionLock;

/// <summary>Rules for per-character faction locks and Vagrant-only player company eligibility.</summary>
public static class WGFactionLockPolicy
{
    /// <summary>Non-Vagrant factions that remain freely hoppable and never lock a character.</summary>
    private static readonly HashSet<string> CivilianFactions = new(StringComparer.Ordinal)
    {
        "Colonial",
    };

    /// <summary>The access that marks a job as one of Caelestinus' command posts, such as the Overseer.</summary>
    private static readonly ProtoId<AccessLevelPrototype> CommandPostAccess = "CaelestinusCommand";

    /// <summary>Lockable factions that share a lock: a character locked to one may also join the others.</summary>
    private static readonly string[][] Alliances =
    {
        new[] { "USSP", "MMC" },
    };

    /// <summary>Whether two lock factions are the same faction or allies.</summary>
    public static bool SameSide(string first, string second) =>
        first == second || Alliances.Any(alliance => alliance.Contains(first) && alliance.Contains(second));

    /// <summary>Whether a job's assigned company is strictly Vagrant (no faction), making player companies active.</summary>
    public static bool IsVagrant(string? assignedCompany) => WGCompanyFamily.Of(assignedCompany).Length == 0;

    /// <summary>The faction id a job locks a character to, or null for civilian jobs (Vagrant, Colonial).</summary>
    public static string? LockedFactionOf(string? assignedCompany)
    {
        var faction = WGCompanyFamily.Of(assignedCompany);
        return faction.Length == 0 || CivilianFactions.Contains(faction) ? null : faction;
    }

    /// <summary>Whether a character with <paramref name="lockedFaction"/> may play a job with <paramref name="jobAssignedCompany"/>.</summary>
    public static bool IsAllowed(string? lockedFaction, string? jobAssignedCompany)
    {
        var jobFaction = LockedFactionOf(jobAssignedCompany);
        return jobFaction == null || string.IsNullOrEmpty(lockedFaction) || SameSide(lockedFaction, jobFaction);
    }

    /// <summary>
    /// Whether a character with <paramref name="lockedFaction"/> may play a job. A character of another faction may work on
    /// Caelestinus, but not in one of its command posts.
    /// </summary>
    public static bool IsAllowed(string? lockedFaction, JobPrototype job) =>
        IsAllowed(lockedFaction, job.AssignedCompany.Id) && (string.IsNullOrEmpty(lockedFaction) || !IsCommandPost(job));

    /// <summary>Whether a job is one of Caelestinus' command posts.</summary>
    public static bool IsCommandPost(JobPrototype job) =>
        CivilianFactions.Contains(WGCompanyFamily.Of(job.AssignedCompany.Id)) && job.Access.Contains(CommandPostAccess);

    /// <summary>Every faction some job locks characters to, by name.</summary>
    public static IEnumerable<string> LockableFactions(IPrototypeManager prototypes) =>
        prototypes.EnumeratePrototypes<JobPrototype>()
            .Select(job => LockedFactionOf(job.AssignedCompany.Id))
            .OfType<string>()
            .Distinct()
            .OrderBy(faction => DisplayName(faction, prototypes), StringComparer.CurrentCultureIgnoreCase);

    /// <summary>Human-readable name for a faction id, falling back to the raw id.</summary>
    public static string DisplayName(string factionId, IPrototypeManager prototypes) =>
        prototypes.TryIndex<CompanyPrototype>(factionId, out var company) && company.Name.Length > 0
            ? company.Name
            : factionId;
}
