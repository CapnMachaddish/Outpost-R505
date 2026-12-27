using System.Numerics;
using Content.Client._WG.Genitals;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Genitals;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ClientGenitalConsentSystem _consent = default!;
    private InteractionOverlay _effects = default!;
    private readonly Queue<(NetEntity Source, TimeSpan Until)> _recentBeats = new();
    [Dependency] private IRobustRandom _random = default!;

    private void Play(string sound, float volume, float pitch)
    {
        _audio.PlayGlobal(new SoundPathSpecifier($"/Audio/{sound}.ogg"), Filter.Local(), false,
            AudioParams.Default.WithVolume(volume).WithPitchScale(pitch));
    }

    private const string Bank = "_WG/Intimacy/";
    private readonly Dictionary<string, int> _lastTake = new();

    /// <summary>Pick another take without repeating the previous sample from the same bank.</summary>
    private string Take(string bank, int count)
    {
        var index = _random.Next(1, count + 1);
        if (_lastTake.TryGetValue(bank, out var previous) && index == previous)
            index = index % count + 1;
        _lastTake[bank] = index;
        return $"{Bank}{bank}{index}";
    }

    private string Contact(bool inner, InteractionIntensity intensity)
    {
        var prefix = inner ? "inner_" : "outer_";
        return intensity switch
        {
            InteractionIntensity.Gentle => Take(prefix + "gentle", 3),
            InteractionIntensity.Strong when _random.Next(3) == 0 => Take(prefix + "brutal", inner ? 3 : 2),
            InteractionIntensity.Strong => Take(prefix + "rough", 3),
            _ => Take(prefix + "firm", 3),
        };
    }

    /// <summary>A take from the bank for how hard it is, given how many each has.</summary>
    private string Force(InteractionIntensity intensity, string bank, int gentle, int firm, int rough) => intensity switch
    {
        InteractionIntensity.Gentle => Take(bank + "_gentle", gentle),
        InteractionIntensity.Strong => Take(bank + "_rough", rough),
        _ => Take(bank + "_firm", firm),
    };

    /// <summary>Start with the selected contact sound, even if the action ends before its first beat.</summary>
    private string ActionSound(InteractionCue cue) => cue.Sound switch
    {
        InteractionSound.Kiss => Take("kiss", 6),
        InteractionSound.MakeOut => Take("saliva", 3),
        InteractionSound.Lick => Take("lick", 6),
        InteractionSound.Oral => Force(cue.Intensity, "suck", 5, 6, 5),
        InteractionSound.Manual => Force(cue.Intensity, "hand", 5, 6, 6),
        InteractionSound.Slick => Take("slick", 6),
        InteractionSound.Pulse => Take("finger", 6),
        InteractionSound.Grind => Force(cue.Intensity, "grind", 3, 5, 3),
        InteractionSound.Breasts => Take("breasts", 6),
        InteractionSound.Skin => Take("skin", 6),
        InteractionSound.Spank => Take("spank", 6),
        InteractionSound.Inner => Contact(true, cue.Intensity),
        InteractionSound.Outer => Contact(false, cue.Intensity),
        InteractionSound.Motor => "Machines/buzz-two",
        InteractionSound.Chime => $"Effects/Footsteps/bells{_random.Next(1, 6)}",
        InteractionSound.Paddle => "Effects/Emotes/clap-single",
        InteractionSound.Lash => "_WG/Fauna/CitadelRP/towelwhip",
        InteractionSound.Brush => "_NF/Items/Napkin/wipe",
        InteractionSound.Rub => "Items/Toys/toy_rustle",
        InteractionSound.Wings => "_Goobstation/Effects/moth_wings",
        InteractionSound.Gel => "Voice/Slime/slime_squish",
        InteractionSound.Link => "Machines/quickbeep",
        InteractionSound.Click => "Voice/Arachnid/arachnid_click",
        InteractionSound.Tap => $"Effects/Emotes/snap{_random.Next(1, 4)}",
        _ => $"Effects/rustle{_random.Next(1, 6)}",
    };

    /// <summary>Local playback avoids broadcasting private sounds through the normal PVS.</summary>
    private void OnCue(InteractionCue cue)
    {
        if (!WolfgateCVars.AllowsAnatomy(_cfg) || !_cfg.GetCVar(WolfgateCVars.IntimacyEnabled)
            || !_consent.ViewerHasMaster() || !_consent.ViewerIsAdult()
            || !TryGetEntity(cue.From, out var from) || !TryGetEntity(cue.To, out var to))
            return;

        if (cue.Effect is InteractionEffect.Pour or InteractionEffect.Dribble or InteractionEffect.Spill or InteractionEffect.Release
            && !_consent.CanNameFluids())
            return;

        if (cue.Stream && !_consent.CanNameUrine())
            return;
        _effects.Add(from.Value, to.Value, cue);
        if (cue.Quiet)
            return;

        // A nearby action must never mute a new start or another participant's beat.
        if (cue.Effect == InteractionEffect.Beat)
        {
            var now = _timing.CurTime;
            while (_recentBeats.TryPeek(out var oldest) && oldest.Until <= now)
                _recentBeats.Dequeue();
            foreach (var recent in _recentBeats)
            {
                if (recent.Source == cue.From)
                    return;
            }
            _recentBeats.Enqueue((cue.From, now + TimeSpan.FromSeconds(0.3)));
        }

        var sound = cue.Effect switch
        {
            InteractionEffect.Start when cue.Sound == InteractionSound.Inner => Take("insert", 2),
            InteractionEffect.Start when cue.Sound == InteractionSound.Outer => Bank + "segso",
            InteractionEffect.Start or InteractionEffect.Beat => ActionSound(cue),
            InteractionEffect.Dribble when cue.Sound == InteractionSound.OralFinish => Take("swallow", 5),
            InteractionEffect.Dribble => Take("fill", 5),
            InteractionEffect.Pour => Take("shoot", 6),
            InteractionEffect.Spill => "Effects/Fluids/splat",
            InteractionEffect.Release => Take("drip", 6),
            InteractionEffect.Tie => Take("inner_knotfuck", 4),
            InteractionEffect.Untie => Bank + "pop",
            InteractionEffect.Stop => "Effects/rustle5",
            _ => Bank + "end",
        };
        var volume = cue.Intensity switch
        {
            InteractionIntensity.Gentle => -19f,
            InteractionIntensity.Strong => -10f,
            _ => -14f,
        };
        var pitch = _random.Next(91, 109) / 100f;
        Play(sound, volume, pitch);
        if (cue.Voice != 0)
        {
            var voice = cue.Species switch
            {
                SpeciesReaction.Feline => "Nyanotrasen/Voice/Felinid/cat_purr1",
                SpeciesReaction.Canine => "_FarHorizons/Voice/Proto/Vulpkanin/yip",
                SpeciesReaction.Moth => "Voice/Moth/moth_chitter",
                SpeciesReaction.Reptile => "Animals/snake_hiss",
                SpeciesReaction.Avian => "_DV/Voice/Harpy/chirp1",
                SpeciesReaction.Slime => "Voice/Slime/slime_squish",
                SpeciesReaction.Synthetic => "Machines/quickbeep",
                SpeciesReaction.Insect => "Voice/Arachnid/arachnid_chitter",
                _ when cue.Sound is InteractionSound.Oral or InteractionSound.Lick => cue.Voice == 2 ? Take("girlmouth", 2) : Take("guymouth", 5),
                _ => cue.Voice == 2 ? "Voice/Human/female_sigh" : "Voice/Human/male_sigh",
            };
            Play(voice, volume - 3, pitch);
        }
        if (cue.Bell && cue.Style != InteractionStyle.Chime)
            Play($"Effects/Footsteps/bells{_random.Next(1, 6)}", volume - 4, pitch);

        if (cue.Water)
            Play("Effects/Fluids/watersplash", volume - 8, pitch);
        if (cue.Surface == InteractionSurface.Table)
            Play(Take("table", 4), volume - 6, pitch);
        else if (cue.Surface == InteractionSurface.Bed)
            Play(Take("bed_squeak", 3), volume - 6, pitch);
        else if (cue.Surface == InteractionSurface.Seat)
            Play("Items/Toys/toy_rustle", volume - 6, pitch);

        if (cue.Effect == InteractionEffect.Beat && cue.Sound == InteractionSound.Inner)
            Play(Take("wet", 5), volume - 5, pitch);
        if (cue.Effect != InteractionEffect.Beat || cue.Intensity == InteractionIntensity.Gentle)
            return;
        if (cue.Sound == InteractionSound.Inner)
            Play(Take("plap", 8), volume - 4, pitch);
        else if (cue.Sound == InteractionSound.Outer)
            Play(cue.Intensity == InteractionIntensity.Strong
                ? Take("thicc", 4) : Take("outer_wetness", 3), volume - 7, pitch);
    }
}

