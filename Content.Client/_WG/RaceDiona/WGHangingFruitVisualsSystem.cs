using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceDiona;

/// <summary>
/// Draws a Diona's ripe fruit in its branches, one spot for each. The spots fit the head in all four facings. The body's own scale sizes them,
/// and on a custom body they go where its hair does.
/// </summary>
public sealed partial class WGHangingFruitVisualsSystem : EntitySystem
{
    [Dependency] private BodyRigSystem _rig = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>The first layer of clothing that goes over the head and all that grows on it.</summary>
    private const string FirstCover = "balaclava";

    private static readonly Vector2 Scale = new(0.27f, 0.27f);

    /// <summary>Where each hangs, in pixels from the middle of the body. They go in this order, and are picked from the last.</summary>
    private static readonly Vector2[] Spots = { new(-4f, 13f), new(4f, 12f), new(0f, 15f) };

    /// <summary>How many can be told apart.</summary>
    public static int MaxShown => Spots.Length;

    /// <summary>The name of a fruit's layer.</summary>
    public static string LayerOf(int fruit)
    {
        return $"wg-diona-fruit-{fruit}";
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHangingFruitComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGHangingFruitComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        SubscribeLocalEvent<WGHangingFruitComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnState(Entity<WGHangingFruitComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Draw(ent);
    }

    /// <summary>The body was drawn anew: something may cover its head now, or no longer.</summary>
    private void OnMarkingsApplied(Entity<WGHangingFruitComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        Draw(ent);
    }

    private void OnShutdown(Entity<WGHangingFruitComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp<SpriteComponent>(ent, out var sprite))
            Clear((ent.Owner, sprite));
    }

    private void Draw(Entity<WGHangingFruitComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var comp))
            return;

        Entity<SpriteComponent?> sprite = (ent.Owner, comp);
        Clear(sprite);
        // The body can be drawn before the state of this component has come in, when it has no fruit yet.
        if (ent.Comp.Count <= 0 || !_prototypes.TryIndex(ent.Comp.Fruit, out var prototype))
            return;

        var texture = _sprite.Frame0(prototype);
        var shown = !IsCovered(ent);
        int? index = _sprite.LayerMapTryGet(sprite, FirstCover, out var cover, false) ? cover : null;
        for (var i = 0; i < Math.Min(ent.Comp.Count, Spots.Length); i++)
        {
            var key = LayerOf(i);
            var layer = _sprite.AddTextureLayer(sprite, texture, index);
            _sprite.LayerMapSet(sprite, key, layer);
            _sprite.LayerSetScale(sprite, layer, Scale);
            _sprite.LayerSetOffset(sprite, layer, Spots[i] / EyeManager.PixelsPerMeter);
            _sprite.LayerSetVisible(sprite, layer, shown);
            _rig.FollowBody(ent, key, BodyRigAnchorSlot.Hair);
            index = layer + 1;
        }
    }

    /// <summary>
    /// Whether the head, or what grows on top of it, isn't drawn: under a helmet, or because it is gone. A Diona has no hair, but of all its layers
    /// that is the only one headgear hides (<see cref="HumanoidAppearanceComponent.HideLayersOnEquip"/>).
    /// </summary>
    private bool IsCovered(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid)
               && (IsHidden(humanoid, HumanoidVisualLayers.Head) || IsHidden(humanoid, HumanoidVisualLayers.HeadTop) || IsHidden(humanoid, HumanoidVisualLayers.Hair));
    }

    private static bool IsHidden(HumanoidAppearanceComponent humanoid, HumanoidVisualLayers layer)
    {
        return humanoid.HiddenLayers.ContainsKey(layer) || humanoid.PermanentlyHidden.Contains(layer);
    }

    private void Clear(Entity<SpriteComponent?> sprite)
    {
        for (var i = 0; i < Spots.Length; i++)
        {
            var key = LayerOf(i);
            if (!_sprite.LayerMapTryGet(sprite, key, out _, false))
                continue;

            _rig.Unfollow(sprite, key);
            _sprite.RemoveLayer(sprite, key, false);
        }
    }
}
