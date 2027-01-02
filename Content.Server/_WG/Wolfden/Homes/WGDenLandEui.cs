using Content.Server._WG.Shapes;
using Content.Server.EUI;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Eui;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>Asks somebody what the land around their home is to be like. To close the window leaves it to chance.</summary>
public sealed class WGDenLandEui(List<(string Id, string Name)> shapes, Action<ProtoId<WGLandShapePrototype>?> answer) : BaseEui
{
    private bool _answered;

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState() => new WGDenLandEuiState(shapes);

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is WGDenLandMessage picked)
            Answer(picked.Shape);
        if (!IsShutDown)
            Close();
    }

    public override void Closed()
    {
        base.Closed();
        Answer(null);
    }

    /// <summary>Closes the window without an answer, as there is nothing left to choose.</summary>
    public void Withdraw()
    {
        _answered = true;
        if (!IsShutDown)
            Close();
    }

    private void Answer(string? shape)
    {
        if (_answered)
            return;

        _answered = true;
        ProtoId<WGLandShapePrototype>? picked = null;
        if (shape != null)
            picked = shape;

        answer(picked);
    }
}
