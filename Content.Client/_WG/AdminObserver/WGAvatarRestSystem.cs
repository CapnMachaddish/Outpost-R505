using Content.Shared._White.Standing;
using Content.Shared._WG.AdminObserver;
using Content.Shared.Input;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Client._WG.AdminObserver;

/// <summary>The rest key, pressed in a manifested avatar that has a rest pose, asks the server to lie it down or get it up.</summary>
public sealed partial class WGAvatarRestSystem : SharedWGAvatarRestSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private InputSystem _input = default!;

    public override void Initialize()
    {
        base.Initialize();

        // The laying-down system takes the key from everyone, so this must be asked first.
        CommandBinds.Builder
            .BindBefore(ContentKeyFunctions.ToggleStanding,
                new PointerInputCmdHandler(OnRestKey, outsidePrediction: true),
                typeof(SharedLayingDownSystem))
            .Register<WGAvatarRestSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGAvatarRestSystem>();
    }

    /// <summary>Whether the local player's avatar took the rest key. Anyone else's press goes on to the laying-down system.</summary>
    public bool TryToggleLocal()
    {
        if (_player.LocalEntity is not { } local
            || !TryComp<WGManifestedComponent>(local, out var manifested)
            || !TryGetRest(manifested, out _))
        {
            return false;
        }

        RaiseNetworkEvent(new WGAvatarToggleRestEvent());
        return true;
    }

    private bool OnRestKey(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        return !_input.Predicted && TryToggleLocal();
    }
}
