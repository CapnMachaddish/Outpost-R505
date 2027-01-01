using System.Numerics;
using Content.Shared._WG.RaceOni.Feats;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceOni;

/// <summary>Draws the sign of a feat of strength over whoever is in it, large enough to read from across a room.</summary>
public sealed partial class WGOniFeatSignSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Layer = "wg-oni-feat";
    private static readonly Vector2 Offset = new(0f, 0.95f);

    /// <summary>How wide the sign is drawn, in tiles.</summary>
    private const float Width = 0.4f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniFeatComponent, WGOniFeatChangedEvent>(OnChanged);
    }

    private void OnChanged(Entity<WGOniFeatComponent> ent, ref WGOniFeatChangedEvent args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.RemoveLayer((ent.Owner, sprite), Layer, false);
        if (!args.Active || ent.Comp.Sign is not { } sign)
            return;

        var texture = _sprite.Frame0(new SpriteSpecifier.Texture(sign));
        var index = _sprite.AddTextureLayer((ent.Owner, sprite), texture);
        _sprite.LayerMapSet((ent.Owner, sprite), Layer, index);
        _sprite.LayerSetScale((ent.Owner, sprite), index, new Vector2(Width * EyeManager.PixelsPerMeter / texture.Width));
        _sprite.LayerSetOffset((ent.Owner, sprite), index, Offset);
        _sprite.LayerSetColor((ent.Owner, sprite), index, ent.Comp.SignColor);
    }
}
