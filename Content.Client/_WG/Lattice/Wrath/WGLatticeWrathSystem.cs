using System.Numerics;
using Content.Client.Camera;
using Content.Shared._WG.Lattice;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._WG.Lattice.Wrath;

/// <summary>Client effects for the Lattice in combat: lances, tears, rifts, waves, motes and the screen jolt.</summary>
public sealed partial class WGLatticeWrathSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CameraRecoilSystem _recoil = default!;

    /// <summary>A lance of light, and a seed so its helix and spirals keep their shape while it lasts.</summary>
    public sealed record Lance(WGLatticeLanceEvent Event, TimeSpan Fired, float Seed);

    /// <summary>A wave in flight and whether it has reached this client's view.</summary>
    public sealed class Wave(WGLatticeWaveEvent ev, TimeSpan left)
    {
        public readonly WGLatticeWaveEvent Event = ev;
        public readonly TimeSpan Left = left;
        public bool Reached;
    }

    /// <summary>How a mote moves.</summary>
    public enum MoteKind : byte
    {
        /// <summary>Swirls out from its point and is drawn back into it.</summary>
        Bloom,

        /// <summary>Hangs where it was left, as if time had stopped round it, and fades.</summary>
        Hang,

        /// <summary>Is pulled home towards the anchor that fired, along a curve.</summary>
        Homing,
    }

    /// <summary>A mote of light; its path is worked out from its age.</summary>
    public struct Mote
    {
        public MapId Map;
        public Vector2 Origin;
        public Vector2 Home;
        public float Angle;
        public float Radius;
        public float Swirl;
        public float Age;
        public float Life;
        public float Size;
        public float Hue;
        public MoteKind Kind;
    }

    /// <summary>What a tear in the shader is: the Lattice's tears, then the three kinds of lance landing.</summary>
    public enum HitKind : byte
    {
        Hull,
        Shield,
        Rift,
        Shatter,
        Strike,
        Hymn,
        Lash,
    }

    public readonly List<Lance> Lances = new();
    public readonly List<(MapId Map, Vector2 At, TimeSpan When, HitKind Kind)> Hits = new();
    public readonly List<(WGLatticeRejectEvent Event, TimeSpan When)> Rifts = new();
    public readonly List<Wave> Waves = new();
    public readonly List<(MapId Map, Vector2 At, TimeSpan When, float Size)> Rings = new();
    public readonly List<Mote> Motes = new();

    /// <summary>Bursts of Marker glyphs flung out where the Lattice's fire lands.</summary>
    public readonly List<(MapId Map, Vector2 At, TimeSpan When, float Size, int Seed)> Scripts = new();

    /// <summary>How long a burst of script takes to fly out and fade, in seconds.</summary>
    public const float ScriptSeconds = 1.0f;

    /// <summary>True with reduced motion.</summary>
    public bool Still;

    public static readonly Color Deep = Color.FromHex("#3c0a8c");
    public static readonly Color Violet = Color.FromHex("#a030f0");
    public static readonly Color Pale = Color.FromHex("#f6e6ff");

    private const int MaxMotes = 3000;
    private const int MaxHits = 48;

    private WGLatticeWrathOverlay _wrathOverlay = default!;
    private WGLatticeTearOverlay _tearOverlay = default!;
    private WGLatticeWrathWaveOverlay _waveOverlay = default!;
    private WGLatticeJoltOverlay _joltOverlay = default!;
    private WGLatticeScriptOverlay _scriptOverlay = default!;
    private float _trail;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGLatticeLanceEvent>(OnLance);
        SubscribeNetworkEvent<WGLatticeTearEvent>(OnTear);
        SubscribeNetworkEvent<WGLatticeRejectEvent>(OnReject);
        SubscribeNetworkEvent<WGLatticeWaveEvent>(OnWave);

        _wrathOverlay = new WGLatticeWrathOverlay(this);
        _tearOverlay = new WGLatticeTearOverlay(this);
        _waveOverlay = new WGLatticeWrathWaveOverlay(this);
        _joltOverlay = new WGLatticeJoltOverlay();
        _scriptOverlay = new WGLatticeScriptOverlay(this);
        foreach (var overlay in Overlays())
            _overlays.AddOverlay(overlay);

        Subs.CVar(_config, CCVars.ReducedMotion, still =>
        {
            Still = still;
            _joltOverlay.Still = still;
        }, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var overlay in Overlays())
            _overlays.RemoveOverlay(overlay);
    }

    private Overlay[] Overlays() => new Overlay[] { _wrathOverlay, _tearOverlay, _waveOverlay, _joltOverlay, _scriptOverlay };

    /// <summary>Which way is up on the screen, in world space.</summary>
    public Vector2 ScreenUp => _eye.CurrentEye.Rotation.RotateVec(Vector2.UnitY);

    /// <summary>How far a wave's front has run, in metres.</summary>
    public float Front(Wave wave) => (float) (_timing.CurTime - wave.Left).TotalSeconds * wave.Event.Speed;

    /// <summary>How long a lance of this kind stays on screen.</summary>
    public static float LanceLife(WGLatticeLance kind) => kind == WGLatticeLance.Hymn ? WGLatticeWrathMath.HymnSeconds : WGLatticeWrathMath.LanceSeconds;

    /// <summary>Thin-film colours leaning violet, matching the shaders.</summary>
    public static Color Iris(float x, float alpha = 1f)
    {
        const float tau = MathF.PI * 2f;
        return new Color(
            0.60f + 0.32f * MathF.Cos(tau * x),
            0.30f + 0.24f * MathF.Cos(tau * (x + 0.33f)),
            0.92f + 0.10f * MathF.Cos(tau * (x + 0.67f)),
            alpha);
    }

    /// <summary>Where a mote is now.</summary>
    public static Vector2 MotePosition(in Mote mote)
    {
        var u = Math.Clamp(mote.Age / mote.Life, 0f, 1f);
        switch (mote.Kind)
        {
            case MoteKind.Hang:
                return mote.Origin + new Angle(mote.Angle).ToVec() * mote.Radius * u * 0.15f;
            case MoteKind.Homing:
            {
                var eased = u * u * (3f - 2f * u);
                var along = mote.Home - mote.Origin;
                var side = along.LengthSquared() > 0.001f ? new Vector2(-along.Y, along.X) / along.Length() : Vector2.UnitX;
                return mote.Origin + along * eased + side * MathF.Sin(MathF.PI * u) * mote.Radius;
            }
            default:
            {
                var reach = mote.Radius * MathF.Sin(MathF.PI * u);
                return mote.Origin + new Angle(mote.Angle + mote.Swirl * u).ToVec() * reach;
            }
        }
    }

    private void OnLance(WGLatticeLanceEvent ev)
    {
        var now = _timing.CurTime;
        var (kind, ring, motes, shake, shakeRange) = ev.Kind switch
        {
            WGLatticeLance.Hymn => (HitKind.Hymn, 46f, 320, 2.4f, 320f),
            WGLatticeLance.Lash => (HitKind.Lash, 9f, 50, 0.5f, 60f),
            _ => (HitKind.Strike, 16f, 120, 0.9f, 110f),
        };

        foreach (var to in ev.To)
        {
            AddHit(ev.Map, to, now, kind);
            Rings.Add((ev.Map, to, now, ring));
            Scripts.Add((ev.Map, to, now, ring * 0.9f, _random.Next(1000)));
            if (ev.Kind == WGLatticeLance.Hymn)
                Rings.Add((ev.Map, to, now + TimeSpan.FromSeconds(0.15), ring * 1.6f));

            var home = ev.From - to;
            home = home.LengthSquared() > 0.01f ? to + Vector2.Normalize(home) * MathF.Min(home.Length(), ring * 3f) : to;
            Burst(ev.Map, to, motes, ring, home);
            Shake(ev.Map, to, shakeRange, shake);
        }

        if (ev.Kind != WGLatticeLance.Lash)
        {
            Rings.Add((ev.Map, ev.From, now, ev.Kind == WGLatticeLance.Hymn ? 30f : 12f));
            Burst(ev.Map, ev.From, ev.Kind == WGLatticeLance.Hymn ? 140 : 50, ev.Kind == WGLatticeLance.Hymn ? 18f : 8f, null);
        }

        Lances.Add(new Lance(ev, now, _random.NextFloat()));
    }

    private void OnTear(WGLatticeTearEvent ev)
    {
        var now = _timing.CurTime;
        var (kind, ring, motes, shake, range) = ev.Kind switch
        {
            WGLatticeTear.Shield => (HitKind.Shield, 12f, 60, 0.4f, 50f),
            WGLatticeTear.Rift => (HitKind.Rift, 26f, 160, 1.1f, 180f),
            WGLatticeTear.Shatter => (HitKind.Shatter, 60f, 360, 2.2f, 300f),
            _ => (HitKind.Hull, 10f, 70, 0.6f, 60f),
        };

        AddHit(ev.Map, ev.At, now, kind);
        Rings.Add((ev.Map, ev.At, now, ring));
        // Lances write their own bursts; only rifts and broken Wards add one here.
        if (ev.Kind is WGLatticeTear.Rift or WGLatticeTear.Shatter)
        {
            Scripts.Add((ev.Map, ev.At, now, ring * 0.8f, _random.Next(1000)));
            Rings.Add((ev.Map, ev.At, now + TimeSpan.FromSeconds(0.15), ring * 1.5f));
        }

        Burst(ev.Map, ev.At, motes, ring * 0.8f, null);
        Shake(ev.Map, ev.At, range, shake);
    }

    private void OnReject(WGLatticeRejectEvent ev)
    {
        Rifts.Add((ev, _timing.CurTime));
    }

    private void OnWave(WGLatticeWaveEvent ev)
    {
        Waves.Add(new Wave(ev, _timing.CurTime));
        Rings.Add((ev.Map, ev.Origin, _timing.CurTime, 40f));
    }

    private void AddHit(MapId map, Vector2 at, TimeSpan when, HitKind kind)
    {
        Hits.Add((map, at, when, kind));
        if (Hits.Count > MaxHits)
            Hits.RemoveAt(0);
    }

    /// <summary>Kicks the view of a player near a point, harder the nearer, and jolts the screen.</summary>
    private void Shake(MapId map, Vector2 at, float range, float strength)
    {
        var eye = _eye.CurrentEye.Position;
        if (eye.MapId != map)
            return;

        var distance = Vector2.Distance(eye.Position, at);
        if (distance > range)
            return;

        var felt = strength * (1f - distance / range);
        _joltOverlay.Start(_timing.CurTime, Math.Clamp(felt, 0f, 1.5f));
        if (!Still && _player.LocalEntity is { } local)
            _recoil.KickCamera(local, _random.NextAngle().ToVec() * felt);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.CurTime;
        Lances.RemoveAll(l => (now - l.Fired).TotalSeconds > LanceLife(l.Event.Kind));
        Hits.RemoveAll(h => (now - h.When).TotalSeconds > WGLatticeWrathMath.HymnSeconds);
        Rifts.RemoveAll(r => (now - r.When).TotalSeconds > WGLatticeWrathMath.RiftSeconds);
        Rings.RemoveAll(r => (now - r.When).TotalSeconds > 1.1);
        Scripts.RemoveAll(s => (now - s.When).TotalSeconds > ScriptSeconds);
        Waves.RemoveAll(w => Front(w) > w.Event.Reach + WGLatticeWrathMath.WaveWidth * 2f);

        var eye = _eye.CurrentEye.Position;
        foreach (var wave in Waves)
        {
            if (wave.Reached || wave.Event.Map != eye.MapId)
                continue;

            var distance = Vector2.Distance(eye.Position, wave.Event.Origin);
            if (distance > wave.Event.Reach || distance > Front(wave))
                continue;

            wave.Reached = true;
            Shake(wave.Event.Map, wave.Event.Origin, wave.Event.Reach * 1.2f, 0.9f);
        }

        UpdateGlyphs(frameTime);
        UpdateMotes(frameTime);
    }

    /// <summary>Glyph missiles on screen leave motes hanging behind them.</summary>
    private void UpdateGlyphs(float frameTime)
    {
        _trail += frameTime * (Still ? 20f : 60f);
        var each = (int) _trail;
        _trail -= each;
        if (each == 0)
            return;

        var eye = _eye.CurrentEye;
        var zoom = MathF.Max(1f, MathF.Max(MathF.Abs(eye.Zoom.X), MathF.Abs(eye.Zoom.Y)));
        var view = Box2.CenteredAround(eye.Position.Position, new Vector2(64f, 56f) * zoom);
        var map = eye.Position.MapId;
        var query = EntityQueryEnumerator<WGLatticeGlyphVisualsComponent, TransformComponent>();
        while (query.MoveNext(out _, out var xform))
        {
            if (xform.MapID != map)
                continue;

            var at = _transform.GetWorldPosition(xform);
            if (!view.Contains(at))
                continue;

            for (var i = 0; i < each; i++)
                AddMote(map, at + _random.NextVector2(0.4f), MoteKind.Hang, 1.2f, _random.NextFloat(0.8f, 1.6f), at);
        }
    }

    private void UpdateMotes(float frameTime)
    {
        for (var i = Motes.Count - 1; i >= 0; i--)
        {
            var mote = Motes[i];
            mote.Age += frameTime;
            if (mote.Age >= mote.Life)
            {
                Motes[i] = Motes[^1];
                Motes.RemoveAt(Motes.Count - 1);
                continue;
            }

            Motes[i] = mote;
        }
    }

    /// <summary>Throws motes from a point; with a home given, some are pulled towards it.</summary>
    private void Burst(MapId map, Vector2 at, int count, float size, Vector2? home)
    {
        if (Still)
            count /= 3;

        for (var i = 0; i < count; i++)
        {
            if (home is { } back && _random.Prob(0.35f))
                AddMote(map, at + _random.NextVector2(size * 0.3f), MoteKind.Homing, size * 0.25f, _random.NextFloat(0.7f, 1.4f), back);
            else
                AddMote(map, at, MoteKind.Bloom, _random.NextFloat(size * 0.3f, size * 1.3f), _random.NextFloat(0.6f, 1.5f), at);
        }
    }

    private void AddMote(MapId map, Vector2 at, MoteKind kind, float radius, float life, Vector2 home)
    {
        if (Motes.Count >= MaxMotes)
            return;

        Motes.Add(new Mote
        {
            Map = map,
            Origin = at,
            Home = home,
            Angle = _random.NextFloat(0f, MathF.Tau),
            Radius = radius,
            Swirl = _random.NextFloat(-2.5f, 2.5f),
            Life = life,
            Size = _random.NextFloat(0.12f, 0.36f),
            Hue = _random.NextFloat(),
            Kind = kind,
        });
    }
}
