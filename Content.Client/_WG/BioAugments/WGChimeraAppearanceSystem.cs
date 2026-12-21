using Content.Client._WG.BodyRig;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.BioAugments;

/// <summary>Layer permanent Chimera traits on the existing body without editing its markings.</summary>
public sealed partial class WGChimeraAppearanceSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private BodyRigSystem _rig = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string Orchids = "_HL/Mobs/Customization/Synth/Orchids/";
    private const string Meridian = "_WG/MeridianMarkings/";
    private const string Wings = Meridian + "wings.rsi";
    private const string Flesh = "wg-chimera-flesh";
    private const string FleshBehind = "wg-chimera-flesh-behind";
    private static readonly Color Veins = Color.FromHex("#B12C52");
    private static readonly Color Chitin = Color.FromHex("#D18470");
    private static readonly Color Rest = Color.FromHex("#AE3254");
    private static readonly Color Beat = Color.FromHex("#FF8274");

    /// <summary>A null insertion point puts the far side of the growth behind the entire body.</summary>
    private sealed record Trait(byte Tier, string Key, string Path, string State, Color Tint,
        string? Before, BodyRigAnchorSlot Anchor = BodyRigAnchorSlot.Back);

    private static readonly Trait[] Traits =
    {
        new(1, "wg-chimera-face", Orchids + "head.rsi", "fracture", Veins, "jumpsuit", BodyRigAnchorSlot.Head),
        new(1, "wg-chimera-veins", Orchids + "chest.rsi", "fracture", Veins, "jumpsuit"),
        new(2, "wg-chimera-left", Meridian + "body_arms.rsi", "chitin_l_arm", Chitin, "belt"),
        new(2, "wg-chimera-right", Meridian + "body_arms.rsi", "chitin_r_arm", Chitin, "belt"),
        new(3, "wg-chimera-tips-behind", Wings, "spiderlegs_segmented_tertiary_BEHIND", Color.Wheat, null),
        new(3, "wg-chimera-spines-behind", Wings, "spiderlegs_segmented_secondary_BEHIND", Chitin, null),
        new(3, FleshBehind, Wings, "spiderlegs_segmented_primary_BEHIND", Rest, null),
        new(3, Flesh, Wings, "spiderlegs_segmented_primary", Rest, "head"),
        new(3, "wg-chimera-spines", Wings, "spiderlegs_segmented_secondary", Chitin, "head"),
        new(3, "wg-chimera-tips", Wings, "spiderlegs_segmented_tertiary", Color.Wheat, "head"),
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChimeraAppearanceComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGChimeraAppearanceComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGChimeraAppearanceComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<WGChimeraAppearanceComponent> ent, ref ComponentStartup args)
        => SetTier(ent, ent.Comp.Tier);

    private void OnState(Entity<WGChimeraAppearanceComponent> ent, ref AfterAutoHandleStateEvent args)
        => SetTier(ent, ent.Comp.Tier);

    private void OnShutdown(Entity<WGChimeraAppearanceComponent> ent, ref ComponentShutdown args)
        => SetTier(ent, 0);

    /// <summary>Keep existing layers when changing tier so equipment and rig anchors stay intact.</summary>
    private void SetTier(EntityUid uid, byte tier)
    {
        TryComp<SpriteComponent>(uid, out var sprite);
        foreach (var trait in Traits)
        {
            if (tier < trait.Tier ||
                trait.Key == "wg-chimera-left" && !Comp<WGChimeraAppearanceComponent>(uid).LeftArm ||
                trait.Key == "wg-chimera-right" && !Comp<WGChimeraAppearanceComponent>(uid).RightArm)
            {
                _rig.Unfollow(uid, trait.Key);
                if (sprite != null)
                    _sprite.RemoveLayer((uid, sprite), trait.Key, false);
                continue;
            }

            if (sprite == null || _sprite.LayerMapTryGet((uid, sprite), trait.Key, out _, false))
                continue;

            int? index = 0;
            if (trait.Before != null)
                index = _sprite.LayerMapTryGet((uid, sprite), trait.Before, out var anchor, false) ? anchor : null;

            var spec = new SpriteSpecifier.Rsi(new ResPath(trait.Path), trait.State);
            var layer = _sprite.AddLayer((uid, sprite), spec, index);
            _sprite.LayerMapSet((uid, sprite), trait.Key, layer);
            _sprite.LayerSetColor((uid, sprite), layer, trait.Tint);
            _rig.FollowBody(uid, trait.Key, trait.Anchor);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        var phase = (float) (_timing.CurTime.TotalSeconds % 1);
        var pulse = MathF.Max(0f, 1f - 5f * MathF.Abs(phase - 0.2f));
        var tint = Color.InterpolateBetween(Rest, Beat, pulse);
        var query = EntityQueryEnumerator<WGChimeraAppearanceComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var appearance, out var sprite))
        {
            if (appearance.Tier < 3)
                continue;

            _sprite.LayerSetColor((uid, sprite), Flesh, tint);
            _sprite.LayerSetColor((uid, sprite), FleshBehind, tint);
        }
    }
}
