using Content.Server.EUI;
using Content.Shared._WG.RaceSkrell.Depth;
using Content.Shared.Eui;

namespace Content.Server._WG.RaceSkrell.Depth;

/// <summary>A Skrell's own window onto its insights.</summary>
public sealed class WGSkrellDepthEui(WGSkrellDepthSystem depths, EntityUid uid) : BaseEui
{
    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState() => depths.GetState(uid);

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGSkrellDeepenMessage message || Player.AttachedEntity != uid)
            return;

        depths.TryDeepen(uid, message.Id);
        StateDirty();
    }
}
