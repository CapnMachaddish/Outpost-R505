using Content.Shared._WG.RaceReptilian;

namespace Content.Server.Carrying;

public sealed partial class CarryingSystem
{
    [Dependency] private WGSlipperySystem _wgSlippery = default!;

    /// <summary>Whether the body just slipped out of this carrier's hold.</summary>
    private bool WgSlipped(EntityUid carrier, EntityUid carried)
    {
        return _wgSlippery.Slipped(carried, carrier);
    }
}
