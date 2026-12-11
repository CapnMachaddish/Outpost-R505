using Content.Shared._WG.SuitTank;
using Content.Shared.Body.Components;

namespace Content.Shared.Atmos.EntitySystems;

public abstract partial class SharedGasTankSystem
{
    [Dependency] private WGSuitTankStorageSystem _suitTank = default!;

    /// <summary>
    /// Gets the internals of whoever wears the suit holding this tank.
    /// </summary>
    private bool TryGetSuitWearerInternals(EntityUid tank, out EntityUid? internalsUid, out InternalsComponent? internalsComp)
    {
        internalsUid = null;
        internalsComp = null;

        if (!_suitTank.TryGetWearer(tank, out var wearer) || !TryComp(wearer, out internalsComp))
            return false;

        internalsUid = wearer;
        return true;
    }

    /// <summary>
    /// Whether the tank has its own connect delay. A hardsuit's built-in tank has none, and isn't held up by it.
    /// </summary>
    private bool HasGasTankDelay(EntityUid tank)
    {
        return _delay.TryGetDelayInfo(tank, out _, id: GasTankDelay);
    }
}
