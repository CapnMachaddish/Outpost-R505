using Content.Shared._WG.RaceSlime;
using Robust.Client.GameObjects;

namespace Content.Client._WG.RaceSlime;

/// <summary>Draws jellied food through its jelly.</summary>
public sealed partial class WGJelliedVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>How much of the jelly's colour the food takes on.</summary>
    private const float Share = 0.5f;

    private const float Alpha = 0.85f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGJelliedComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<WGJelliedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        ent.Comp.Plain ??= sprite.Color;
        _sprite.SetColor((ent.Owner, sprite), Color.InterpolateBetween(ent.Comp.Plain.Value, ent.Comp.Color, Share).WithAlpha(Alpha));
    }
}
