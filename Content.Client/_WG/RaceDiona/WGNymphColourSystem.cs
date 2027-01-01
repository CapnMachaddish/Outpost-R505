using System.Linq;
using Content.Client.Items.Systems;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Hands;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceDiona;

/// <summary>Draws a nymph in the colour of its Diona, also in a hand and in a coat.</summary>
public sealed partial class WGNymphColourSystem : EntitySystem
{
    [Dependency] private ItemSystem _item = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ResPath Pictures = new("/Textures/Mobs/Animals/nymph.rsi");

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNymphColourComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGNymphColourComponent, HeldVisualsUpdatedEvent>(OnHeld);
    }

    private void OnState(Entity<WGNymphColourComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        // Whatever else is drawn on it, such as a coat or a hat it runs off with, keeps its own colour.
        var layers = sprite.AllLayers.Count();
        for (var i = 0; i < layers; i++)
        {
            if (_sprite.LayerGetEffectiveRsi((ent.Owner, sprite), i)?.Path == Pictures)
                _sprite.LayerSetColor((ent.Owner, sprite), i, ent.Comp.Tint);
        }

        _item.VisualsChanged(ent);
    }

    private void OnHeld(Entity<WGNymphColourComponent> ent, ref HeldVisualsUpdatedEvent args)
    {
        if (!TryComp<SpriteComponent>(args.User, out var sprite))
            return;

        foreach (var key in args.RevealedLayers)
        {
            if (_sprite.LayerMapTryGet((args.User, sprite), key, out var layer, false))
                _sprite.LayerSetColor((args.User, sprite), layer, ent.Comp.Tint);
        }
    }
}
