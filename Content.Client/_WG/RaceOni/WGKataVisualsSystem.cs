using System.Numerics;
using Content.Shared._WG.RaceOni.Kata;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceOni;

/// <summary>A dot over the head for every step of a kata, and someone hung on a wall a little off the floor.</summary>
public sealed partial class WGKataVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ResPath Signs = new("/Textures/_WG/RaceOni/signs.rsi");

    private static readonly (string Layer, Vector2 Offset)[] Dots =
    {
        ("wg-oni-dot-1", new Vector2(-0.16f, 0.98f)),
        ("wg-oni-dot-2", new Vector2(0.16f, 0.98f)),
    };

    /// <summary>How far up someone hangs, in tiles.</summary>
    private static readonly Vector2 Hung = new(0f, 0.3f);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGKataComponent, WGKataChangedEvent>(OnChanged);
        SubscribeLocalEvent<WGHungUpComponent, WGHungUpChangedEvent>(OnHung);
    }

    private void OnChanged(Entity<WGKataComponent> ent, ref WGKataChangedEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        for (var i = 0; i < Dots.Length; i++)
        {
            var (layer, offset) = Dots[i];
            if (i >= args.Steps)
            {
                _sprite.RemoveLayer((ent.Owner, sprite), layer, false);
                continue;
            }

            if (_sprite.LayerMapTryGet((ent.Owner, sprite), layer, out _, false))
                continue;

            var index = _sprite.AddRsiLayer((ent.Owner, sprite), "dot", Signs);
            _sprite.LayerMapSet((ent.Owner, sprite), layer, index);
            _sprite.LayerSetOffset((ent.Owner, sprite), index, offset);
            sprite.LayerSetShader(index, "unshaded");
        }
    }

    private void OnHung(Entity<WGHungUpComponent> ent, ref WGHungUpChangedEvent args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.SetOffset((ent.Owner, sprite), sprite.Offset + (args.Hung ? Hung : -Hung));
    }
}
