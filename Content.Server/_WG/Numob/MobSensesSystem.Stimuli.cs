using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;

namespace Content.Server._WG.Numob;

/// <summary>The stimuli mobs sense: damage, near misses and gunfire, and the alerts they pass to allies.</summary>
public sealed partial class MobSensesSystem
{
    private void OnDamageChanged(Entity<MobSensesComponent> ent, ref DamageChangedEvent args)
    {
        if (!_ai.Running || !args.DamageIncreased)
            return;

        ent.Comp.Resting = false;
        // Any harm, with an attacker or none, ends low energy and keeps the mob busy a while.
        ent.Comp.LowEnergy = false;
        ent.Comp.HarmedUntil = _timing.CurTime + ent.Comp.HarmAwake;
        if (_ai.Tracing && args.DamageDelta != null)
        {
            EntityUid? dealer = args.Origin is { } source ? _ai.Attacker(source) : null;
            var ally = dealer is { } other && other != ent.Owner && Exists(other) && _ai.IsAlly(ent.Owner, other);
            _ai.TraceHurt(ent, dealer, args.DamageDelta, ally);
        }

        if (!_ai.TryAttacker(ent.Owner, args.Origin, out var origin))
        {
            HurtBySurroundings(ent, args.DamageDelta);
            return;
        }

        var damage = args.DamageDelta?.GetTotal().Float() ?? 0f;
        if (damage > 0f)
            _hosts.Hurt(ent.Owner, origin);

        // Fire from off the grid, such as another ship's guns: the tiles round the hit are kept off.
        if (damage > 0f && Transform(origin).GridUid != Transform(ent).GridUid)
            _hazard.RecordGunfire(ent.Owner);

        if (HasComp<NumobComponent>(origin) && _ai.IsAlly(ent.Owner, origin))
        {
            _ai.Log(origin, MobDecisionKind.FriendlyHit, _transform.GetMapCoordinates(ent), damage);
            Log.Debug($"{ToPrettyString(origin)} hit its ally {ToPrettyString(ent)} for {damage}.");
        }

        if (damage > 0f)
            _mercy.OnHit(ent, origin);

        if (_mobState.IsAlive(ent))
            RecordThreat(ent, origin, damage);

        MeleeNoise(ent, origin);
    }

    /// <summary>Marks the mob's tile as a hazard and makes it rethink, so it gets away from what hurt it.</summary>
    private void HurtBySurroundings(Entity<MobSensesComponent> ent, DamageSpecifier? delta)
    {
        if (delta == null || !_mobState.IsAlive(ent) || !TryComp<MobHazardComponent>(ent, out var hazard))
            return;

        var wasHurt = _timing.CurTime < hazard.HurtUntil;
        _hazard.RecordHurt((ent, hazard), delta);
        if (!wasHurt && _timing.CurTime < hazard.HurtUntil)
            Rethink(ent, ent.Comp);
    }

    private void OnFlyBy(Entity<FlyBySoundComponent> ent, ref StartCollideEvent args)
    {
        if (!_ai.Running || args.OurFixtureId != SharedFlyBySoundSystem.FlyByFixture)
            return;

        if (!TryComp<MobSensesComponent>(args.OtherEntity, out var senses)
            || !TryComp<ProjectileComponent>(ent, out var projectile)
            || projectile.Shooter is not { } shooter
            || shooter == args.OtherEntity
            || _ai.IsAlly(args.OtherEntity, shooter))
            return;

        RecordThreat((args.OtherEntity, senses), shooter);

        var ev = new MobNearMissEvent(shooter);
        RaiseLocalEvent(args.OtherEntity, ref ev);
    }

    /// <summary>Shots at or below this sound range count as quiet.</summary>
    public const float QuietGunRange = 8f;

    private void OnGunShot(Entity<GunComponent> ent, ref GunShotEvent args)
    {
        // A suppressor swaps in a short-range sound rather than none.
        var quiet = ent.Comp.SoundGunshotModified is not { } sound || sound.Params.MaxDistance <= QuietGunRange;
        var heard = new MobGunHeardEvent(ent, args.User, quiet, args.ToCoordinates);
        RaiseLocalEvent(ref heard);
        HearGun(args.User, ent.Comp, quiet);
        // A suppressor hides the flash as well as the bang.
        if (!quiet)
            MuzzleFlash(args.User);
    }

