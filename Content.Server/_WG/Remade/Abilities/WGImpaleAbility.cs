using Content.Server._WG.Remade.Holds;
using Content.Shared.Damage;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Server._WG.Remade.Abilities;

/// <summary>
/// It rears back, drives a limb through whoever is in reach and holds them there, biting. The victim can't walk but keeps
/// their hands. It lets go when its time is up, when the victim wrenches free by moving, when it is hurt enough, shoved,
/// or loses a limb it holds with; thrown off, it reels. Nobody is pinned twice in a row (<see cref="Mercy"/>).
/// </summary>
public sealed partial class WGImpaleAbility : WGAbility
{
    /// <summary>Seconds it rears back before it stabs. The warning.</summary>
    [DataField]
    public float WindUp = 0.6f;

    /// <summary>How far the stab reaches when it lands.</summary>
    [DataField]
    public float Reach = 2f;

    /// <summary>The longest it holds on, in seconds.</summary>
    [DataField]
    public float Hold = 6f;

    /// <summary>Seconds between bites while it holds.</summary>
    [DataField]
    public float BiteInterval = 1.5f;

    /// <summary>Fresh movement presses that wrench the victim free.</summary>
    [DataField]
    public int Struggle = 6;

    /// <summary>Damage taken while holding that makes it let go.</summary>
    [DataField]
    public float BreakDamage = 30f;

    /// <summary>Seconds it reels, doing nothing, when thrown off. Half as long again when hurt or cut loose.</summary>
    [DataField]
    public float Reel = 1.5f;

    /// <summary>Seconds after the hold ends before anything can pin the victim again.</summary>
    [DataField]
    public float Mercy = 5f;

    /// <summary>The limbs it holds with. It needs one to start, and lets go when it loses any of them while holding.</summary>
    [DataField]
    public List<string> HoldLimbs = new();

    /// <summary>What the stab does.</summary>
    [DataField]
    public DamageSpecifier Damage = new();

    /// <summary>What each bite does.</summary>
    [DataField]
    public DamageSpecifier BiteDamage = new();

    /// <summary>Bleeding each bite adds.</summary>
    [DataField]
    public float Bleed = 1.5f;

    /// <summary>
    /// Seconds between stabs with a free limb while it holds and bites; 0 for none. It needs a limb in
    /// <see cref="PunctureLimbs"/> that isn't the one it holds with.
    /// </summary>
    [DataField]
    public float PunctureInterval;

    /// <summary>The limbs it stabs with while it holds. Where they are the ones it holds with, it needs two.</summary>
    [DataField]
    public List<string> PunctureLimbs = new();

    /// <summary>What each of those stabs does.</summary>
    [DataField]
    public DamageSpecifier PunctureDamage = new();

    [DataField]
    public SoundSpecifier? HitSound;

    [DataField]
    public SoundSpecifier? BiteSound;

    [DataField]
    public SoundSpecifier? PunctureSound;

    /// <summary>Fluent ids: the warning, the stab as the victim and as others read it, and the bite.</summary>
    [DataField]
    public LocId WarnText = "wg-remade-impale-warn";

    [DataField]
    public LocId StabText = "wg-remade-impale-stab";

    [DataField]
    public LocId StabSelfText = "wg-remade-impale-stab-self";

    [DataField]
    public LocId BiteText = "wg-remade-impale-bite";

    [DataField]
    public LocId PunctureText = "wg-remade-impale-puncture";

    private enum Phase : byte
    {
        Idle,
        WindUp,
        Held,
        Reel,
    }

    /// <summary>Times it has pinned someone.</summary>
    [ViewVariables]
    public int Pins;

    /// <summary>Bites it has taken while holding.</summary>
    [ViewVariables]
    public int Bites;

    /// <summary>Stabs it has made with a free limb while holding.</summary>
    [ViewVariables]
    public int Punctures;

    /// <summary>Who it has pinned now, if anyone.</summary>
    [ViewVariables]
    public EntityUid? Victim => _phase == Phase.Held ? _target : null;

    private Phase _phase;
    private TimeSpan _phaseEnd;
    private TimeSpan _nextBite;
    private TimeSpan _nextPuncture;
    private EntityUid _target;
    private float _damageAtStart;
    private int _limbsAtStart;

    public WGImpaleAbility()
    {
        Cooldown = 9f;
        Range = 1.7f;
    }

    public override float SpeedModifier => _phase == Phase.Idle ? 1f : 0f;

