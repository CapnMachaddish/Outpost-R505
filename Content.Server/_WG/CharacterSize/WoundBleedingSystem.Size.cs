using Content.Shared._WG.BodyRig;

namespace Content.Shared._Onyx.Wounds;

// A larger body bleeds faster from each wound (CharacterSize).
public sealed partial class WoundBleedingSystem
{
    [Dependency] private BodyRigShapeSystem _wgSize = default!;

    /// <summary>How much faster a wound on this part bleeds for the size of the body it is on.</summary>
    private float WgSizeBleeding(EntityUid part)
    {
        return TryGetBody(part, out var body) ? _wgSize.Bleeding(body) : 1f;
    }
}
