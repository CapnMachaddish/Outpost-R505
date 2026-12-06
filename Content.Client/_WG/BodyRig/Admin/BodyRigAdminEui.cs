using Content.Client.Eui;
using Content.Shared._WG.BodyRig;
using Content.Shared.Eui;

namespace Content.Client._WG.BodyRig.Admin;

/// <summary>Client half of the admin library of custom bodies and parts.</summary>
public sealed class BodyRigAdminEui : BaseEui
{
    private readonly BodyRigAdminWindow _window = new();
    private bool _closed;

    public BodyRigAdminEui()
    {
        _window.OnClose += () =>
        {
            if (!_closed)
                SendMessage(new CloseEuiMessage());
        };
        _window.OnSearch += (filter, part, search, page) => SendMessage(new BodyRigAdminSearchMessage(filter, part, search, page));
        _window.OnAct += (action, row) => SendMessage(new BodyRigAdminActionMessage(action, row.Hash, row.Owner));
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is BodyRigAdminEuiState library)
            _window.SetState(library);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is BodyRigAdminArtMessage art)
            _window.SetArt(art.Hash, art.Data);
    }

    public override void Closed()
    {
        _closed = true;
        _window.Close();
    }
}
