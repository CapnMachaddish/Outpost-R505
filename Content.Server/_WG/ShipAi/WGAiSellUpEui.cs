using Content.Server.EUI;
using Content.Shared._WG.ShipAi;
using Content.Shared.Eui;

namespace Content.Server._WG.ShipAi;

/// <summary>The window in which an AI sells the ship it lives in.</summary>
public sealed class WGAiSellUpEui : BaseEui
{
    private readonly EntityUid _ai;
    private readonly EntityUid _helm;
    private readonly WGAiSellUpSystem _system;

    public WGAiSellUpEui(EntityUid ai, EntityUid helm, WGAiSellUpSystem system)
    {
        _ai = ai;
        _helm = helm;
        _system = system;
    }

    public override void Opened()
    {
        base.Opened();
        _system.Track(this);
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _system.Untrack(this);
    }

    public override EuiStateBase GetNewState()
    {
        return _system.GetAnswer(Player, _ai, _helm);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (msg is not WGAiSellUpMessage || IsShutDown)
            return;

        // The window belongs to the player; the ship belongs to the AI they were when they opened it.
        var sold = Player.AttachedEntity != _ai ? true : _system.Attempt(Player, _ai, _helm);
        if (sold == false)
            StateDirty();
        else if (sold == true && !IsShutDown)
            Close();
    }
}
