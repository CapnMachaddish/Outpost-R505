using System.Numerics;
using Content.Shared._WG.RaceOni.Tripod;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceOni;

/// <summary>Shows an anchor over someone whose feet are planted, large enough to read from across a room.</summary>
public sealed partial class WGTripodVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Layer = "wg-oni-tripod";
    private static readonly ResPath Icon = new("/Textures/_WG/FontAwesome/Solid/anchor.svg.192dpi.png");
    private static readonly Vector2 Offset = new(0f, 0.95f);
    private static readonly Color Tint = Color.FromHex("#f2c14e");

    /// <summary>How wide the anchor is drawn, in tiles.</summary>
    private const float Width = 0.4f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPlantedComponent, WGPlantedChangedEvent>(OnChanged);
    }

    private void OnChanged(Entity<WGPlantedComponent> ent, ref WGPlantedChangedEvent args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (!args.Planted)
        {
            _sprite.RemoveLayer((ent.Owner, sprite), Layer, false);
            return;
        }

        if (_sprite.LayerMapTryGet((ent.Owner, sprite), Layer, out _, false))
            return;

        var texture = _sprite.Frame0(new SpriteSpecifier.Texture(Icon));
        var index = _sprite.AddTextureLayer((ent.Owner, sprite), texture);
        _sprite.LayerMapSet((ent.Owner, sprite), Layer, index);
        _sprite.LayerSetScale((ent.Owner, sprite), index, new Vector2(Width * EyeManager.PixelsPerMeter / texture.Width));
        _sprite.LayerSetOffset((ent.Owner, sprite), index, Offset);
        _sprite.LayerSetColor((ent.Owner, sprite), index, Tint);
    }
}
