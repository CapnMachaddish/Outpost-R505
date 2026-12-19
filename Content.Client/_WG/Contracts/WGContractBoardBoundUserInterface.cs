using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Contracts;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Contracts;

/// <summary>The contract board's window. Its state comes as a message to this viewer alone.</summary>
public sealed class WGContractBoardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGContractBoardWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGContractBoardWindow>();
        _window.SetInfoFromEntity(EntMan, Owner);
        _window.OnAccept += (id, join) => SendMessage(new WGContractAcceptMessage(id, join));
        _window.OnAbandon += id => SendMessage(new WGContractAbandonMessage(id));
        _window.OnFavour += (favour, id, from, to) => SendMessage(new WGContractFavourMessage(favour, id, from, to));
        _window.OnCallIn += id => SendMessage(new WGContractCallInMessage(id));
        SendMessage(new WGContractRefreshMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is WGContractBoardStateMessage state)
            _window?.UpdateState(state.State);
    }
}
