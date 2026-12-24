using System.Numerics;
using Content.Shared._WG.RaceOni.Breath;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceOni;

/// <summary>A flame over the shoulders for every breath, and the ripples and the low seat of someone sitting still.</summary>
public sealed partial class WGOniBreathVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ResPath Signs = new("/Textures/_WG/RaceOni/signs.rsi");
    private const string Ripples = "wg-oni-ripples";
    private const string Shader = "unshaded";

    /// <summary>How far down someone sits, in tiles.</summary>
    private static readonly Vector2 Seat = new(0f, -0.17f);

    private static readonly (string Layer, Vector2 Offset)[] Flames =
    {
        ("wg-oni-flame-1", new Vector2(-0.34f, 0.42f)),
        ("wg-oni-flame-2", new Vector2(0.34f, 0.42f)),
        ("wg-oni-flame-3", new Vector2(0f, 0.74f)),
    };

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniBreathComponent, WGOniBreathChangedEvent>(OnChanged);
        SubscribeLocalEvent<WGSittingStillComponent, ComponentStartup>(OnSit);
        SubscribeLocalEvent<WGSittingStillComponent, ComponentShutdown>(OnGetUp);
    }

    private void OnChanged(Entity<WGOniBreathComponent> ent, ref WGOniBreathChangedEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        for (var i = 0; i < Flames.Length; i++)
        {
            var (layer, offset) = Flames[i];
            if (i >= args.Count)
            {
                _sprite.RemoveLayer((ent.Owner, sprite), layer, false);
                continue;
            }

            if (_sprite.LayerMapTryGet((ent.Owner, sprite), layer, out _, false))
                continue;

            var index = _sprite.AddRsiLayer((ent.Owner, sprite), "flame", Signs);
            _sprite.LayerMapSet((ent.Owner, sprite), layer, index);
            _sprite.LayerSetOffset((ent.Owner, sprite), index, offset);
            sprite.LayerSetShader(index, Shader);
        }
    }

    private void OnSit(Entity<WGSittingStillComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || _sprite.LayerMapTryGet((ent.Owner, sprite), Ripples, out _, false))
            return;

        // Under everything else, and as far up as the body goes down, so they stay on the floor.
        var index = _sprite.AddRsiLayer((ent.Owner, sprite), "ripples", Signs, 0);
        _sprite.LayerMapSet((ent.Owner, sprite), Ripples, index);
        _sprite.LayerSetOffset((ent.Owner, sprite), index, new Vector2(0f, -0.3f) - Seat);
        sprite.LayerSetShader(index, Shader);
        _sprite.SetOffset((ent.Owner, sprite), sprite.Offset + Seat);
    }

    private void OnGetUp(Entity<WGSittingStillComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite)
            || !_sprite.RemoveLayer((ent.Owner, sprite), Ripples, false))
            return;

        _sprite.SetOffset((ent.Owner, sprite), sprite.Offset - Seat);
    }
}
