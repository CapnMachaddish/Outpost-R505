using Content.Server.EUI;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Eui;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>The window in which somebody sees to their homes.</summary>
public sealed class WGDenHomesEui(WGDenHomeSystem homes) : BaseEui
{
    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState() => homes.Seen(Player.UserId);

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is WGDenHomesMessage wish)
            SendMessage(new WGDenHomesAnswer(homes.Act(Player, wish)));
    }

    public override void Closed()
    {
        base.Closed();
        homes.Forget(this);
    }
}
