using Content.Shared._WG.CCVar;
using Content.Shared.Damage;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

public sealed partial class NumobSystem
{
    private static readonly TimeSpan MinSenseInterval = TimeSpan.FromSeconds(0.1);

    private const float MinScale = 0.1f;
    private const int MinRays = 8;
    private const float FullCircle = 360f;

    /// <summary>The components <see cref="ApplyDifficulty"/> scales.</summary>
    private static readonly Type[] ScaledComponents =
    {
        typeof(MobAimComponent), typeof(MobSensesComponent), typeof(MobFlankComponent), typeof(MobCoverComponent),
        typeof(MobSearchComponent), typeof(MobSquadComponent), typeof(MobKeepDistanceComponent),
        typeof(MobHeavyAttackComponent), typeof(MobMoraleComponent),
    };

    /// <summary>The registered names of <see cref="ScaledComponents"/>, in the same order.</summary>
    private readonly string[] _scaledNames = new string[ScaledComponents.Length];

    private void InitializeDifficulty()
    {
        for (var i = 0; i < ScaledComponents.Length; i++)
        {
            _scaledNames[i] = _factory.GetComponentName(ScaledComponents[i]);
        }

        SubscribeLocalEvent<NumobComponent, DamageModifyEvent>(OnDamageModify);
    }

    private void OnDamageModify(Entity<NumobComponent> ent, ref DamageModifyEvent args)
    {
        if (ent.Comp.Toughness != 1f && ent.Comp.Live)
            args.Damage /= ent.Comp.Toughness;
    }

    /// <summary>
    /// Puts prototype values back, in place, on scaled components the traits neither add nor replace, so scaling on a
    /// later activation or reapply starts from the prototype and not from the last scaled values.
    /// </summary>
    private void ResetScaled(EntityUid uid, TraitPlan plan, EntityPrototype? prototype)
    {
        if (prototype == null)
            return;

        foreach (var name in _scaledNames)
        {
            if (!plan.Add.ContainsKey(name)
                && !plan.Replace.ContainsKey(name)
                && prototype.Components.TryGetValue(name, out var entry))
                CopyOnto(uid, name, entry);
        }
    }

    /// <summary>
    /// Scales the numbers the mob's traits just set by the difficulty on it, its grid or its map. Runs once each time the
    /// traits go on, after <see cref="ResetScaled"/>, so reapplied traits are never scaled twice. Per-mob numbers such as
    /// a skill's miss chances and morale come from traits and are not scaled here.
    /// </summary>
    private void ApplyDifficulty(Entity<NumobComponent> ent)
    {
        var uid = ent.Owner;
        var xform = Transform(uid);
        var difficulty = CompOrNull<MobDifficultyComponent>(uid)
            ?? CompOrNull<MobDifficultyComponent>(xform.GridUid)
            ?? CompOrNull<MobDifficultyComponent>(xform.MapUid);
        var all = difficulty?.Difficulty ?? _cfg.GetCVar(NumobCVars.NumobDifficulty);
        MobDifficultyTierPrototype? tier = null;
        if (difficulty?.Tier is { } id)
            _proto.TryIndex(id, out tier);

        ent.Comp.Toughness = MathF.Max(MinScale, difficulty?.Toughness ?? tier?.Toughness ?? all);
        ApplyAim(uid, MathF.Max(MinScale, difficulty?.Aim ?? tier?.Aim ?? all));
        ApplyAwareness(uid, MathF.Max(MinScale, difficulty?.Awareness ?? tier?.Awareness ?? all));
        ApplyTactics(uid, MathF.Max(MinScale, difficulty?.Tactics ?? tier?.Tactics ?? all));
    }

    private void ApplyAim(EntityUid uid, float scale)
    {
        if (scale == 1f || !TryComp<MobAimComponent>(uid, out var aim))
            return;

        aim.ReactionMin /= scale;
        aim.ReactionMax /= scale;
        aim.ReactionSpread /= scale;
        aim.PauseMin /= scale;
        aim.PauseMax /= scale;
        aim.RampTime /= scale;
        aim.HitGap /= scale;
    }

    private void ApplyAwareness(EntityUid uid, float scale)
    {
        if (scale == 1f)
            return;

        if (TryComp<MobSensesComponent>(uid, out var senses))
        {
            senses.NoticeNear /= scale;
            senses.NoticeFar /= scale;
            senses.SenseInterval = Max(senses.SenseInterval / scale, MinSenseInterval);
            senses.ContactSenseInterval = Max(senses.ContactSenseInterval / scale, MinSenseInterval);
            senses.HostileMemory *= scale;
            senses.HearingRange *= scale;
            senses.VisionRange *= scale;
            senses.AlertRange *= scale;
            senses.AwarenessDecay /= scale;
            if (senses.VisionAngle > 0f)
                senses.VisionAngle = MathF.Min(FullCircle, senses.VisionAngle * scale);
        }

        if (TryComp<MobSearchComponent>(uid, out var search))
        {
            search.DurationMin *= scale;
            search.DurationMax *= scale;
        }
    }

    private void ApplyTactics(EntityUid uid, float scale)
    {
        if (scale == 1f)
            return;

        if (TryComp<MobFlankComponent>(uid, out var flank))
        {
            flank.CooldownMin /= scale;
            flank.CooldownMax /= scale;
        }

        if (TryComp<MobCoverComponent>(uid, out var cover))
        {
            cover.MaxPaths = Math.Max(1, (int) MathF.Round(cover.MaxPaths * scale));
            cover.Rays = Math.Max(MinRays, (int) MathF.Round(cover.Rays * scale));
        }

        if (TryComp<MobSquadComponent>(uid, out var squad))
        {
            squad.AttackSlots = Math.Max(1, (int) MathF.Round(squad.AttackSlots * scale));
            squad.Advancers = Math.Max(1, (int) MathF.Round(squad.Advancers * scale));
        }

        if (TryComp<MobKeepDistanceComponent>(uid, out var keep))
            keep.Distance /= scale;

        if (TryComp<MobHeavyAttackComponent>(uid, out var heavy))
        {
            heavy.Chance = MathF.Min(1f, heavy.Chance * scale);
            heavy.GuardChance = MathF.Min(1f, heavy.GuardChance * scale);
            heavy.SafeTime /= scale;
        }

        if (TryComp<MobMeleeReactComponent>(uid, out var react))
        {
            react.ReactMin /= scale;
            react.ReactMax /= scale;
            react.Parry *= scale;
            react.StepBack *= scale;
            react.Dodge *= scale;
            react.Clash *= scale;
            react.PunishChance = MathF.Min(1f, react.PunishChance * scale);
            react.FeintChance = MathF.Min(1f, react.FeintChance * scale);
        }

        if (TryComp<MobMoraleComponent>(uid, out var morale))
        {
            morale.FleeBelow /= scale;
            morale.RegroupBelow /= scale;
        }
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b)
    {
        return a > b ? a : b;
    }
}
