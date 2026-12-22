using Content.Shared.Preferences.Loadouts;

namespace Content.Shared.Station;

public abstract partial class SharedStationSpawningSystem
{
    /// <summary>What the last <c>EquipStartingGear</c> call spawned, so a loadout's text lands on that very item.</summary>
    protected readonly List<EntityUid> WgSpawned = new();

    /// <summary>Gives the item a loadout just spawned the name and description the player wrote. Only the server keeps them.</summary>
    protected virtual void ApplyWGCustomText(EntityUid wearer, LoadoutPrototype proto, Loadout loadout)
    {
    }
}
