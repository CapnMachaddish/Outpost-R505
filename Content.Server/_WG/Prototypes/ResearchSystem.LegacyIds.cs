using System.Linq;
using Content.Shared._WG.Prototypes;
using Content.Shared.Research.Components;

namespace Content.Server.Research.Systems;

public sealed partial class ResearchSystem
{
    /// <summary>Moves a saved database off removed technology and recipe ids, which would break its console.</summary>
    public void WGResolveLegacyIds(Entity<TechnologyDatabaseComponent> ent)
    {
        WGResolve(WGLegacyPrototypeIds.Technologies, ent.Comp.UnlockedTechnologies);
        WGResolve(WGLegacyPrototypeIds.Technologies, ent.Comp.CurrentTechnologyCards);
        WGResolve(WGLegacyPrototypeIds.LatheRecipes, ent.Comp.UnlockedRecipes);
    }

    private static void WGResolve(IReadOnlyDictionary<string, string> table, List<string> ids)
    {
        if (!ids.Any(table.ContainsKey))
            return;

        var resolved = new List<string>();
        foreach (var id in ids)
        {
            var current = WGLegacyPrototypeIds.Resolve(table, id);
            if (!resolved.Contains(current))
                resolved.Add(current);
        }

        ids.Clear();
        ids.AddRange(resolved);
    }
}
