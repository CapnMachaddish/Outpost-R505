using Content.Server._WG.Wolfmed.Life;
using Content.Server.Popups;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Movement.Systems;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfmed.Consciousness;

public sealed partial class WolfmedConsciousnessSystem
{
    [Dependency] private IPrototypeManager _traumaPrototypes = default!;
    [Dependency] private WolfmedWoundLadderSystem _ladders = default!;
    [Dependency] private WoundSystem _traumaWounds = default!;
    [Dependency] private WolfmedBodyPainSystem _bodyPain = default!;
    [Dependency] private WolfmedLifeSystem _traumaLife = default!;
    [Dependency] private MovementSpeedModifierSystem _recoveryMovement = default!;
    [Dependency] private PopupSystem _recoveryPopup = default!;
    [Dependency] private AudioSystem _recoveryAudio = default!;
    [Dependency] private BodyRigShapeSystem _traumaSize = default!;

    private const float OverloadThreshold = 0.25f;
    private const int MaxOverloads = 3;

    /// <summary>Update total trauma and return physical wound severity before systemic complications.</summary>
    private float MeasureTrauma(Entity<WolfmedConsciousnessComponent> body, bool mechanical)
    {
        var threshold = _configuration.GetCVar(WolfmedCVars.TraumaThreshold);
        if (mechanical && threshold > 0f)
            threshold += 15f;

        // A body larger than its species is a bigger target and holds out longer (CharacterSize).
        threshold *= _traumaSize.Toughness(body);

        var severity = 0f;
        foreach (var (part, anatomy) in _body.GetBodyChildren(body))
        {
            if (!TryComp(part, out WoundableComponent? woundable) || woundable.WoundsContainer is not { Count: > 0 })
                continue;

            var local = PartTrauma((part, woundable));
            // A mangled extremity alone cannot incapacitate a patient indefinitely.
            severity += anatomy.PartType is BodyPartType.Head or BodyPartType.Torso
                ? local : MathF.Min(60f, local * 0.6f);
        }

        var woundSeverity = severity;
        if (severity > 0f)
        {
            severity += 35f * (1f - _traumaLife.GetBrainActivity(body));
            severity += 30f * Math.Clamp(1f - body.Comp.BloodFraction, 0f, 1f);
            if (_traumaLife.HeartImpaired(body))
                severity += 15f;
        }

        var comp = body.Comp;
        comp.Trauma = threshold > 0f ? severity / threshold : 0f;
        if (!mechanical || comp.Trauma < OverloadThreshold)
            comp.Overloads = 0;

        var recovery = Math.Clamp(_configuration.GetCVar(WolfmedCVars.TraumaRecovery), 0.1f, 0.95f);
        if (comp.Overloads >= MaxOverloads)
            recovery = MathF.Min(recovery, 0.45f);

        comp.TraumaLocked = comp.Trauma >= 1f || comp.TraumaLocked && comp.Trauma >= recovery;
        return woundSeverity;
    }

    /// <summary>Weight physical injuries on one part, excluding heat from mixed mechanical wounds.</summary>
    private float PartTrauma(Entity<WoundableComponent> part)
    {
        var local = 0f;
        var worst = 0f;
        foreach (var wound in _traumaWounds.GetWounds(part.AsNullable()))
        {
            var weight = wound.Comp.State switch
            {
                WoundState.Open => 1f,
                WoundState.Stabilized => 0.5f,
                _ => 0f,
            };
            if (weight == 0f)
                continue;

            // Burns, fluid loss and core heat have their own progression and treatment.
            var types = _traumaPrototypes.Index(wound.Comp.Prototype).DamageTypes;
            if (!types.ContainsKey("Blunt") && !types.ContainsKey("Slash") && !types.ContainsKey("Piercing"))
                continue;

            var injury = _ladders.TraumaSeverity(wound);
            if (types.ContainsKey("Heat") && TryComp(part, out DamageableComponent? partDamage))
            {
                // Generic mechanical wounds can also accumulate heat damage.
                var damage = partDamage.Damage.DamageDict;
                injury = MathF.Min(injury, (damage.GetValueOrDefault("Blunt") +
                    damage.GetValueOrDefault("Slash") + damage.GetValueOrDefault("Piercing")).Float());
            }

            // A promoted wound can still carry more trauma than its current severity.
            var contribution = weight * MathF.Max(0f, injury - 5f);
            local += contribution;
            worst = MathF.Max(worst, contribution);
        }

        // A single injury often creates several findings on the same part.
        return worst + 0.35f * (local - worst);
    }

