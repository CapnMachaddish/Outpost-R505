using System.Numerics;
using Content.Shared._WG.RaceDiona;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceDiona;

/// <summary>Draws what a nymph runs off with on top of the nymph, such as somebody's hat.</summary>
public sealed partial class WGNymphLoadVisualsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Layer = "wg-nymph-load";

    private static readonly Vector2 OnTop = new(0f, 0.3f);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNymphLoadComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGNymphLoadComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnState(Entity<WGNymphLoadComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (ent.Comp.Item is not { } item || !_prototypes.TryIndex<EntityPrototype>(item, out var prototype))
        {
            _sprite.RemoveLayer((ent.Owner, sprite), Layer, false);
            return;
        }

        var layer = _sprite.LayerMapReserve((ent.Owner, sprite), Layer);
        _sprite.LayerSetTexture((ent.Owner, sprite), layer, _sprite.Frame0(prototype));
        _sprite.LayerSetOffset((ent.Owner, sprite), layer, OnTop);
    }

    private void OnShutdown(Entity<WGNymphLoadComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.RemoveLayer((ent.Owner, sprite), Layer, false);
    }
}