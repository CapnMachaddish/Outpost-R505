using Content.Shared._WG.Intimacy;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Intimacy;

public sealed partial class IntimacySystem
{
    private static readonly EntProtoId PuddleSprite = "WGPrivatePuddle";
    private static readonly Color PuddleColor = Color.FromHex("#EDCA55");

    /// <summary>For how long a puddle fades before it is gone.</summary>
    private static readonly TimeSpan PuddleFade = TimeSpan.FromMinutes(1);

    /// <summary>The wet spots this player was told of. They exist on this client only.</summary>
    private readonly Dictionary<EntityUid, (float Alpha, TimeSpan Until)> _puddles = new();

    private void OnPuddle(BladderPuddle puddle)
    {
        var where = GetCoordinates(puddle.Where);
        if (!_consent.CanNameUrine() || !where.IsValid(EntityManager) || _timing.CurTime >= puddle.Until)
            return;

        var uid = SpawnAttachedTo(PuddleSprite, where);
        // A longer one is a wider one.
        var size = Math.Clamp(0.45f + puddle.Units / 90f, 0.45f, 1.1f);
        _sprites.SetScale(uid, new System.Numerics.Vector2(size));
        _sprites.LayerSetRsiState(uid, 0, $"splat{puddle.Look}");
        _puddles[uid] = (0.55f, puddle.Until);
    }

    private void FadePuddles(bool all = false)
    {
        if (_puddles.Count == 0)
            return;

        all |= !_consent.CanNameUrine();
        foreach (var (uid, (alpha, until)) in _puddles)
        {
            var left = until - _timing.CurTime;
            if (all || left <= TimeSpan.Zero || !Exists(uid))
            {
                _puddles.Remove(uid);
                if (Exists(uid))
                    Del(uid);
                continue;
            }

            _sprites.SetColor(uid, PuddleColor.WithAlpha(alpha * (float) Math.Min(1, left / PuddleFade)));
        }
    }
}
