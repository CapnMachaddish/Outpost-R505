using System.Linq;
using Content.Shared._Mono.Company;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Roles;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Ghost;

/// <summary>A faction as the ghost menu shows it: a few letters, its name and its own colour.</summary>
public readonly record struct GhostOrbitFaction(string Tag, string Name, Color? Color);

/// <summary>
/// The factions of the ghost menu. The server names those in its list by this and the client the ones it lists with nobody in
/// them, so that a faction looks the same before and after its first member arrives.
/// </summary>
public static class GhostOrbitFactions
{
    /// <summary>Companies that players aren't told of, so the filter doesn't list them by itself.</summary>
    private static readonly HashSet<string> Covert = new() { "Underground", "WGUnderground" };

    /// <summary>The faction a company belongs to, or null for no company.</summary>
    public static GhostOrbitFaction? Of(IPrototypeManager prototypes, ILocalizationManager loc, string? company)
    {
        var family = WGCompanyFamily.Of(company);
        if (family.Length == 0)
            return null;

        // A family's own id names it when it is a company (TSF, PDV); otherwise the company itself does.
        var source = prototypes.TryIndex<CompanyPrototype>(family, out var root) ? root
            : prototypes.TryIndex<CompanyPrototype>(company ?? family, out var own) ? own
            : null;
        var name = loc.TryGetString($"wg-ghost-orbit-faction-{family.ToLowerInvariant()}", out var named) ? named : source?.Name ?? family;
        var tag = loc.TryGetString($"wg-ghost-orbit-tag-{family.ToLowerInvariant()}", out var letters) ? letters : ShortTag(name);
        return new GhostOrbitFaction(tag, name, source?.Color);
    }

    /// <summary>Every faction that a job belongs to and that players may know of, by its letters.</summary>
    public static List<GhostOrbitFaction> WithJobs(IPrototypeManager prototypes, ILocalizationManager loc)
    {
        var companies = new Dictionary<string, string>();
        foreach (var job in prototypes.EnumeratePrototypes<JobPrototype>().OrderBy(job => job.ID, StringComparer.Ordinal))
        {
            var family = WGCompanyFamily.Of(job.AssignedCompany.Id);
            if (family.Length > 0 && !Covert.Contains(family))
                companies.TryAdd(family, job.AssignedCompany.Id);
        }

        var factions = new List<GhostOrbitFaction>();
        foreach (var company in companies.Values)
        {
            if (Of(prototypes, loc, company) is { } faction)
                factions.Add(faction);
        }

        return factions.OrderBy(faction => faction.Tag, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>A tag for a faction that has none of its own: its initials, or the start of a one-word name.</summary>
    private static string ShortTag(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tag = words.Length > 1 ? string.Concat(words.Take(4).Select(word => word[..1])) : name[..Math.Min(4, name.Length)];
        return tag.ToUpperInvariant();
    }
}