    private void HearGun(EntityUid user, GunComponent gun, bool quiet)
    {
        if (!_ai.Running)
            return;

        if (HasComp<NumobComponent>(user))
        {
            _ai.Tally(NumobStat.Shots);
            var fired = new MobFiredEvent(gun);
            RaiseLocalEvent(user, ref fired);
        }

        var now = _timing.CurTime;
        if (now >= _heardShootersUntil)
        {
            _heardShooters.Clear();
            _heardShootersUntil = now + ShotWindow;
        }

        if (!HasComp<MobStateComponent>(user) || !_heardShooters.Add(user))
            return;

        if (!quiet)
            _wary.HeardShot(user);
        Hear(_transform.GetMapCoordinates(user), user, quiet ? QuietSound : GunshotSound, !quiet);
    }

    /// <summary>Tells modules the mob's group learned of a hostile (<see cref="MobGroupContactEvent"/>).</summary>
    private void RaiseContact(EntityUid mob, EntityUid hostile, MapCoordinates at)
    {
        if (!_groups.TryGetKey(mob, out var key))
            return;

        var ev = new MobGroupContactEvent(key, mob, hostile, at);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Records an attacker as a threat, raises a loud alert and alerts allies.</summary>
    public void RecordThreat(Entity<MobSensesComponent> ent, EntityUid threat, float damage = 0f)
    {
        if (threat == ent.Owner || !Exists(threat) || _ai.IsAlly(ent.Owner, threat))
            return;

        var now = _timing.CurTime;
        var position = _transform.GetMapCoordinates(threat);
        var anchored = _ai.Anchor(position);
        if (HasComp<MobStateComponent>(threat))
        {
            var entry = Find(ent.Comp.Known, threat);
            if (entry == null)
            {
                entry = new MobKnownHostile { Uid = threat, Weapon = GetWeapon(threat) };
                ent.Comp.Known.Add(entry);
                RaiseContact(ent.Owner, threat, position);
            }

            entry.Position = anchored;
            entry.PositionAt = now;
            entry.SensedAt = now;
            entry.Damage += damage;
            if (damage > 0f)
                _memory.Fought(ent, threat);

            // Known as long as a hostile it saw, though it counts as the mob's threat only for its threat memory.
            var known = now + (ent.Comp.ThreatMemory > ent.Comp.HostileMemory ? ent.Comp.ThreatMemory : ent.Comp.HostileMemory);
            if (entry.KnownUntil < known)
                entry.KnownUntil = known;
        }

        if (ent.Comp.Threat != threat || now >= ent.Comp.ThreatUntil)
            Rethink(ent, ent.Comp);

        ent.Comp.Threat = threat;
        ent.Comp.ThreatPosition = anchored;
        ent.Comp.ThreatUntil = now + ent.Comp.ThreatMemory;
        ent.Comp.LoudUntil = now + ent.Comp.LoudMemory;

        // An ally's alert gave this aggro, but the attacker now hits the mob itself, so it lasts from this hit.
        if (_aggro.Has(ent, threat, AlertAggro))
            _aggro.Claim(ent, threat, AlertAggro, ent.Comp.ThreatUntil);

        SetAlert(ent, ent.Comp, position, now, MobAlertKind.Loud);
        AlertAllies(ent, position, HasComp<MobStateComponent>(threat) ? threat : null, now);
    }

    /// <summary>Alerts allies in range and passes on the attacker or hostile, then reports it over comms.</summary>
    private void AlertAllies(Entity<MobSensesComponent> ent, MapCoordinates position, EntityUid? aggro, TimeSpan now, EntityUid? spotted = null)
    {
        if (ent.Comp.AlertRange <= 0f || now < ent.Comp.NextAlert)
        {
            _comms.Report(ent, position, aggro, spotted, now);
            return;
        }

        ent.Comp.NextAlert = now + ent.Comp.AlertCooldown;
        var own = _transform.GetMapCoordinates(ent);
        _listeners.Clear();
        _lookup.GetEntitiesInRange(own, ent.Comp.AlertRange, _listeners, LookupFlags.Uncontained);

        foreach (var ally in _listeners)
        {
            if (HearsAlert(ent, own, ally))
                Tell(ally, position, aggro, spotted, now);
        }

        _comms.Report(ent, position, aggro, spotted, now);
    }

    /// <summary>Whether a living ally in alert range hears the mob's alert: any does, or by its mode only one that sees it.</summary>
    private bool HearsAlert(Entity<MobSensesComponent> ent, MapCoordinates own, EntityUid ally)
    {
        return ally != ent.Owner
            && _mobState.IsAlive(ally)
            && IsAllyCached(ent.Owner, ally)
            && (ent.Comp.AlertMode != MobAlertMode.Witness || CanSee(_transform.GetMapCoordinates(ally), own));
    }

    /// <summary>
    /// Passes a wary mob's notice of its threat to the allies that hear its alerts, outside the alert cooldown, as its
    /// state changes pace it. Wary allies take the threat and grow uneasy, or with <paramref name="react"/> react to it;
    /// others get a contact alert when it reacts, and the threat as a hostile only if their side is hostile to it.
    /// </summary>
    public void WarnAllies(EntityUid uid, bool react)
    {
        if (!TryComp<MobSensesComponent>(uid, out var senses)
            || senses.AlertRange <= 0f
            || !TryGetThreatPosition(uid, out var position))
            return;

        var now = _timing.CurTime;
        var threat = now < senses.ThreatUntil ? senses.Threat : null;
        // What the mob only fears, its senses hold.
        var spotted = threat is { } seen && Find(senses.Known, seen) is { Held: false } ? threat : null;
        var own = _transform.GetMapCoordinates(uid);
        _listeners.Clear();
        _lookup.GetEntitiesInRange(own, senses.AlertRange, _listeners, LookupFlags.Uncontained);
        foreach (var ally in _listeners)
        {
            if (!HearsAlert((uid, senses), own, ally))
                continue;

            if (TryComp<MobWaryComponent>(ally, out var wary))
            {
                _wary.Startle((ally, wary), threat, position, react, false);
                continue;
            }

            if (!react)
                continue;

            SetAlert(ally, ally.Comp, position, now, MobAlertKind.Contact);
            MarkHostile(ally, position, null, spotted, now);
        }
    }

    /// <summary>Gives an ally a contact alert at the position, the hostile seen there and aggro on the attacker.</summary>
    public void Tell(Entity<MobSensesComponent> ally, MapCoordinates position, EntityUid? aggro, EntityUid? spotted, TimeSpan now)
    {
        // A wary mob takes its reaction to an attacker, or its unease at a sighting, from its own state machine.
        if (TryComp<MobWaryComponent>(ally, out var wary))
        {
            if (aggro != null)
                _wary.Startle((ally, wary), aggro, position, true, false);
            else if (spotted != null)
                _wary.Startle((ally, wary), spotted, position, false, false);

            if (wary.Reaction != MobWaryReaction.Flee)
                SetAlert(ally, ally.Comp, position, now, MobAlertKind.Contact);

            return;
        }

        SetAlert(ally, ally.Comp, position, now, MobAlertKind.Contact);
        MarkHostile(ally, position, aggro, spotted, now);
    }

    /// <summary>
    /// Makes the hostile seen at the position known to the mob, and claims aggro on the attacker for its threat
    /// memory under <see cref="AlertAggro"/>, whatever its temperament.
    /// </summary>
    public void MarkHostile(Entity<MobSensesComponent> ent, MapCoordinates position, EntityUid? aggro, EntityUid? spotted, TimeSpan now)
    {
        if (spotted is { } seen)
            Recall(ent, seen, _ai.Anchor(position), now, now);

        if (aggro is { } attacker)
            _aggro.Claim(ent, attacker, AlertAggro, now + ent.Comp.ThreatMemory);
    }
}
