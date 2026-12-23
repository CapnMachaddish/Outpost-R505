using Content.Client.Alerts;
using Content.Client.UserInterface.Systems.Alerts.Controls;
using Content.Shared._WG.DownedFriend;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.DownedFriend;

/// <summary>Turns the alert's arrow toward the downed friend, as seen on this player's screen.</summary>
public sealed partial class WGDownedFriendSystem : SharedWGDownedFriendSystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDownedFriendSenseComponent, UpdateAlertSpriteEvent>(OnUpdateAlert);
    }

    private void OnUpdateAlert(Entity<WGDownedFriendSenseComponent> ent, ref UpdateAlertSpriteEvent args)
    {
        if (args.Alert.ID == ent.Comp.Alert.Id)
            _sprite.LayerSetRotation(args.SpriteViewEnt.AsNullable(), AlertVisualLayers.Base, ent.Comp.Way + _eye.CurrentEye.Rotation);
    }
}
