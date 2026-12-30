using System.Linq;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceProtogen;

// The visor on a head that came off.
public sealed partial class WGProtogenVisorSystem
{
    /// <summary>The darkest a head's color is taken for, as what is drawn on it can't be lit without end.</summary>
    private const float DarkestSkin = 0.2f;

    /// <summary>Heads to draw once their other states are in, as those put the markings on them.</summary>
    private readonly HashSet<EntityUid> _severed = new();

    private void InitializeSevered()
    {
        SubscribeLocalEvent<WGSeveredVisorComponent, AfterAutoHandleStateEvent>(OnSeveredState);
    }

    private void OnSeveredState(Entity<WGSeveredVisorComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _severed.Add(ent);
    }

    private void DrawSevered()
    {
        foreach (var uid in _severed)
        {
            if (TryComp<WGSeveredVisorComponent>(uid, out var visor) && TryComp<SpriteComponent>(uid, out var sprite))
                DrawSevered((uid, visor, sprite));
        }

        _severed.Clear();
    }

    private void DrawSevered(Entity<WGSeveredVisorComponent, SpriteComponent> ent)
    {
        var (uid, visor, sprite) = ent;
        if (!_prototypes.TryIndex(visor.Mood, out var mood) || !_prototypes.TryIndex(visor.Head, out var head)
            || !_sprites.OnHead(visor.Visor, mood, head, _still, true, out var own) || own == null)
            return;

        foreach (var id in visor.Markings)
        {
            if (!_prototypes.TryIndex(id, out var marking))
                continue;

            foreach (var state in marking.Sprites.OfType<SpriteSpecifier.Rsi>())
            {
                if (_sprite.LayerMapTryGet((uid, sprite), $"{marking.ID}-{state.RsiState}", out var layer, false))
                    _sprite.LayerSetVisible((uid, sprite), layer, false);
            }
        }

        // All of a severed part is drawn in the color of its skin, which the visor is not.
        var skin = sprite.Color;
        var tint = new Color(1f / MathF.Max(DarkestSkin, skin.R), 1f / MathF.Max(DarkestSkin, skin.G), 1f / MathF.Max(DarkestSkin, skin.B));
        foreach (var (key, rsi) in new[] { (LitLayer, own.Lit), (GlowLayer, own.Glow) })
        {
            SetOwnLayer((uid, sprite), key, rsi, sprite.AllLayers.Count());
            _sprite.LayerSetColor((uid, sprite), key, tint);
            _sprite.LayerSetVisible((uid, sprite), key, rsi != null);
        }
    }
}
