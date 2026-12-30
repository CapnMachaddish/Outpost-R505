using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.RCD;
using Content.Shared.RCD.Components;
using Content.Shared.RCD.Systems;
using Robust.Client.Placement;
using Robust.Client.Player;
using Robust.Shared.Enums;

namespace Content.Client.RCD;

public sealed partial class RCDConstructionGhostSystem : EntitySystem
{
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private RCDSystem _rcdSystem = default!;
    [Dependency] private PlacementSystem _placementManager = default!; // WOLFGATE(EngineCompat): engine v299 replaced IPlacementManager with PlacementSystem

    private string _placementMode = typeof(AlignRCDConstruction).Name;
    private Direction _placementDirection = default;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Get current placer data
        var placerEntity = _placementManager.CurrentPermission?.MobUid;
        var placerProto = _placementManager.CurrentPermission?.EntityType;
        var placerIsRCD = HasComp<RCDComponent>(placerEntity);

        // Exit if erasing or the current placer is not an RCD (build mode is active)
        if (_placementManager.Eraser || (placerEntity != null && !placerIsRCD))
            return;

        // Determine if player is carrying an RCD in their active hand
        var player = _playerManager.LocalSession?.AttachedEntity;

        if (!TryComp<HandsComponent>(player, out var hands))
            return;

        var heldEntity = hands.ActiveHand?.HeldEntity;

        if (!TryComp<RCDComponent>(heldEntity, out var rcd))
        {
            // If the player was holding an RCD, but is no longer, cancel placement
            if (placerIsRCD)
                _placementManager.Clear();

            return;
        }

        // Update the direction the RCD prototype based on the placer direction
        if (_placementDirection != _placementManager.Direction)
        {
            _placementDirection = _placementManager.Direction;
            RaiseNetworkEvent(new RCDConstructionGhostRotationEvent(GetNetEntity(heldEntity.Value), _placementDirection));
        }

        // If the placer has not changed, exit
        _rcdSystem.UpdateCachedPrototype(heldEntity.Value, rcd);

        var wgPrototype = _rcdSystem.WgPlacedPrototype(heldEntity.Value, rcd); // WOLFGATE(Construction): the pipe on the RPD's layer
        // WOLFGATE(Construction) START: a part without a prototype per pipe layer changes layer in place
        if (heldEntity == placerEntity && wgPrototype == placerProto)
        {
            WgShowPipeLayer(heldEntity.Value);
            return;
        }
        // WOLFGATE END

        // Create a new placer
        var newObjInfo = new PlacementInformation
        {
            MobUid = heldEntity.Value,
            PlacementOption = _placementMode,
            EntityType = wgPrototype, // WOLFGATE(Construction)
            Range = (int) Math.Ceiling(SharedInteractionSystem.InteractionRange),
            IsTile = (rcd.CachedPrototype.Mode == RcdMode.ConstructTile),
            UseEditorContext = false,
        };

        _placementManager.Clear();
        _placementManager.BeginPlacing(newObjInfo);
        WgShowPipeLayer(heldEntity.Value); // WOLFGATE(Construction)
    }
}
