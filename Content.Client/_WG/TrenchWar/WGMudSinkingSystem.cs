using System.Numerics;
using Content.Shared._WG.TrenchWar;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._WG.TrenchWar;

/// <summary>Draws what the mud is taking: it turns the mud's colour, settles and fades as it goes under.</summary>
public sealed partial class WGMudSinkingSystem : EntitySystem
{
    private static readonly Color Mud = Color.FromHex("#4a3b2a");

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>How each sinking sprite looked before, to give back if the mud lets go of it.</summary>
    private Dictionary<EntityUid, (Color Color, Vector2 Scale)> _before = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMudSinkingComponent, ComponentShutdown>(OnShutdown);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMudSinkingComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var sinking, out var sprite))
        {
            if (!_before.TryGetValue(uid, out var before))
            {
                before = (sprite.Color, sprite.Scale);
                _before[uid] = before;
            }

            var depth = Depth(sinking, now);
            _sprite.SetColor((uid, sprite), Look(before.Color, depth));
            _sprite.SetScale((uid, sprite), before.Scale * (1f - 0.22f * depth));
        }
    }

    /// <summary>How far under something is, from 0 to 1.</summary>
    public static float Depth(WGMudSinkingComponent sinking, TimeSpan now)
    {
        return sinking.Duration <= 0f ? 1f : Math.Clamp((float) (now - sinking.Start).TotalSeconds / sinking.Duration, 0f, 1f);
    }

    /// <summary>The colour at a depth: mud-stained over the first third, then fading until nothing shows.</summary>
    public static Color Look(Color before, float depth)
    {
        var stain = MathF.Min(1f, depth * 3f);
        var shown = 1f - MathF.Max(0f, (depth - 0.3f) / 0.7f);
        var stained = Color.InterpolateBetween(before, new Color(Mud.R * before.R, Mud.G * before.G, Mud.B * before.B, before.A), stain);
        return stained.WithAlpha(before.A * shown);
    }

    private void OnShutdown(Entity<WGMudSinkingComponent> ent, ref ComponentShutdown args)
    {
        if (!_before.Remove(ent, out var before) || TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.SetColor((ent, sprite), before.Color);
        _sprite.SetScale((ent, sprite), before.Scale);
    }
}
