using Content.Client._WG.BodyRig;
using Content.Client.Humanoid;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceSlime;

/// <summary>
/// Draws a slime's drink over its skin: the body, and the hair and markings that have the skin's own colour. Wounds,
/// clothing, underwear and anatomy keep their colours.
/// </summary>
public sealed partial class WGDrinkTintVisualsSystem : EntitySystem
{
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);

    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDrinkTintComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGDrinkTintComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGDrinkTintComponent, HumanoidMarkingsAppliedEvent>(OnDrawn);
    }

    private void OnState(Entity<WGDrinkTintComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.Tint != null || ent.Comp.Drawn > 0f)
            _humanoid.RefreshMarkings(ent);
    }

    private void OnShutdown(Entity<WGDrinkTintComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Drawn <= 0f || TerminatingOrDeleted(ent))
            return;

        // The body is redrawn while the component still counts, so the colour goes first.
        ent.Comp.Tint = null;
        _humanoid.RefreshMarkings(ent);
    }

    /// <summary>The body was just drawn in its own colours.</summary>
    private void OnDrawn(Entity<WGDrinkTintComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        var shift = ent.Comp.Shift(_timing.CurTime);
        ent.Comp.Drawn = shift;
        if (shift <= 0f || ent.Comp.Tint is not { } tint || !TryComp<SpriteComponent>(ent, out var spriteComp) ||
            !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid))
            return;

        Entity<SpriteComponent?> sprite = (ent.Owner, spriteComp);
        var skin = humanoid.SkinColor;
        var mixed = Color.InterpolateBetween(skin, tint, shift);

        foreach (var layer in humanoid.BaseLayers.Keys)
        {
            if (layer is not (HumanoidVisualLayers.Genital or HumanoidVisualLayers.Penis or HumanoidVisualLayers.Breasts) &&
                _sprite.LayerMapTryGet(sprite, layer, out var index, false))
                Dye(sprite, index, skin, mixed);
        }

        foreach (var (category, list) in humanoid.MarkingSet.Markings)
        {
            if (category is MarkingCategories.Genital or MarkingCategories.UndergarmentTop or MarkingCategories.UndergarmentBottom
                or MarkingCategories.UndergarmentSocks)
                continue;

            foreach (var marking in list)
            {
                if (!_markings.TryGetMarking(marking, out var prototype))
                    continue;

                foreach (var part in prototype.Sprites)
                {
                    if (part is SpriteSpecifier.Rsi rsi &&
                        _sprite.LayerMapTryGet(sprite, $"{prototype.ID}-{rsi.RsiState}", out var index, false))
                        Dye(sprite, index, skin, mixed);
                }
            }
        }

        // A custom body is one painted picture, so the colour washes over all of it.
        var wash = Color.InterpolateBetween(Color.White, tint, shift);
        foreach (var key in new[] { BodyRigSystem.BehindKey, BodyRigSystem.BodyKey, BodyRigSystem.FrontKey })
        {
            if (!_sprite.LayerMapTryGet(sprite, key, out var index, false))
                continue;

            _sprite.LayerSetColor(sprite, index, wash);
            // Parts that move by themselves are drawn in layers of their own over it.
            for (var i = 1; _sprite.LayerMapTryGet(sprite, BodyRigSystem.SliceKey(key, i), out var slice, false); i++)
            {
                _sprite.LayerSetColor(sprite, slice, wash);
            }
        }
    }

    private void Dye(Entity<SpriteComponent?> sprite, int index, Color skin, Color mixed)
    {
        if (_sprite.TryGetLayer(sprite, index, out var layer, false) && SameColour(layer.Color, skin))
            _sprite.LayerSetColor(sprite, index, mixed.WithAlpha(layer.Color.A));
    }

    private static bool SameColour(Color a, Color b)
    {
        return a.RByte == b.RByte && a.GByte == b.GByte && a.BByte == b.BByte;
    }

    /// <summary>Redraws a body when its colour has faded by another step.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TickInterval;
        var query = EntityQueryEnumerator<WGDrinkTintComponent>();
        while (query.MoveNext(out var uid, out var tint))
        {
            if (tint.Drawn > 0f && !MathHelper.CloseTo(tint.Drawn, tint.Shift(_timing.CurTime)))
                _humanoid.RefreshMarkings(uid);
        }
    }
}
