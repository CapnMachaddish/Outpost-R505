using Content.Shared._WG.RaceChitinid;
using Robust.Client.GameObjects;

namespace Content.Client._WG.RaceChitinid;

/// <summary>Draws an empty shell in the colour and shape of the Chitinid it came off.</summary>
public sealed partial class WGEmptyShellSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEmptyShellComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<WGEmptyShellComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.SetColor((ent.Owner, sprite), ent.Comp.Color);
        _sprite.LayerSetRsiState((ent.Owner, sprite), "torso", ent.Comp.Female ? "torso_f" : "torso_m");
        _sprite.LayerSetRsiState((ent.Owner, sprite), "head", ent.Comp.Female ? "head_f" : "head_m");
    }
}