    public override WGAbilityResult TryStart(in WGAbilityContext ctx)
    {
        if (!InRange(ctx, out var target)
            || HoldLimbs.Count > 0 && ctx.System.Roster.Remaining(ctx.Owner, HoldLimbs) == 0
            || !ctx.System.Holds.CanPin(target)
            || !ctx.System.CanSee(ctx.Owner, target, Range + 0.5f))
        {
            return WGAbilityResult.None;
        }

        _phase = Phase.WindUp;
        _target = target;
        _phaseEnd = ctx.Now + TimeSpan.FromSeconds(WindUp);
        ctx.System.Play(ctx.Owner, Sound);
        ctx.System.Popup(Loc.GetString(WarnText, ("mob", ctx.Owner), ("target", target)), ctx.Owner, PopupType.MediumCaution);
        return WGAbilityResult.Running;
    }

    public override bool Update(in WGAbilityContext ctx, float frameTime)
    {
        switch (_phase)
        {
            case Phase.WindUp:
                return Stab(ctx);
            case Phase.Held:
                return Grip(ctx);
            case Phase.Reel:
                return ctx.System.Holds.IsReeling(ctx.Owner);
            default:
                return false;
        }
    }

    public override void Stop(in WGAbilityContext ctx)
    {
        if (_phase is Phase.Held or Phase.Reel)
            ctx.System.Holds.Drop(ctx.Owner);

        _phase = Phase.Idle;
    }

    private bool Stab(in WGAbilityContext ctx)
    {
        if (ctx.System.IsDead(_target))
            return false;

        ctx.System.KeepTarget(ctx.Owner, _target);
        if (ctx.Now < _phaseEnd)
            return true;

        // They got clear while it reared back, or it lost what it holds with: the stab finds nothing.
        if (ctx.System.Distance(ctx.Owner, _target) > Reach
            || !ctx.System.CanSee(ctx.Owner, _target, Reach + 0.5f)
            || HoldLimbs.Count > 0 && ctx.System.Roster.Remaining(ctx.Owner, HoldLimbs) == 0)
        {
            return false;
        }

        ctx.System.Roster.Strike(ctx.Owner, _target, Damage);
        ctx.System.Play(_target, HitSound);
        if (!ctx.System.Holds.TryPin(ctx.Owner, _target, Struggle, Reel, Mercy))
            return false;

        Pins++;
        _phase = Phase.Held;
        _phaseEnd = ctx.Now + TimeSpan.FromSeconds(Hold);
        _nextBite = ctx.Now + TimeSpan.FromSeconds(BiteInterval);
        // Out of step with the bites, so one or the other lands every beat.
        _nextPuncture = ctx.Now + TimeSpan.FromSeconds(PunctureInterval * 0.5f);
        _damageAtStart = ctx.System.Roster.TotalDamage(ctx.Owner);
        _limbsAtStart = ctx.System.Roster.Remaining(ctx.Owner, HoldLimbs);
        ctx.System.PopupSplit(
            Loc.GetString(StabSelfText, ("mob", ctx.Owner), ("target", _target)),
            Loc.GetString(StabText, ("mob", ctx.Owner), ("target", _target)),
            _target);
        return true;
    }

    private bool Grip(in WGAbilityContext ctx)
    {
        var holds = ctx.System.Holds;
        if (!holds.IsPinnedBy(_target, ctx.Owner))
        {
            // Thrown off: it stands there reeling, if whoever did it earned that.
            if (!holds.IsReeling(ctx.Owner))
                return false;

            _phase = Phase.Reel;
            return true;
        }

        if (HoldLimbs.Count > 0 && ctx.System.Roster.Remaining(ctx.Owner, HoldLimbs) < _limbsAtStart)
        {
            holds.Break(_target, WGHoldBreak.Severed);
            return true;
        }

        if (ctx.System.Roster.TotalDamage(ctx.Owner) - _damageAtStart >= BreakDamage)
        {
            holds.Break(_target, WGHoldBreak.Hurt);
            return true;
        }

        if (ctx.Now >= _phaseEnd)
        {
            holds.Break(_target, WGHoldBreak.Released);
            return false;
        }

        ctx.System.KeepTarget(ctx.Owner, _target);
        if (PunctureInterval > 0f && ctx.Now >= _nextPuncture)
        {
            _nextPuncture = ctx.Now + TimeSpan.FromSeconds(PunctureInterval);
            if (FreeLimbs(ctx) > 0)
            {
                Punctures++;
                holds.Feed(ctx.Owner, _target, PunctureDamage, Bleed, PunctureSound, PunctureText);
            }
        }

        if (ctx.Now < _nextBite)
            return true;

        Bites++;
        _nextBite = ctx.Now + TimeSpan.FromSeconds(BiteInterval);
        holds.Feed(ctx.Owner, _target, BiteDamage, Bleed, BiteSound, BiteText);
        return true;
    }

    /// <summary>The limbs it has to stab with besides the one through its victim.</summary>
    private int FreeLimbs(in WGAbilityContext ctx)
    {
        var free = ctx.System.Roster.Remaining(ctx.Owner, PunctureLimbs);
        foreach (var limb in PunctureLimbs)
        {
            if (HoldLimbs.Contains(limb))
                return free - 1;
        }

        return free;
    }
}
