using Content.Shared._WG.RaceReptilian;
using Robust.Client.GameObjects;

namespace Content.Client._WG.RaceReptilian;

/// <summary>Draws a dropped tail or a shed skin in its lizard's colour.</summary>
public sealed partial class WGSkinTintSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkinTintComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<WGSkinTintComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.SetColor((ent.Owner, sprite), ent.Comp.Color);
    }
}
