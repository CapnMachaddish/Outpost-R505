using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Prototypes;

namespace Content.Server.Station.Systems;

public sealed partial class StationSpawningSystem
{
    /// <summary>The only loadout group a job that spawns as its own entity takes items from.</summary>
    private static readonly ProtoId<LoadoutGroupPrototype> BorgHats = "WGBorgHat";

    /// <summary>Puts the hat picked in a cyborg's loadout on its chassis.</summary>
    private void EquipBorgHat(EntityUid borg, RoleLoadout loadout)
    {
        if (!loadout.SelectedLoadouts.TryGetValue(BorgHats, out var picks) || !_prototypeManager.TryIndex(BorgHats, out var group))
            return;

        foreach (var pick in picks)
        {
            // Nothing is charged for a cyborg's loadout, so a priced item is never handed out.
            if (!group.Loadouts.Contains(pick.Prototype) || !_prototypeManager.TryIndex(pick.Prototype, out var hat) || hat.Price > 0)
                continue;

            EquipStartingGear(borg, hat, raiseEvent: false);
            ApplyWGGagsColors(borg, hat, pick);
            return;
        }
    }
}
