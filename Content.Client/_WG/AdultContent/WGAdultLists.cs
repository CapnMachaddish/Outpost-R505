using Content.Shared.Chemistry.Reagent;
using Content.Shared.Traits;

namespace Content.Client._WG.AdultContent;

/// <summary>What a list, such as a guidebook page or the trait editor, leaves out while the local player has Adult content off.</summary>
public static class WGAdultLists
{
    public static bool Listed(ReagentPrototype reagent, IEntityManager entities)
    {
        return reagent.WgAdult == null || entities.System<WGAdultContentClientSystem>().Shows(reagent.WgAdultToggle);
    }

    public static bool Listed(TraitPrototype trait, IEntityManager entities)
    {
        return !trait.WgAdult || Showing(entities);
    }

    private static bool Showing(IEntityManager entities)
    {
        return entities.System<WGAdultContentClientSystem>().Showing;
    }
}
