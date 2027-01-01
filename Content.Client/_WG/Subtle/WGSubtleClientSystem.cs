using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.Subtle;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Input.Binding;

namespace Content.Client._WG.Subtle;

/// <summary>
/// The client's side of subtle emotes: the key and the verb open the Subtle composer, and the server's list of people
/// an AGS can name is kept here for the composer's target list.
/// </summary>
public sealed partial class WGSubtleClientSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly List<WGSubtleTarget> _targets = new();

    /// <summary>The people in view an AGS can name, as the server last listed them.</summary>
    public IReadOnlyList<WGSubtleTarget> Targets => _targets;

    /// <summary>The server sent a new list of targets.</summary>
    public event Action? TargetsChanged;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<WGSubtleOpenComposerEvent>(_ => OpenComposer());
        SubscribeNetworkEvent<WGSubtleTargetsEvent>(OnTargets);

        CommandBinds.Builder
            .Bind(WGSubtleKeys.WGOpenSubtle, InputCmdHandler.FromDelegate(_ => OpenComposer()))
            .Bind(WGSubtleKeys.WGOpenAgs, InputCmdHandler.FromDelegate(_ => OpenComposer(ags: true)))
            .Register<WGSubtleClientSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGSubtleClientSystem>();
    }

    /// <summary>Asks the server who is in view now; <see cref="TargetsChanged"/> follows.</summary>
    public void RequestTargets()
    {
        RaiseNetworkEvent(new WGSubtleTargetsRequestEvent());
    }

    /// <summary>
    /// Opens a Subtle composer from the main chat box, if the player's body can emote at all; <paramref name="ags"/>
    /// opens it on an AGS.
    /// </summary>
    public void OpenComposer(bool ags = false)
    {
        var chat = _ui.GetUIController<ChatUIController>();
        if ((chat.CanSendChannels & ChatSelectChannel.Subtle) == 0)
            return;

        foreach (var box in chat.Chats)
        {
            if (!box.Main)
                continue;

            box.ChatInput.WgOpenComposer(subtle: true, ags: ags);
            return;
        }
    }

    private void OnTargets(WGSubtleTargetsEvent ev)
    {
        SetTargets(ev.Targets);
    }

    /// <summary>
    /// Takes a new list of the people in view. An open composer asks every few seconds, so
    /// <see cref="TargetsChanged"/> is only raised when the list differs, and its target list isn't rebuilt under the
    /// cursor for nothing.
    /// </summary>
    public void SetTargets(List<WGSubtleTarget> targets)
    {
        if (_targets.SequenceEqual(targets))
            return;

        _targets.Clear();
        _targets.AddRange(targets);
        TargetsChanged?.Invoke();
    }
}
