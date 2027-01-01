using System.Linq;
using Content.Server._WG.Remade.Abilities;
using Content.Server._WG.Remade.Conversion;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.Remade.Holds;

/// <summary>
/// The limb toll: the Remade take a couple of limbs off someone and no more, however long they are at them. It counts
/// what the swarm tears off, what a maw eats and what their own hits sever through Wolfmed, and past the limit it
/// refuses the next. Each hit on a body is put down to whoever dealt it, so a crewmate's shot is neither counted nor
/// refused. A blast still takes what it takes.
/// </summary>
public sealed partial class WGRemadeHoldSystem
{
    /// <summary>Someone struck who has lost nothing is forgotten after this.</summary>
    private static readonly TimeSpan UnhurtMemory = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PruneRate = TimeSpan.FromSeconds(5);

    private TimeSpan _nextPrune;

    private void InitializeLimbs()
    {
        SubscribeLocalEvent<WGRemadeMauledComponent, BeforeDamageChangedEvent>(OnBeforeDamage,
            before: [typeof(WoundDamageRoutingSystem)]);
        SubscribeLocalEvent<WGRemadeMauledComponent, WolfmedSeverAttemptEvent>(OnSeverAttempt);
        SubscribeLocalEvent<WolfmedPartDamageEvent>(OnPartDamage);
        SubscribeLocalEvent<WolfmedPartAmputatedEvent>(OnAmputated);
    }

    /// <summary>
    /// A Remade is hurting someone now: a limb its hit severs is counted against what they may take, and refused past
    /// it. <paramref name="feeder"/> sets the numbers; with none, nothing is put down to the Remade.
    /// </summary>
    public void Struck(EntityUid victim, EntityUid? feeder)
    {
        if (TerminatingOrDeleted(victim)
            || !HasComp<BodyComponent>(victim)
            || !HasComp<MobStateComponent>(victim)
            || HasComp<WGRemadeComponent>(victim)
            || HasComp<WGRemadeAbilitiesComponent>(victim))
        {
            return;
        }

        var now = _timing.CurTime;
        var mauled = EnsureComp<WGRemadeMauledComponent>(victim);
        if (TryComp<WGRemadeFeederComponent>(feeder, out var comp))
        {
            mauled.MaxLimbs = comp.MaxLimbs;
            mauled.Memory = comp.LimbMemory;
            mauled.HitByRemade = true;
            mauled.HitTick = _timing.CurTick;
        }

        if (mauled.Limbs == 0)
            mauled.ForgetAt = now + UnhurtMemory;
    }

    /// <summary>Whether the Remade may take another limb off them.</summary>
    public bool MayTakeLimb(EntityUid victim)
    {
        return !TryComp<WGRemadeMauledComponent>(victim, out var mauled)
            || mauled.Limbs < mauled.MaxLimbs
            || _timing.CurTime >= mauled.ForgetAt;
    }

    /// <summary>
    /// Takes a limb off someone if the Remade may still have one of theirs, and counts it. Returns the limb, detached.
    /// It never takes someone's last arm or last leg, or a limb their armour locks on; with nothing else to take it
    /// returns null.
    /// </summary>
    public EntityUid? TakeLimb(EntityUid victim)
    {
        if (!MayTakeLimb(victim) || !TryComp<BodyComponent>(victim, out var body))
            return null;

        var attached = _body.WgLimbs((victim, body));
        var limbs = attached
            .Where(part => _wolfmedBody.MayDetach(part.Id)
                && ArmourLetsGo(victim, part.Id)
                && (part.Component.PartType is not (BodyPartType.Arm or BodyPartType.Leg)
                    || attached.Count(other => other.Component.PartType == part.Component.PartType) > 1))
            .ToList();

        if (limbs.Count == 0)
            return null;

        var limb = _random.Pick(limbs).Id;
        if (!_wolfmedBody.TryDetachPart(limb))
            return null;

        CountLimb(victim);
        return limb;
    }

    /// <summary>
    /// Whether what they wear lets a limb be pulled off. A pull deals no damage, so a limb lock that only breaks under
    /// a heavy hit holds.
    /// </summary>
    private bool ArmourLetsGo(EntityUid victim, EntityUid limb)
    {
        var attempt = new WolfmedSeverAttemptEvent(limb, FixedPoint2.Zero);
        RaiseLocalEvent(victim, ref attempt);
        return !attempt.Cancelled;
    }

    private void CountLimb(EntityUid victim)
    {
        var now = _timing.CurTime;
        var mauled = EnsureComp<WGRemadeMauledComponent>(victim);
        if (now >= mauled.ForgetAt)
            mauled.Limbs = 0;

        mauled.Limbs++;
        mauled.ForgetAt = now + TimeSpan.FromSeconds(mauled.Memory);
    }

    /// <summary>
    /// Puts the hit about to land down to whoever dealt it, before Wolfmed routes it and severs anything. Wolfmed's own
    /// pass back into the body carries the same origin.
    /// </summary>
    private void OnBeforeDamage(Entity<WGRemadeMauledComponent> ent, ref BeforeDamageChangedEvent args)
    {
        ent.Comp.HitByRemade = args.Origin is { } origin && HasComp<WGRemadeFeederComponent>(origin);
        ent.Comp.HitTick = _timing.CurTick;
    }

    /// <summary>Whether the hit landing on them now is a Remade's.</summary>
    private bool RemadeHit(WGRemadeMauledComponent mauled)
    {
        return mauled.HitByRemade && mauled.HitTick == _timing.CurTick;
    }

    /// <summary>A Remade's hit is about to sever a limb: refused once they have had their share.</summary>
    private void OnSeverAttempt(Entity<WGRemadeMauledComponent> ent, ref WolfmedSeverAttemptEvent args)
    {
        if (args.Cancelled || args.IsExplosion || !RemadeHit(ent.Comp))
            return;

        if (!MayTakeLimb(ent))
            args.Cancelled = true;
    }

    /// <summary>A Remade's first hit on someone, before they were marked: marks them so the rest of the hit counts.</summary>
    private void OnPartDamage(ref WolfmedPartDamageEvent args)
    {
        if (args.Origin is { } origin && HasComp<WGRemadeFeederComponent>(origin))
            Struck(args.Body, origin);
    }

    private void OnAmputated(ref WolfmedPartAmputatedEvent args)
    {
        if (TryComp<WGRemadeMauledComponent>(args.Body, out var mauled) && RemadeHit(mauled))
            CountLimb(args.Body);
    }

    private void UpdateLimbs(TimeSpan now)
    {
        if (now < _nextPrune)
            return;

        _nextPrune = now + PruneRate;
        var query = EntityQueryEnumerator<WGRemadeMauledComponent>();
        while (query.MoveNext(out var uid, out var mauled))
        {
            if (now >= mauled.ForgetAt)
                RemCompDeferred<WGRemadeMauledComponent>(uid);
        }
    }
}
