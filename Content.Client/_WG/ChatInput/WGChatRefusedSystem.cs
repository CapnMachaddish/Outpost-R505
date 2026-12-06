using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.ChatInput;
using Robust.Client.UserInterface;

namespace Content.Client._WG.ChatInput;

/// <summary>Hands the server's word that a message was refused to the chat, which puts the text back and flashes.</summary>
public sealed partial class WGChatRefusedSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGChatRefusedEvent>(_ => _ui.GetUIController<ChatUIController>().WgOnRefused());
    }
}
