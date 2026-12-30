using Content.Server._WG.RaceOni.HoldOn;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleSystem
{
    [Dependency] private WGHoldOnSystem _wgHoldOn = default!;

    /// <summary>Whether a body holds on to the deck, or to an Oni who does, through a knock of this strength.</summary>
    private bool WgHoldsOn(EntityUid uid, bool hard)
    {
        return _wgHoldOn.TryEndure(uid, hard ? WGShipJolt.Crash : WGShipJolt.Bump);
    }
}
