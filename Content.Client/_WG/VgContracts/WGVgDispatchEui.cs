using System.Numerics;
using Content.Client.Eui;
using Content.Shared._WG.VgContracts;
using Content.Shared.Eui;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.VgContracts;

/// <summary>Camelot dispatch uses the PDA pages without sharing PDA state.</summary>
public sealed class WGVgDispatchEui : BaseEui
{
    private readonly DefaultWindow _window = new()
    {
        Title = Loc.GetString("wg-vg-contracts-dispatch"),
        MinSize = new Vector2(510, 420),
        SetSize = new Vector2(560, 600),
    };

    private readonly VgContractsFragment _page = new(true);

    public WGVgDispatchEui()
    {
        _window.Contents.AddChild(_page);
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _page.OnSend += message => SendMessage(new WGVgDispatchMessage(message));
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGVgDispatchState dispatch)
            _page.Display(dispatch.Book);
    }

    public override void Opened() => _window.OpenCentered();
    public override void Closed() => _window.Close();
}
