using System.Numerics;
using Content.Shared._WG.RaceOni.ThrowMe;
using Robust.Client.GameObjects;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.RaceOni;

/// <summary>Draws a lifted friend over the head of the one who holds them.</summary>
public sealed partial class WGOniLiftedVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>How far up they are held, in tiles.</summary>
    private static readonly Vector2 Lift = new(0f, 0.7f);

    /// <summary>How each was drawn before.</summary>
    private readonly Dictionary<EntityUid, (Vector2 Offset, int Depth)> _before = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniLiftedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGOniLiftedComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<WGOniLiftedComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || !_before.TryAdd(ent, (sprite.Offset, sprite.DrawDepth)))
            return;

        _sprite.SetOffset((ent.Owner, sprite), sprite.Offset + Lift);
        _sprite.SetDrawDepth((ent.Owner, sprite), (int) DrawDepth.OverMobs);
    }

    private void OnShutdown(Entity<WGOniLiftedComponent> ent, ref ComponentShutdown args)
    {
        if (!_before.Remove(ent, out var before) || TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.SetOffset((ent.Owner, sprite), before.Offset);
        _sprite.SetDrawDepth((ent.Owner, sprite), before.Depth);
    }
}
