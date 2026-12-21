using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._WG.BioAugments;

/// <summary>Draw the Avatar over the same body, leaving clothing, held items and injuries intact.</summary>
public sealed partial class WGChimeraMoltVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private BodyRigSystem _rig = default!;

    private const string Layer = "wg-avatar-molt";
    private static readonly SpriteSpecifier.Rsi Form =
        new(new ResPath("_WG/Fauna/Mobs/Sojourn/psi_large.rsi"), "dreaming_king");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChimeraMoltComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGChimeraMoltComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<WGChimeraMoltComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) ||
            _sprite.LayerMapTryGet((ent.Owner, sprite), Layer, out _, false))
            return;

        var body = (ent.Owner, sprite);
        var index = _sprite.AddLayer(body, Form);
        _sprite.LayerMapSet(body, Layer, index);
        _sprite.LayerSetScale(body, index, new Vector2(0.875f));
        _sprite.LayerSetOffset(body, index, new Vector2(0, 0.375f));
        _rig.FollowBody(ent.Owner, Layer, BodyRigAnchorSlot.Back);
    }

    private void OnShutdown(Entity<WGChimeraMoltComponent> ent, ref ComponentShutdown args)
    {
        _rig.Unfollow(ent.Owner, Layer);
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.RemoveLayer((ent.Owner, sprite), Layer, false);
    }
}
