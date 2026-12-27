using System.Numerics;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Warmth;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Liquids;

public sealed partial class WGCoatingVisualsSystem
{
    [Dependency] private WGLiquidSystem _liquids = default!;
    private readonly HashSet<EntityUid> _dripping = new();
    private readonly Dictionary<EntityUid, WGStain> _immersion = new();
    private readonly List<EntityUid> _finished = new();
    private TimeSpan _nextDrop;
    private static readonly Color Rain = Color.FromHex("#94CFEF");

    private void InitializeDrips()
    {
        SubscribeLocalEvent<MobStateComponent, WGLiquidContactEvent>(OnImmersion);
    }

    /// <summary>Track only soaked bodies. Equipment uses its wearer's visible mark.</summary>
    public void TrackDrips(EntityUid uid)
    {
        if (HasComp<MobStateComponent>(uid))
            _dripping.Add(uid);
    }

    private void OnImmersion(Entity<MobStateComponent> ent, ref WGLiquidContactEvent args)
    {
        if (args.Column.Depth >= 0.45f)
        {
            _immersion[ent] = new WGStain(args.Column.Tint, WGFinish.Water, 1f, 0f, TimeSpan.MaxValue);
            TrackDrips(ent);
        }
        else if (_immersion.TryGetValue(ent, out var wet) && wet.WetUntil == TimeSpan.MaxValue)
            _immersion[ent] = wet with { WetUntil = _time.CurTime + TimeSpan.FromSeconds(9) };
    }

    /// <summary>Use the visible liquid colour before falling back to residual pool water or rain.</summary>
    private bool DripTint(EntityUid uid, out Color tint, out EntityUid? localSource)
    {
        localSource = null;
        var mark = CompOrNull<WGCoatingComponent>(uid)?.Visible ?? default;
        if (mark.Soaked(_time.CurTime))
        {
            tint = mark.Tint;
            return true;
        }

        if (_local.TryGetValue(uid, out var regions))
        {
            var local = regions.Body.Soaked(_time.CurTime) ? regions.Body : regions.Face;
            if (local.Soaked(_time.CurTime))
            {
                tint = local.Tint;
                localSource = uid;
                return true;
            }
        }

        if (_immersion.TryGetValue(uid, out var wet) && wet.Soaked(_time.CurTime))
        {
            tint = wet.Tint;
            return true;
        }

        tint = Rain;
        return CompOrNull<WGWarmthComponent>(uid)?.Soaked == true;
    }

    private void UpdateDrips()
    {
        var now = _time.CurTime;
        if (_dripping.Count == 0 || now < _nextDrop)
            return;
        _nextDrop = now + TimeSpan.FromSeconds(0.65);
        foreach (var uid in _dripping)
        {
            if (TerminatingOrDeleted(uid) || !DripTint(uid, out var tint, out var localSource))
            {
                _finished.Add(uid);
                continue;
            }

            var xf = Transform(uid);
            if (xf.GridUid is not { } grid || xf.ParentUid != grid || _liquids.OpenSea(xf) ||
                _immersion.TryGetValue(uid, out var wet) && wet.WetUntil == TimeSpan.MaxValue ||
                !TryComp<SpriteComponent>(uid, out var sprite) || !sprite.Visible ||
                _sprites.HasPostShader(sprite, "Stealth") || MetaData(uid).EntityPaused)
                continue;

            // Vary the side and release time without a timer or entity per droplet.
            var phase = uid.GetHashCode() * 0.73f + (float) (now.TotalSeconds % 600) * 4f;
            var offset = new Vector2(MathF.Sin(phase) * 0.19f, MathF.Cos(phase * 2f) * 0.08f);
            _splash.Drip(grid, xf.LocalPosition + offset, tint, now + TimeSpan.FromSeconds(0.12 * (1 + MathF.Cos(phase))), localSource);
        }
        foreach (var uid in _finished)
        {
            _dripping.Remove(uid);
            _immersion.Remove(uid);
        }
        _finished.Clear();
    }
}