    /// <summary>Repeated overloads slow the reboot and can lock a damaged chassis until repaired.</summary>
    private float StartReboot(WolfmedConsciousnessComponent comp)
    {
        if (comp.Trauma < OverloadThreshold)
            return _rebootSeconds;

        comp.Overloads = Math.Min(MaxOverloads, comp.Overloads + 1);
        if (comp.Overloads >= MaxOverloads && comp.Trauma >= 0.65f)
            comp.TraumaLocked = true;

        return _rebootSeconds + (8f * MathF.Min(1f, comp.Trauma) + 4f * (comp.Overloads - 1));
    }

    /// <summary>Warn nearby observers when the last timed barrier to waking is about to clear.</summary>
    private void AnnounceWake(Entity<WolfmedConsciousnessComponent> body, bool mechanical)
    {
        if (GetWakeWindow(body) is not { } window)
        {
            body.Comp.WakeAnnounced = false;
            return;
        }

        if (body.Comp.WakeAnnounced || (window.End - _timing.CurTime).TotalSeconds > 2)
            return;

        body.Comp.WakeAnnounced = true;
        Cue(body, mechanical);
    }

    private void Cue(EntityUid body, bool mechanical)
    {
        _recoveryPopup.PopupEntity(Loc.GetString(mechanical ? "wolfmed-reboot-near" : "wolfmed-wake-near",
            ("target", body)), body);
        _recoveryAudio.PlayPvs(new SoundPathSpecifier(mechanical
            ? "/Audio/Machines/quickbeep.ogg" : "/Audio/Effects/rustle3.ogg"), body,
            AudioParams.Default.WithVolume(-7f));
    }

    private void UpdateRecovery(Entity<WolfmedConsciousnessComponent> body, WolfmedConsciousness target, bool mechanical)
    {
        if (target != WolfmedConsciousness.Unconscious && body.Comp.State == WolfmedConsciousness.Unconscious)
        {
            if (!body.Comp.WakeAnnounced)
                Cue(body, mechanical);
            body.Comp.RecoveryUntil = _timing.CurTime + TimeSpan.FromSeconds(4);
            EnsureComp<WolfmedRecoveringComponent>(body);
            _recoveryMovement.RefreshMovementSpeedModifiers(body);
        }
        else if (body.Comp.RecoveryUntil != TimeSpan.Zero &&
                 (target == WolfmedConsciousness.Unconscious || _timing.CurTime >= body.Comp.RecoveryUntil))
        {
            EndPenalty(body, body.Comp);
        }

        // An upright body's two-second poll can otherwise skip the end of recovery.
        if (body.Comp.RecoveryUntil != TimeSpan.Zero && body.Comp.NextEvaluation > body.Comp.RecoveryUntil)
            body.Comp.NextEvaluation = body.Comp.RecoveryUntil;
    }

    private void EndPenalty(EntityUid uid, WolfmedConsciousnessComponent comp)
    {
        comp.RecoveryUntil = TimeSpan.Zero;
        if (RemComp<WolfmedRecoveringComponent>(uid))
            _recoveryMovement.RefreshMovementSpeedModifiers(uid);
    }

    private void ClearRecovery(EntityUid uid, WolfmedConsciousnessComponent comp)
    {
        EndPenalty(uid, comp);
        comp.ManualRebootUntil = TimeSpan.Zero;
        comp.WakeAnnounced = false;
    }
}
