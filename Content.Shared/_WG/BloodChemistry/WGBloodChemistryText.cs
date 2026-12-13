using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BloodChemistry;

/// <summary>Player-facing phrases built from a blood chemistry.</summary>
public static class WGBloodChemistryText
{
    /// <summary>The chemistry's restoration chemicals as a phrase, the primary first; empty when it has none.</summary>
    public static string Restoration(IPrototypeManager proto, WGBloodChemistryPrototype chemistry)
    {
        var names = new List<string>();
        foreach (var id in chemistry.Restoration)
        {
            if (proto.TryIndex(id, out ReagentPrototype? reagent))
                names.Add(reagent.LocalizedName);
        }

        if (names.Count == 0)
            return string.Empty;

        if (names.Count == 1)
            return names[0];

        var alternatives = names[1];
        for (var i = 2; i < names.Count; i++)
        {
            alternatives = Loc.GetString("wg-blood-chemistry-restoration-or",
                ("first", alternatives),
                ("second", names[i]));
        }

        return Loc.GetString("wg-blood-chemistry-restoration-alternatives",
            ("primary", names[0]),
            ("alternatives", alternatives));
    }
}
