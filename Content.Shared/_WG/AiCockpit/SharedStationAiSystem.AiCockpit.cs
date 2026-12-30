using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>The last click of an AI, and whether its player was told in words why it does nothing.</summary>
    private (EntityUid Ai, GameTick Tick, bool Answered) _wgClick;

    /// <summary>Notes a click before it is carried out, for the plain "not responding" line.</summary>
    public void WGClicked(EntityUid ai, bool answered) => _wgClick = (ai, _timing.CurTick, answered);

    /// <summary>Whether an AI's click is being carried out.</summary>
    private bool WGIsClicking(EntityUid ai) => _wgClick.Ai == ai && _wgClick.Tick == _timing.CurTick;

    /// <summary>
    /// Whether the plain "not responding" line stays away: the server gave a reason in words, or this is the client, which can't
    /// know whether it will. Without a reason the server sends the line itself (<see cref="WGSayNotResponding"/>).
    /// </summary>
    private bool WGHoldsNotResponding(EntityUid ai) => WGIsClicking(ai) && (_net.IsClient || _wgClick.Answered);

    /// <summary>Sends the plain line for a click the client left to the server.</summary>
    private void WGSayNotResponding(EntityUid ai)
    {
        if (_net.IsServer && WGIsClicking(ai))
            _popup.PopupCursor(Loc.GetString("ai-device-not-responding"), ai, PopupType.MediumCaution);
    }
}
