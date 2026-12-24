using System.Numerics;
using Content.Shared._WG.RaceOni.DrunkenSchool;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>
/// Fighting drunk: a heavy blow that shows two wedges and lands in one, a dodge that drifts, and a fall that is no
/// accident. Which side it is comes from the moment the move began, so the client and the server agree on it.
/// </summary>
public sealed partial class WGMeleeCombatSystem
{
    /// <summary>How far to the side of the facing each wedge is.</summary>
    public static readonly Angle SplitAngle = Angle.FromDegrees(42);

    /// <summary>How far a dodge drifts from where it was pointed.</summary>
    private static readonly Angle Drift = Angle.FromDegrees(25);

    /// <summary>How long blows pass over someone who fell flat, and what it costs.</summary>
    private static readonly TimeSpan FlatEvade = TimeSpan.FromSeconds(0.7);
    private const float FlatCost = 15f;

    /// <summary>Width, in degrees, a split blow may be off the wedge that is real; slack for network lag.</summary>
    private const float SplitAimArc = 50f;

    /// <summary>Where the real wedge of a heavy blow points, off the way the body faces. Nothing for a mode with one wedge.</summary>
    public Angle SplitOffset(EntityUid uid, WGMeleeCombatantComponent combatant, EntityUid weapon)
    {
        return CurrentMode(uid, weapon).Sways ? new Angle(SplitAngle.Theta * Side(combatant.WindupStart)) : Angle.Zero;
    }

    /// <summary>One or minus one, as good as random, and the same wherever it is asked.</summary>
    private static int Side(TimeSpan moment)
    {
        var mixed = (uint) (moment.Ticks / TimeSpan.TicksPerMillisecond) * 2654435761u;
        return (mixed >> 13 & 1) == 0 ? 1 : -1;
    }

    private Vector2 DriftDodge(EntityUid uid, Vector2 direction)
    {
        return Stance(uid)?.Sways == true ? new Angle(Drift.Theta * Side(_timing.CurTime)).RotateVec(direction) : direction;
    }

    /// <summary>A dodge with nowhere to go, for someone who sways: down they go, on purpose.</summary>
    private bool TryFallFlat(EntityUid uid)
    {
        if (Stance(uid)?.Sways != true || !TryComp<WGMeleeCombatantComponent>(uid, out var combatant))
            return false;

        var now = _timing.CurTime;
        if (now < combatant.NextDodge || IsAttackLocked(uid) || combatant.WindupWeapon != null)
        {
            NotReady(uid);
            return false;
        }

        if (!CanAfford(uid, FlatCost))
        {
            TooTired(uid);
            return false;
        }

        _stamina.TakeStaminaDamage(uid, FlatCost, visual: false, immediate: false);
        LowerGuard((uid, combatant));
        combatant.DodgeStartedAt = now;
        combatant.EvadeUntil = now + FlatEvade;
        combatant.EvadeRefund = false;
        combatant.NextDodge = now + Seconds(uid, uid, WGMeleeStat.DodgeCooldown);
        Exert(combatant);
        Dirty(uid, combatant);
        var fell = new WGFellFlatEvent();
        RaiseLocalEvent(uid, ref fell);
        return true;
    }
}
