using Content.Shared._WG.CharacterSize;
using Content.Shared.Buckle.Components;

namespace Content.Shared.Buckle;

public abstract partial class SharedBuckleSystem
{
    [Dependency] private SharedCharacterSizeSystem _sizes = default!;

    /// <summary>Reserve a temporary strap for the rider who accepted this offer.</summary>
    public bool StartRide(EntityUid carrier, EntityUid rider)
    {
        if (HasComp<StrapComponent>(carrier) || !TryComp<BuckleComponent>(rider, out var buckle))
            return false;

        var strap = AddComp<StrapComponent>(carrier);
        strap.BuckleOnInteractHand = false;
        strap.Size = buckle.Size;
        if (TryBuckle(rider, rider, carrier, buckle))
            return true;

        RemComp<StrapComponent>(carrier);
        return false;
    }
}
