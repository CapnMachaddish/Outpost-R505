using System.Numerics;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Damage.Components;
using Content.Shared.Weapons.Melee;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.MeleeCombat;

/// <summary>
/// Floor-layer melee visuals drawn over floor tiles and catwalks but under everything standing on them: mode-shaped
/// windup silhouettes, tight guard rims with low-stamina flicker, and dodge afterimages. Impacts, sweeps and glints
/// render above entities in <see cref="WGMeleeImpactOverlay"/>.
/// </summary>
public sealed class WGMeleeOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteSystem _sprite;
    private readonly WGMeleeCombatSystem _combat;
    private readonly WGMeleeEffectsSystem _effects;

    private static readonly Color GuardRim = Color.FromHex("#7fbfff").WithAlpha(0.9f);
    private static readonly Color ParryRim = Color.FromHex("#e6f6ff").WithAlpha(1f);
    private static readonly Color WindupFill = Color.FromHex("#ff4a4a").WithAlpha(0.85f);
    private static readonly Color CommittedFill = Color.FromHex("#d61818").WithAlpha(0.95f);
    private static readonly Color WindupRim = Color.FromHex("#ffd8d0").WithAlpha(0.92f);
    private static readonly Color AfterimageTint = Color.FromHex("#a8d0ff");

    /// <summary>Size of a raised guard's rim arc, in tiles.</summary>
    public const float GuardRadius = 0.68f;

    /// <summary>Narrowest wedge drawn, so a thrusting weapon's single-target heavy still shows.</summary>
    private const float MinWindupArc = 10f;

    private readonly WGMeleeTelegraphShaders _telegraphs;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public WGMeleeOverlay(IEntityManager entities, IGameTiming timing, IPrototypeManager prototypes)
    {
        ZIndex = (int) DrawDepth.FloorObjects;
        _entities = entities;
        _timing = timing;
        _telegraphs = new WGMeleeTelegraphShaders(prototypes);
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

        DrawTelegraphs(handle, args.MapId, bounds);
        DrawAfterimages(handle, args.MapId, bounds, args.Viewport.Eye?.Rotation ?? Angle.Zero);

        handle.UseShader(null);
        handle.Modulate = Color.White;
    }

    private void DrawTelegraphs(DrawingHandleWorld handle, MapId map, Box2 bounds)
    {
        var now = _timing.CurTime;
        var time = (float) (_timing.RealTime.TotalSeconds % 600d);
        var fighters = _entities.EntityQueryEnumerator<WGMeleeCombatantComponent, TransformComponent>();
        while (fighters.MoveNext(out var uid, out var combatant, out var xform))
        {
            if (!combatant.Guarding && combatant.WindupWeapon == null || xform.MapID != map || _entities.System<GhostHide.WGGhostHideSystem>().Hides(uid))
                continue;

            var (position, rotation) = _transform.GetWorldPositionRotation(xform);
            if (!bounds.Contains(position))
                continue;

            var facing = rotation.ToWorldVec();
            if (combatant.Guarding)
            {
                var held = _combat.HeldWeapon(uid);
                var arc = _combat.Stat(uid, held, WGMeleeStat.GuardArc);
                var window = _combat.Stat(uid, held, WGMeleeStat.ParryWindow);
                var parrying = now < combatant.ParryWindowEnd && window > 0f;
                var glint = parrying
                    ? 1f - (float) (combatant.ParryWindowEnd - now).TotalSeconds / window
                    : -1f;

                var lowStamina = 0f;
                if (_entities.TryGetComponent<StaminaComponent>(uid, out var stamina) && stamina.CritThreshold > 0f)
                {
                    var spent = stamina.StaminaDamage / stamina.CritThreshold;
                    if (spent > 0.65f)
                        lowStamina = Math.Clamp((spent - 0.65f) / 0.35f, 0f, 1f);
                }

                var shader = _telegraphs.Next();
                shader.SetParameter("kind", 1f);
                shader.SetParameter("rim_color", parrying ? ParryRim : GuardRim);
                shader.SetParameter("glint", Math.Clamp(glint, -1f, 1f));
                shader.SetParameter("low_stamina", lowStamina);
                WGMeleeTelegraphShaders.Draw(handle, shader, position, facing, arc, GuardRadius, time);
            }

            if (combatant.WindupWeapon is { } windup)
            {
                var (arc, reach, mode) = SwingShape(_entities, _combat, uid, windup);

                var committed = _combat.Committed(uid, combatant, windup);
                var split = _combat.SplitOffset(uid, combatant, windup);
                if (split != Angle.Zero)
                {
                    // The false one of two: the same wedge on the other side, with nothing inside it.
                    var decoy = _telegraphs.Next();
                    decoy.SetParameter("kind", 0f);
                    decoy.SetParameter("progress", _combat.WindupShare(combatant));
                    decoy.SetParameter("commit", _combat.Stat(uid, windup, WGMeleeStat.WindupCommitShare));
                    decoy.SetParameter("mode", (float) WGMeleeModeMark.None);
                    decoy.SetParameter("fill_color", committed ? CommittedFill : WindupFill);
                    decoy.SetParameter("rim_color", WindupRim);
                    decoy.SetParameter("mode_color", Color.Transparent);
                    WGMeleeTelegraphShaders.Draw(handle, decoy, position, (rotation - split).ToWorldVec(), arc, reach, time);
                    facing = (rotation + split).ToWorldVec();
                }

                var shader = _telegraphs.Next();
                shader.SetParameter("kind", 0f);
                shader.SetParameter("progress", _combat.WindupShare(combatant));
                shader.SetParameter("commit", _combat.Stat(uid, windup, WGMeleeStat.WindupCommitShare));
                shader.SetParameter("mode", (float) mode.Mark);
                shader.SetParameter("fill_color", committed ? CommittedFill : WindupFill);
                shader.SetParameter("rim_color", WindupRim);
                shader.SetParameter("mode_color", _combat.DisplayColor(windup, mode).WithAlpha(0.95f));
                WGMeleeTelegraphShaders.Draw(handle, shader, position, facing, arc, reach, time);
            }
        }
    }

    private void DrawAfterimages(DrawingHandleWorld handle, MapId map, Box2 bounds, Angle eyeRotation)
    {
        var now = _timing.RealTime;
        foreach (var effect in _effects.Active)
        {
            if (effect.Effect != WGMeleeEffect.Dodged || effect.Map != map || !bounds.Contains(effect.Origin))
                continue;

            if (!_entities.TryGetComponent<SpriteComponent>(effect.Subject, out var sprite) || effect.Trail.Count < 2)
                continue;

            var t = Math.Clamp((float) (now - effect.Start).TotalSeconds / effect.Duration, 0f, 1f);
            var rotation = _transform.GetWorldRotation(effect.Subject);
            // The newest point is where the body stands now; it needs no ghost.
            var ghosts = effect.Trail.Count - 1;
            for (var i = 0; i < ghosts; i++)
            {
                var alpha = 0.45f * (i + 1) / ghosts * (1f - t);
                handle.Modulate = AfterimageTint.WithAlpha(alpha);
                _sprite.RenderSprite((effect.Subject, sprite), handle, eyeRotation, rotation, effect.Trail[i]);
            }
        }

        handle.Modulate = Color.White;
    }

    /// <summary>The wedge a heavy blow covers: its arc in degrees, its reach in tiles and its attack mode.</summary>
    public static (float Arc, float Reach, WGMeleeModePrototype Mode) SwingShape(IEntityManager entities,
        WGMeleeCombatSystem combat, EntityUid user, EntityUid weapon)
    {
        var melee = entities.GetComponentOrNull<MeleeWeaponComponent>(weapon);
        var arc = MathF.Max((float) combat.SwingAngle(user, weapon, melee?.Angle ?? Angle.FromDegrees(60.0)).Degrees,
            MinWindupArc);
        return (arc, combat.SwingRange(user, weapon, melee?.Range ?? 1.5f), combat.CurrentMode(user, weapon));
    }
}