/// <summary>Render brief world-space pulses and gravity-driven drops under the sight mask.</summary>
public sealed partial class InteractionOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _time = default!;
    private readonly SharedTransformSystem _transform;
    private readonly Func<NetEntity?> _selected;
    private readonly record struct Launch(EntityUid? Grid, Vector2 Start, Vector2 End);
    private readonly Queue<(EntityUid From, EntityUid To, InteractionCue Cue, TimeSpan Born, Launch? Spray)> _cues = new();
    private static readonly Color Rose = Color.FromHex("#FF769F");
    private static readonly Color Pearl = Color.FromHex("#FFFAE3");
    private static readonly Color ClearFluid = Color.FromHex("#B3E3FF");

    /// <summary>Short-lived cues authorized for this viewport.</summary>
    public IEnumerable<(EntityUid From, EntityUid To, InteractionCue Cue, TimeSpan Born)> Cues
    {
        get
        {
            foreach (var (from, to, cue, born, _) in _cues)
                yield return (from, to, cue, born);
        }
    }

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public InteractionOverlay(Func<NetEntity?> selected)
    {
        _selected = selected;
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
    }

    /// <summary>Discard effects on round reset or feature shutdown.</summary>
    public void Clear()
    {
        _cues.Clear();
    }

    /// <summary>Bound work even in a crowd.</summary>
    public void Add(EntityUid from, EntityUid to, InteractionCue cue)
    {
        if (_cues.Count >= 48)
            _cues.Dequeue();
        Launch? spray = null;
        if (cue.Effect == InteractionEffect.Pour || cue.Stream)
        {
            if (!_entities.TryGetComponent<TransformComponent>(from, out var a)
                || !_entities.TryGetComponent<TransformComponent>(to, out var b) || a.MapID != b.MapID)
                return;

            // Keep airborne fluid on the moving grid without dragging it along with either character.
            var grid = a.GridUid == b.GridUid ? a.GridUid : null;
            var inverse = grid is { } uid ? _transform.GetInvWorldMatrix(uid) : Matrix3x2.Identity;
            spray = new Launch(grid, Vector2.Transform(_transform.GetWorldPosition(a), inverse),
                Vector2.Transform(_transform.GetWorldPosition(b), inverse));
        }
        _cues.Enqueue((from, to, cue, _time.CurTime, spray));
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_entities.System<GenitalsVisualizerSystem>().PlainView)
            return;

        var now = _time.CurTime;
        while (_cues.TryPeek(out var head) && (now - head.Born).TotalSeconds >= 2.2)
            _cues.Dequeue();

        var up = (-(args.Viewport.Eye?.Rotation ?? Angle.Zero)).RotateVec(Vector2.UnitY);
        var right = new Vector2(up.Y, -up.X);
        var handle = args.WorldHandle;
        if (_selected() is { } net && _entities.TryGetEntity(net, out var item)
            && _entities.TryGetComponent<TransformComponent>(item.Value, out var xf) && xf.MapID == args.MapId)
        {
            var position = _transform.GetWorldPosition(xf);
            var markerRadius = 0.28f + 0.04f * MathF.Sin((float) now.TotalSeconds * 5);
            handle.DrawCircle(position, markerRadius, Color.FromHex("#7DD8BF"), false);
        }

        foreach (var (from, to, cue, born, spray) in _cues)
        {
            var effect = cue.Effect;
            if (!_entities.TryGetComponent<TransformComponent>(to, out var b) || b.MapID != args.MapId)
                continue;

            var age = (float) (now - born).TotalSeconds;
            if (!cue.Stream && effect is InteractionEffect.Dribble or InteractionEffect.Release or InteractionEffect.Spill)
            {
                DrawDribble(handle, to, b, cue, age, up, right, args.Viewport.Eye?.Rotation ?? Angle.Zero);
                continue;
            }

            if (!_entities.TryGetComponent<TransformComponent>(from, out var a) || a.MapID != args.MapId)
                continue;
            if (spray is { } launch)
            {
                var matrix = Matrix3x2.Identity;
                if (launch.Grid is { } grid)
                {
                    if (!_entities.TryGetComponent<TransformComponent>(grid, out var gridTransform) || gridTransform.MapID != args.MapId)
                        continue;
                    matrix = _transform.GetWorldMatrix(gridTransform);
                }
                var origin = Vector2.Transform(launch.Start, matrix);
                var target = Vector2.Transform(launch.End, matrix);
                if (Vector2.DistanceSquared(origin, target) <= 4f)
                    DrawSpray(handle, cue, origin, target, up, right, age, (float) (born.TotalSeconds % 60));
                continue;
            }

            var start = _transform.GetWorldPosition(a);
            var end = _transform.GetWorldPosition(b);
            if (Vector2.DistanceSquared(start, end) > 4f)
                continue;

            var t = age / 0.85f;
            if (t >= 1f)
                continue;

            if (cue.Water)
            {
                var feet = (start + end) * 0.5f - up * 0.3f;
                var foam = Color.FromHex("#B2EAFF").WithAlpha(0.72f * (1 - t));
                handle.DrawCircle(feet, 0.09f + t * 0.55f, foam, false);
                for (var drop = -2; drop <= 2; drop++)
                {
                    var flight = feet + right * (drop * 0.19f * t)
                        + up * (t * (1f - t) * (1.45f - 0.29f * Math.Abs(drop)));
                    handle.DrawCircle(flight, 0.022f * (1 - t), foam);
                }
            }
            var center = (start + end) / 2 + up * (0.32f + 0.36f * t);
            var radius = (effect == InteractionEffect.Beat ? 0.18f : 0.32f) * MathF.Sqrt(t);
            var tint = (effect is InteractionEffect.Tie or InteractionEffect.Untie
                ? Color.FromHex("#D1AEFF") : Rose).WithAlpha(1 - t);
            handle.DrawCircle(center, radius, tint, false);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * MathF.Tau / 6 + t;
                var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
                handle.DrawCircle(center + offset, 0.045f * (1 - t), tint);
            }
        }
    }

    /// <summary>Keep the outlet on the recipient's sprite while drops fall straight down in camera space.</summary>
    private void DrawDribble(DrawingHandleWorld handle, EntityUid uid, TransformComponent transform, InteractionCue cue,
        float age, Vector2 up, Vector2 right, Angle eye)
    {
        // A tail maw swallows it all.
        if (cue.Route == ConceptionRoute.Maw || !_entities.TryGetComponent<SpriteComponent>(uid, out var sprite) || !sprite.Visible)
            return;

        var angle = _transform.GetWorldRotation(uid) + eye;
        var facing = sprite.EnableDirectionOverride ? sprite.DirectionOverride : angle.GetCardinalDir();
        var side = facing == Direction.East ? 1f : facing == Direction.West ? -1f : 0f;
        var local = cue.Route switch
        {
            ConceptionRoute.Oral => new Vector2(side * 0.11f, 0.24f),
            ConceptionRoute.Anal => new Vector2(-side * 0.10f, -0.11f),
            ConceptionRoute.Vaginal => new Vector2(side * 0.07f, -0.15f),
            _ => new Vector2(0, -0.19f),
        };
        var outlet = Vector2.Transform(local, sprite.LocalMatrix);
        if (!sprite.NoRotation)
            outlet = (sprite.SnapCardinals ? angle - angle.RoundToCardinalAngle() : angle).RotateVec(outlet);
        var center = _transform.GetWorldPosition(transform);
        var origin = center + right * outlet.X + up * outlet.Y;
        var tint = cue.Clear ? ClearFluid : Pearl;
        var delay = cue.Effect == InteractionEffect.Dribble ? 0.28f : 0f;
        var drops = cue.Effect == InteractionEffect.Spill ? 1 : Math.Clamp(cue.Bursts + 1, 2, 4);
        var height = Math.Max(0.10f, 0.45f * Math.Abs(sprite.Scale.Y) + outlet.Y);
        for (var i = 0; i < drops; i++)
        {
            var t = age - delay - i * 0.39f;
            if (t < 0f || t > 0.74f)
                continue;
            var bead = Math.Min(1f, t / 0.24f);
            var fall = Math.Max(0f, t - 0.24f);
            var distance = 0.065f * bead * bead + 4.905f * fall * fall;
            if (distance > height)
                continue;
            var tip = origin + right * (0.012f * MathF.Sin(i * 4f)) - up * distance;
            var tail = Math.Min(distance, 0.095f) * Math.Max(0f, 1f - fall * 3f);
            var color = tint.WithAlpha(0.82f * bead);
            handle.DrawLine(tip + up * tail, tip, color);
            handle.DrawCircle(tip, (i % 2 == 0 ? 0.026f : 0.019f) * bead, color);
        }
    }

    /// <summary>Constant downward acceleration with the launch velocity chosen to hit the target at flight time.</summary>
    internal static Vector2 FlightPoint(Vector2 start, Vector2 end, Vector2 up, float age, float flight)
    {
        const float gravity = 9.81f;
        var velocity = (end - start) / flight + up * (0.5f * gravity * flight);
        return start + velocity * age - up * (0.5f * gravity * age * age);
    }

    /// <summary>Separate short pulses into a thick leading strand and smaller, slower trailing drops.</summary>
    private static void DrawSpray(DrawingHandleWorld handle, InteractionCue cue, Vector2 start, Vector2 end,
        Vector2 up, Vector2 right, float age, float seed)
    {
        var pour = cue.Effect == InteractionEffect.Pour;
        var floor = cue.Surface == InteractionSurface.Floor || cue.Effect == InteractionEffect.Spill;
        if (cue.Stream)
        {
            start -= up * 0.08f;
            end -= up * (floor ? 0.46f : 0.12f);
            if (floor)
                end += right * 0.31f;
            var gold = Color.FromHex("#F7D575").WithAlpha(0.78f);
            for (var i = 0; i < 80; i++)
            {
                var t = age - i * 0.017f;
                if (t is < 0 or > 0.44f)
                    continue;
                var aim = end + right * (0.025f * MathF.Sin(seed + i * 0.26f));
                var point = FlightPoint(start, aim, up, t, 0.44f);
                handle.DrawLine(FlightPoint(start, aim, up, Math.Max(0, t - 0.02f), 0.44f), point, gold);
                handle.DrawCircle(point, 0.015f, gold);
            }
            return;
        }
        var tint = cue.Clear ? ClearFluid : Pearl;
        var strength = cue.Intensity switch
        {
            InteractionIntensity.Gentle => 0.85f,
            InteractionIntensity.Strong => 1.1f,
            _ => 1f,
        };
        start -= up * 0.04f;
        end += up * (floor ? -0.44f : cue.Face ? 0.26f : -0.18f);
        var count = pour ? Math.Clamp(cue.Bursts, 1, 3) : 1;
        var side = MathF.Sin(seed) < 0 ? -1f : 1f;
        for (var burst = 0; burst < count; burst++)
        {
            var elapsed = age - (burst switch { 0 => 0f, 1 => 0.36f, _ => 0.82f });
            if (elapsed is < 0 or > 1.25f)
                continue;

            var force = strength * (1f - burst * 0.12f);
            var aim = end;
            if (floor && pour)
                aim += right * (side * 0.32f * force);
            else if (cue.From == cue.To)
                aim += right * (side * 0.08f * force);

            var drops = pour ? 15 - burst * 2 : 7;
            for (var i = 0; i < drops; i++)
            {
                var tail = (float) i / (drops - 1);
                var time = elapsed - tail * (0.10f + 0.07f * tail);
                if (time < 0)
                    break;

                var spread = MathF.Sin(seed * 3.1f + burst * 1.73f + i * 2.4f);
                var jitter = MathF.Cos(seed + i * 4.7f + burst);
                var target = aim + (right * spread + up * (jitter * 0.35f)) * (0.015f + 0.065f * tail);
                var flight = pour
                    ? (floor ? 0.52f : 0.41f) * force + 0.045f * jitter * tail - tail * 0.055f
                    : 0.27f + 0.03f * jitter;
                var radius = (0.036f - tail * 0.018f + jitter * 0.004f) * (pour ? force : 0.8f);
                var color = tint.WithAlpha(cue.Clear ? 0.68f : 0.94f);
                if (time <= flight)
                {
                    var point = FlightPoint(start, target, up, time, flight);
                    var trail = FlightPoint(start, target, up, Math.Max(0, time - 0.018f * (1 - tail)), flight);
                    handle.DrawLine(trail, point, color);
                    handle.DrawCircle(point, radius, color);
                    continue;
                }

                // A few low secondary drops rebound once, then settle at the contact plane.
                if (i % 3 != 0)
                    continue;
                var impact = time - flight;
                var bounce = (0.13f + 0.05f * jitter) * force;
                if (impact >= bounce)
                    continue;
                var landing = target + right * (spread * (floor ? 0.24f : 0.12f) * force);
                var fleck = FlightPoint(target, landing, up, impact, bounce);
                handle.DrawCircle(fleck, radius * 0.66f, color.WithAlpha(0.85f * (1 - impact / bounce)));
            }
        }
    }
}
