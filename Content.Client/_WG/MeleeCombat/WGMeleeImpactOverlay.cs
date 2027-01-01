using System.Numerics;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.CombatMode;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.MeleeCombat;

/// <summary>
/// Above-entity melee visuals: impact sparks, parry and clash stars, deflection skids, guard-break shards, feint
/// dissolves, mode-specific heavy sweeps, commit glints, riposte sparkles and winded breath puffs.
/// </summary>
public sealed class WGMeleeImpactOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly SharedCombatModeSystem _combatMode;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteSystem _sprite;
    private readonly WGMeleeCombatSystem _combat;
    private readonly WGMeleeEffectsSystem _effects;

    private static readonly Color SparkWhite = Color.FromHex("#ffffff");
    private static readonly Color GuardSpark = Color.FromHex("#9fc4ff");
    private static readonly Color ParrySpark = Color.FromHex("#bfe0ff");
    private static readonly Color DeflectSpark = Color.FromHex("#ffd75e");
    private static readonly Color ClashSpark = Color.FromHex("#ff9a2e");
    private static readonly Color ShardColor = Color.FromHex("#7fbfff");
    private static readonly Color FeintWhiff = Color.FromHex("#e0e6f0");
    private static readonly Color FeintCaughtColor = Color.FromHex("#b05cff");
    private static readonly Color CommitGlintColor = Color.FromHex("#ff5555");
    private static readonly Color RiposteGlintColor = Color.FromHex("#ffd75e");
    private static readonly Color BreathPuffColor = Color.FromHex("#dce6f2");

    private const float Pixel = 1f / EyeManager.PixelsPerMeter;

    private readonly WGMeleeTelegraphShaders _telegraphs;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGMeleeImpactOverlay(IEntityManager entities, IGameTiming timing, IPrototypeManager prototypes)
    {
        _entities = entities;
        _timing = timing;
        _telegraphs = new WGMeleeTelegraphShaders(prototypes);
        _combatMode = entities.System<SharedCombatModeSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _sprite = entities.System<SpriteSystem>();
        _combat = entities.System<WGMeleeCombatSystem>();
        _effects = entities.System<WGMeleeEffectsSystem>();
    }

    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();
        _telegraphs.Dispose();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var handle = args.WorldHandle;
        var bounds = args.WorldAABB.Enlarged(2f);
        _telegraphs.Reset();

        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        DrawEchoes(handle, args.MapId, bounds);
        DrawEffects(handle, args.MapId, bounds, eyeRotation);
        DrawCommitGlints(handle, args.MapId, bounds);
        DrawFighterTells(handle, args.MapId, bounds);

        handle.UseShader(null);
        handle.Modulate = Color.White;
    }

    private void DrawEffects(DrawingHandleWorld handle, MapId map, Box2 bounds, Angle eyeRotation)
    {
        var now = _timing.RealTime;
        var time = (float) (now.TotalSeconds % 600d);
        foreach (var effect in _effects.Active)
        {
            if (effect.Effect == WGMeleeEffect.Dodged || effect.Map != map || !bounds.Contains(effect.Origin))
                continue;

            var t = Math.Clamp((float) (now - effect.Start).TotalSeconds / effect.Duration, 0f, 1f);
            switch (effect.Effect)
            {
                case WGMeleeEffect.Guarded:
                    DrawSparks(handle, effect, t, 5, 5f, MathF.PI * 0.8f, SparkWhite, GuardSpark);
                    break;
                case WGMeleeEffect.Parried:
                    DrawSparks(handle, effect, t, 9, 10f, MathF.PI, SparkWhite, ParrySpark);
                    DrawStar(handle, effect.Origin, t, 6, SparkWhite);
                    break;
                case WGMeleeEffect.Deflected:
                    DrawSparks(handle, effect, t, 8, 9f, MathF.PI * 0.9f, SparkWhite, DeflectSpark);
                    DrawSkid(handle, effect, t, DeflectSpark);
                    DrawStar(handle, effect.Origin, t, 4, DeflectSpark);
                    break;
                case WGMeleeEffect.Clashed:
                    DrawSparks(handle, effect, t, 14, 13f, MathF.Tau, SparkWhite, ClashSpark);
                    DrawStar(handle, effect.Origin, t, 8, SparkWhite);
                    break;
                case WGMeleeEffect.GuardBroken:
                    DrawShards(handle, effect, t);
                    break;
                case WGMeleeEffect.HeavyReleased:
                    DrawSweep(handle, effect, t, time);
                    break;
                case WGMeleeEffect.LightStrike:
                    DrawLightStrike(handle, effect, t, riposte: false, eyeRotation);
                    break;
                case WGMeleeEffect.RiposteStrike:
                    DrawLightStrike(handle, effect, t, riposte: true, eyeRotation);
                    break;
                case WGMeleeEffect.Feinted:
                    DrawFeintDissolve(handle, effect, t);
                    break;
                case WGMeleeEffect.FeintCaught:
                    DrawShockRing(handle, effect.Origin, t, 5f, 14f, FeintCaughtColor);
                    break;
            }
        }
    }

    private void DrawCommitGlints(DrawingHandleWorld handle, MapId map, Box2 bounds)
    {
        var now = _timing.RealTime;
        foreach (var glint in _effects.CommitGlints)
        {
            if (glint.Map != map || !bounds.Contains(glint.Origin))
                continue;

            var t = Math.Clamp((float) (now - glint.Start).TotalSeconds / glint.Duration, 0f, 1f);
            var color = t < 0.35f ? SparkWhite : CommitGlintColor;
            DrawStar(handle, glint.Origin, t, 6, color);
        }
    }

    /// <summary>Diegetic status tells directly on the fighter: gold riposte glint and winded breath puffs.</summary>
    private void DrawFighterTells(DrawingHandleWorld handle, MapId map, Box2 bounds)
    {
        var curTime = _timing.CurTime;
        var time = (float) (_timing.RealTime.TotalSeconds % 600d);
        var fighters = _entities.EntityQueryEnumerator<WGMeleeCombatantComponent, TransformComponent>();
        while (fighters.MoveNext(out var uid, out var combatant, out var xform))
        {
            if (xform.MapID != map || _entities.System<GhostHide.WGGhostHideSystem>().Hides(uid))
                continue;

            var (position, rotation) = _transform.GetWorldPositionRotation(xform);
            if (!bounds.Contains(position))
                continue;

            var facing = rotation.ToWorldVec();

            // Riposte ready: pulsing gold 4-point pixel sparkle at the fighter's weapon-front.
            if (curTime < combatant.RiposteUntil)
            {
                var pulse = 0.5f + 0.5f * MathF.Sin(time * 14f);
                var arm = pulse > 0.5f ? 3 : 2;
                var glintPos = position + facing * 0.42f + new Vector2(0f, MathF.Sin(time * 8f) * Pixel);
                DrawStar(handle, glintPos, 0.15f, arm, pulse > 0.7f ? SparkWhite : RiposteGlintColor);
            }

            // Heavily winded (>= 70% stamina spent) in combat mode: subtle rising breath puffs.
            if (combatant.WindedStep >= WGMeleeCombatSystem.WindedSteps * 0.7f && _combatMode.IsInCombatMode(uid))
            {
                var phase = (time * 0.85f + (uid.Id % 17) * 0.13f) % 1f;
                if (phase < 0.55f)
                {
                    var p = phase / 0.55f;
                    var alpha = (1f - p) * 0.65f;
                    var drift = new Vector2(facing.X * 6f + MathF.Sin(p * 4f) * 1.5f, 5f + p * 7f);
                    DrawPixel(handle, position, drift, BreathPuffColor.WithAlpha(alpha));
                    if (p < 0.35f)
                        DrawPixel(handle, position, drift + new Vector2(1f, 0f), BreathPuffColor.WithAlpha(alpha * 0.7f));
                }
            }
        }
    }

    private void DrawSparks(DrawingHandleWorld handle, WGMeleeEffectInstance effect, float t, int rays, float lengthPx,
        float spread, Color head, Color tail)
    {
        var fade = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        var reach = 1f - (1f - t) * (1f - t);
        var heading = MathF.Atan2(effect.Direction.Y, effect.Direction.X);
        for (var i = 0; i < rays; i++)
        {
            var angle = heading + (Noise(effect.Seed, i) - 0.5f) * spread;
            var length = lengthPx * (0.55f + 0.45f * Noise(effect.Seed, i + 50)) * reach;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            for (var step = length * 0.45f; step <= length; step += 1f)
            {
                var color = step > length - 1.5f ? head : tail;
                DrawPixel(handle, effect.Origin, direction * step, color.WithAlpha(fade));
            }
        }
    }

    private void DrawStar(DrawingHandleWorld handle, Vector2 origin, float t, int armPx, Color color)
    {
        var arm = (int) MathF.Round(armPx * (1f - t));
        if (arm <= 0)
            return;

        var faded = color.WithAlpha(1f - t * 0.5f);
        DrawPixel(handle, origin, Vector2.Zero, faded);
        for (var i = 1; i <= arm; i++)
        {
            DrawPixel(handle, origin, new Vector2(i, 0), faded);
            DrawPixel(handle, origin, new Vector2(-i, 0), faded);
            DrawPixel(handle, origin, new Vector2(0, i), faded);
            DrawPixel(handle, origin, new Vector2(0, -i), faded);
            if (i <= arm / 2)
            {
                DrawPixel(handle, origin, new Vector2(i, i), faded);
                DrawPixel(handle, origin, new Vector2(-i, i), faded);
                DrawPixel(handle, origin, new Vector2(i, -i), faded);
                DrawPixel(handle, origin, new Vector2(-i, -i), faded);
            }
        }
    }

    private void DrawSkid(DrawingHandleWorld handle, WGMeleeEffectInstance effect, float t, Color color)
    {
        var across = new Vector2(-effect.Direction.Y, effect.Direction.X);
        var fade = 1f - t;
        for (var line = -1; line <= 1; line++)
        {
            var start = 2f + 6f * t;
            var length = 4f + 2f * Noise(effect.Seed, line + 10);
            for (var step = start; step <= start + length; step += 1f)
            {
                DrawPixel(handle, effect.Origin, effect.Direction * step + across * (line * 2f),
                    color.WithAlpha(fade * (step - start) / length));
            }
        }
    }

    private void DrawShards(DrawingHandleWorld handle, WGMeleeEffectInstance effect, float t)
    {
        const int shards = 9;
        var heading = MathF.Atan2(effect.Direction.Y, effect.Direction.X);
        var fade = 1f - t * t;
        for (var i = 0; i < shards; i++)
        {
            var along = (i / (float) (shards - 1) - 0.5f) * MathF.PI * 0.7f;
            var angle = heading + along + (Noise(effect.Seed, i) - 0.5f) * 0.3f;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var distance = WGMeleeOverlay.GuardRadius * EyeManager.PixelsPerMeter + 10f * (1f - (1f - t) * (1f - t)) *
                (0.6f + 0.8f * Noise(effect.Seed, i + 20));
            var at = direction * distance;
            var color = ShardColor.WithAlpha(fade);
            DrawPixel(handle, effect.Origin, at, color);
            DrawPixel(handle, effect.Origin, at + new Vector2(1, 0), color);
            if (Noise(effect.Seed, i + 40) > 0.4f)
                DrawPixel(handle, effect.Origin, at + new Vector2(0, 1), color.WithAlpha(fade * 0.7f));
        }
    }

    /// <summary>Crisp dispersing pixels along the front arc when a fighter snaps out of a windup to feint.</summary>
    private void DrawFeintDissolve(DrawingHandleWorld handle, WGMeleeEffectInstance effect, float t)
    {
        const int motes = 10;
        var heading = MathF.Atan2(effect.Direction.Y, effect.Direction.X);
        var fade = (1f - t) * 0.85f;
        var expand = 1f - (1f - t) * (1f - t);
        for (var i = 0; i < motes; i++)
        {
            var spread = (i / (float) (motes - 1) - 0.5f) * MathF.PI * 0.55f;
            var angle = heading + spread + (Noise(effect.Seed, i) - 0.5f) * 0.25f;
            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var dist = (10f + 12f * Noise(effect.Seed, i + 30)) * (0.4f + 0.6f * expand);
            DrawPixel(handle, effect.Origin, dir * dist, FeintWhiff.WithAlpha(fade));
        }
    }

    /// <summary>An expanding pixel shock ring, used when a defender bites on a feint.</summary>
    private void DrawShockRing(DrawingHandleWorld handle, Vector2 origin, float t, float startPx, float endPx,
        Color color)
    {
        const int points = 16;
        var radius = MathHelper.Lerp(startPx, endPx, 1f - (1f - t) * (1f - t));
        var fade = (1f - t) * 0.9f;
        var tinted = color.WithAlpha(fade);
        for (var i = 0; i < points; i++)
        {
            var angle = i / (float) points * MathF.Tau;
            var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            DrawPixel(handle, origin, offset, tinted);
        }
    }

    /// <summary>
    /// Mode-shaped light strike: a brief fading ghost smear of the swung weapon paired with a crisp pixel-art slash,
    /// thrust or impact ring at the contact point. Ripostes glow gold.
    /// </summary>
    private void DrawLightStrike(DrawingHandleWorld handle, WGMeleeEffectInstance effect, float t, bool riposte,
        Angle eyeRotation)
    {
        var dir = effect.Direction.LengthSquared() > 1e-4f ? Vector2.Normalize(effect.Direction) : Vector2.UnitX;
        var heading = MathF.Atan2(dir.Y, dir.X);
        var mark = WGMeleeModeMark.None;
        var hue = SparkWhite;

        if (effect.Weapon is { } weapon && _entities.EntityExists(weapon))
        {
            var mode = _combat.CurrentMode(effect.Subject, weapon);
            mark = mode.Mark;
            if (mode.Mark != WGMeleeModeMark.None)
                hue = _combat.DisplayColor(weapon, mode);

            // Brief fading weapon-sprite ghost smear along the swing or thrust path (skipped for fists).
            if (weapon != effect.Subject && _entities.TryGetComponent<SpriteComponent>(weapon, out var weaponSprite))
                DrawWeaponSmear(handle, (weapon, weaponSprite), effect, dir, heading, mark, t, riposte, hue, eyeRotation);
        }

        if (riposte)
            hue = RiposteGlintColor;

        var impact = effect.TargetPos;
        var fade = 1f - t * t;
        var across = new Vector2(-dir.Y, dir.X);

        switch (mark)
        {
            case WGMeleeModeMark.Stab:
            {
                // Crisp piercing lance streak from the attacker into the target + tip flash.
                var dist = MathF.Max((impact - effect.Origin).Length(), 0.4f);
                var tip = MathHelper.Lerp(0.3f * dist, dist + 2f * Pixel, MathF.Min(t * 2.4f, 1f));
                var tail = MathF.Max(0.2f * dist, tip - 0.55f * dist * (1f - t * 0.4f));
                var steps = Math.Max((int) MathF.Ceiling((tip - tail) * EyeManager.PixelsPerMeter), 2);
                for (var i = 0; i <= steps; i++)
                {
                    var frac = i / (float) steps;
                    var pos = effect.Origin + dir * MathHelper.Lerp(tail, tip, frac);
                    var col = frac > 0.72f ? SparkWhite : hue;
                    DrawPixel(handle, pos, Vector2.Zero, col.WithAlpha(fade * (0.35f + 0.65f * frac)));
                    if (riposte && frac > 0.5f)
                        DrawPixel(handle, pos, across, hue.WithAlpha(fade * 0.45f));
                }

                DrawStar(handle, impact, t, riposte ? 5 : 3, riposte ? RiposteGlintColor : SparkWhite);
                break;
            }
            case WGMeleeModeMark.Strike:
            {
                // Punchy micro shockwave ring + impact star right on contact.
                DrawShockRing(handle, impact, t, 2.5f, riposte ? 11f : 8.5f, hue);
                DrawStar(handle, impact, t, riposte ? 6 : 4, SparkWhite);
                break;
            }
            default:
            {
                // Slash / Sunder / plain: fast curved pixel-art slash arc across the contact point.
                var flip = (effect.Seed & 1) == 0 ? 1f : -1f;
                var halfLen = riposte ? 8.5f : 6.5f;
                var head = MathHelper.Lerp(-halfLen, halfLen, MathF.Min(t * 1.9f, 1f));
                var tail = MathHelper.Lerp(-halfLen, head, t * 0.75f);
                var steps = Math.Max((int) MathF.Ceiling((head - tail) * 1.4f), 2);
                for (var i = 0; i <= steps; i++)
                {
                    var frac = i / (float) steps;
                    var s = MathHelper.Lerp(tail, head, frac);
                    var norm = s / halfLen;
                    // Slight forward bow so it reads as a curved edge sweep rather than a flat line.
                    var curve = (1f - norm * norm) * 2.5f;
                    var offset = across * (s * flip) + dir * (curve - 1f);
                    var col = frac > 0.7f ? SparkWhite : hue;
                    var alpha = fade * (0.25f + 0.75f * frac);
                    DrawPixel(handle, impact, offset, col.WithAlpha(alpha));
                    if (riposte || frac > 0.45f)
                        DrawPixel(handle, impact, offset - dir, hue.WithAlpha(alpha * 0.65f));
                }

                if (riposte)
                    DrawStar(handle, impact, t, 5, RiposteGlintColor);
                break;
            }
        }
    }

    /// <summary>Draws two fading weapon-sprite ghost frames along a light strike's swing or thrust.</summary>
    private void DrawWeaponSmear(DrawingHandleWorld handle, Entity<SpriteComponent> weapon,
        WGMeleeEffectInstance effect, Vector2 dir, float heading, WGMeleeModeMark mark, float t, bool riposte,
        Color hue, Angle eyeRotation)
    {
        var dist = Math.Clamp((effect.TargetPos - effect.Origin).Length() * 0.68f, 0.35f, 0.78f);
        var flip = (effect.Seed & 1) == 0 ? 1f : -1f;
        // A glowing weapon's ghosts read as its glow.
        var share = _combat.TryGlowColor(weapon, out _) ? 0.8f : 0.35f;
        var tint = riposte ? RiposteGlintColor : Color.InterpolateBetween(Color.White, hue, share);

        for (var ghost = 0; ghost < 2; ghost++)
        {
            var gt = Math.Clamp(t - ghost * 0.18f, 0f, 1f);
            var alpha = (ghost == 0 ? 0.55f : 0.25f) * (1f - t);
            if (alpha <= 0.02f)
                continue;

            Vector2 pos;
            Angle rot;
            if (mark == WGMeleeModeMark.Stab)
            {
                var thrust = MathHelper.Lerp(0.25f, dist, MathF.Sin(gt * MathF.PI * 0.65f));
                pos = effect.Origin + dir * thrust;
                rot = new Angle(heading - MathF.PI / 4f);
            }
            else
            {
                var sweep = MathHelper.Lerp(-0.55f, 0.55f, MathF.Min(gt * 1.6f, 1f)) * flip;
                var angle = heading + sweep;
                pos = effect.Origin + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * dist;
                rot = new Angle(angle - MathF.PI / 4f);
            }

            handle.Modulate = tint.WithAlpha(alpha);
            _sprite.RenderSprite(weapon, handle, eyeRotation, rot, pos);
        }

        handle.Modulate = Color.White;
    }

    private void DrawSweep(DrawingHandleWorld handle, WGMeleeEffectInstance effect, float t, float time)
    {
        if (effect.Weapon is not { } weapon || !_entities.EntityExists(weapon))
            return;

        var (arc, reach, mode) = WGMeleeOverlay.SwingShape(_entities, _combat, effect.Subject, weapon);

        var shader = _telegraphs.Next();
        shader.SetParameter("kind", 2f);
        shader.SetParameter("progress", t);
        shader.SetParameter("mode", (float) mode.Mark);
        shader.SetParameter("mode_color", mode.Mark == WGMeleeModeMark.None ? SparkWhite : _combat.DisplayColor(weapon, mode));
        WGMeleeTelegraphShaders.Draw(handle, shader, effect.Origin, effect.Direction, arc, reach, time);
    }

    /// <summary>
    /// Slash echoes: the weapon's crescent frames around the swinger, turned from north to the swing's heading,
    /// mirrored for a weapon that swings left and tinted with its glow.
    /// </summary>
    private void DrawEchoes(DrawingHandleWorld handle, MapId map, Box2 bounds)
    {
        var now = _timing.RealTime;
        foreach (var echo in _effects.Echoes)
        {
            if (echo.Map != map || now < echo.Start)
                continue;

            var origin = _entities.TryGetComponent<TransformComponent>(echo.Subject, out var xform) && xform.MapID == map
                ? _transform.GetWorldPosition(xform)
                : echo.Origin;
            if (!bounds.Contains(origin))
                continue;

            var frames = _sprite.GetState(echo.Sprite).GetFrames(RsiDirection.South);
            if (frames.Length == 0)
                continue;

            var t = (float) (now - echo.Start).TotalSeconds / echo.Duration;
            var frame = frames[Math.Clamp((int) (t * frames.Length), 0, frames.Length - 1)];
            var dir = echo.Direction.LengthSquared() > 1e-4f ? Vector2.Normalize(echo.Direction) : Vector2.UnitY;
            var rotation = new Angle(MathF.Atan2(dir.Y, dir.X) - MathF.PI / 2f);
            var centre = new Vector2(MathF.Round(origin.X / Pixel), MathF.Round(origin.Y / Pixel)) * Pixel;
            var size = new Vector2(frame.Width, frame.Height) * Pixel;

            handle.SetTransform(Matrix3Helpers.CreateTransform(centre, rotation, new Vector2(echo.Mirrored ? -1f : 1f, 1f)));
            handle.DrawTextureRect(frame, Box2.CenteredAround(Vector2.Zero, size), echo.Color);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static void DrawPixel(DrawingHandleWorld handle, Vector2 origin, Vector2 offsetPx, Color color)
    {
        var x = MathF.Round(offsetPx.X);
        var y = MathF.Round(offsetPx.Y);
        var corner = origin + new Vector2(x, y) * Pixel;
        handle.DrawRect(new Box2(corner, corner + new Vector2(Pixel)), color);
    }

    private static float Noise(int seed, int part)
    {
        var hash = unchecked((uint) (seed * 73856093) ^ (uint) (part * 19349663));
        hash ^= hash >> 13;
        hash = unchecked(hash * 0x5bd1e995);
        hash ^= hash >> 15;
        return (hash & 0xFFFF) / 65535f;
    }
}
