using System.Numerics;
using Content.Shared._WG.Numob;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Numob;

/// <summary>Shows a fleeing numob's icon and a surrendered one's figure beside its head.</summary>
public sealed partial class MobMoraleIconSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string SurrenderLayer = "wg-numob-surrender";

    private static readonly ProtoId<SsdIconPrototype> FleeIcon = "WGNumobFleeIcon";

    private static readonly SpriteSpecifier.Rsi SurrenderFigure =
        new(new ResPath("/Textures/_WG/Numob/surrender_figure.rsi"), "surrender");

    /// <summary>
    /// Where the surrender figure sits from the mob's centre, in tiles: beside the head, clear of barks.
    /// </summary>
    private static readonly Vector2 SurrenderOffset = new(0.65f, 0.45f);

    /// <summary>Draw scale of the 32 px surrender figure.</summary>
    private static readonly Vector2 SurrenderScale = new(0.75f, 0.75f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobMoraleSignalComponent, GetStatusIconsEvent>(OnGetStatusIcons);
        SubscribeLocalEvent<MobMoraleSignalComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MobMoraleSignalComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<MobMoraleSignalComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnGetStatusIcons(Entity<MobMoraleSignalComponent> ent, ref GetStatusIconsEvent args)
    {
        if (ent.Comp.Signal != MobMoraleSignal.Flee
            || _mobState.IsDead(ent)
            || !_prototypes.TryIndex(FleeIcon, out var icon))
            return;

        args.StatusIcons.Add(icon);
    }

    private void OnStartup(Entity<MobMoraleSignalComponent> ent, ref ComponentStartup args)
    {
        SetFigure(ent, ent.Comp.Signal == MobMoraleSignal.Surrender);
    }

    private void OnState(Entity<MobMoraleSignalComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        SetFigure(ent, ent.Comp.Signal == MobMoraleSignal.Surrender);
    }

    private void OnShutdown(Entity<MobMoraleSignalComponent> ent, ref ComponentShutdown args)
    {
        SetFigure(ent, false);
    }

    /// <summary>Adds the surrender figure layer on first use, then shows or hides it.</summary>
    private void SetFigure(EntityUid uid, bool show)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        Entity<SpriteComponent?> ent = (uid, sprite);
        if (!_sprite.LayerMapTryGet(ent, SurrenderLayer, out var layer, false))
        {
            if (!show)
                return;

            layer = _sprite.AddLayer(ent, SurrenderFigure);
            _sprite.LayerMapSet(ent, SurrenderLayer, layer);
            _sprite.LayerSetOffset(ent, layer, SurrenderOffset);
            _sprite.LayerSetScale(ent, layer, SurrenderScale);
            sprite.LayerSetShader(layer, "unshaded");
        }

        _sprite.LayerSetVisible(ent, layer, show);
    }
}
