using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.ShipShields;
using Content.Shared._Mono.Company;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.ShipTactics;

/// <summary>
/// Defending a hull that stays put, such as a stronghold's hub. The hull keeps a tally of what each vessel has lately
/// done to it and its guards; a guard that holds station shifts round it into the line of fire of the greatest threat
/// its doctrine lets it reach, and whoever sends ships out for the hull asks here which attacker to send them at.
/// </summary>
public sealed partial class WGShipTacticsSystem
{
    /// <summary>What is left of a tally each time the packs are worked out: half is forgotten in about 45 s.</summary>
    private const float ThreatKept = 0.985f;

    /// <summary>The tally under which an attacker is forgotten.</summary>
    private const float ThreatGone = 1f;

    /// <summary>How far from the defended hull an attacker may be and still have guards stand against it.</summary>
    private const float GuardReach = 4000f;

    /// <summary>Metres kept clear between guards abreast, and between a guard and the hull it defends.</summary>
    private const float GuardClear = 30f;

    /// <summary>How near its post a guard on its way back counts as on it.</summary>
    private const float PostRange = 12f;

    /// <summary>How long a hurt guard keeps to its post after it has recovered, and how long a guard leaves the radio alone.</summary>
    private static readonly TimeSpan GuardRest = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan GuardQuiet = TimeSpan.FromSeconds(60);

    private readonly Dictionary<EntityUid, (EntityUid Pilot, WGPilotDutyComponent Duty, WGShipDoctrineComponent Doctrine)> _holders = new();
    private readonly Dictionary<EntityUid, List<(EntityUid Ship, float Threat, Vector2 At)>> _threats = new();
    private readonly Dictionary<(EntityUid Charge, EntityUid Threat), List<EntityUid>> _lines = new();
    private readonly List<float> _scores = new();

    /// <summary>Starts the tally of a hull's attackers, for the ships that defend it. Safe to call again.</summary>
    public void Protect(EntityUid charge)
    {
        if (!TerminatingOrDeleted(charge) && HasComp<MapGridComponent>(charge))
            EnsureComp<WGShipChargeComponent>(charge);
    }

    /// <summary>
    /// Has a ship defend a hull: hits on it count toward that hull's attackers, and while it holds station its
    /// doctrine may shift it into their line of fire. Safe to call again.
    /// </summary>
    public void SetGuard(EntityUid ship, EntityUid charge)
    {
        if (ship == charge || TerminatingOrDeleted(ship) || TerminatingOrDeleted(charge) || !HasComp<MapGridComponent>(ship))
            return;

        Protect(charge);
        var guard = EnsureComp<WGShipGuardComponent>(ship);
        if (guard.Charge == charge)
            return;

        guard.Charge = charge;
        guard.Post = null;
        guard.Blocking = null;
        guard.OffPost = false;
    }

    /// <summary>How great a threat a vessel is to a defended hull right now; 0 for one that has done it no harm lately.</summary>
    public float ThreatOf(EntityUid charge, EntityUid attacker)
    {
        return TryComp<WGShipChargeComponent>(charge, out var comp) && comp.Damage.TryGetValue(attacker, out var damage)
            ? WGPackGeometry.Threat(damage, Tiles(attacker), comp.ThreatSize)
            : 0f;
    }

    /// <summary>
    /// Of several vessels, the one a hull's defenders go for: the greatest threat to it, the one they are on now kept
    /// unless another is clearly greater. Null when none of them has done the hull harm lately.
    /// </summary>
    public EntityUid? TopThreat(EntityUid charge, IReadOnlyList<EntityUid> among, EntityUid? current)
    {
        _scores.Clear();
        var held = -1;
        for (var i = 0; i < among.Count; i++)
        {
            _scores.Add(ThreatOf(charge, among[i]));
            if (among[i] == current)
                held = i;
        }

        var pick = WGPackGeometry.TopThreat(_scores, held);
        return pick >= 0 ? among[pick] : null;
    }

    /// <summary>The attacker whose line of fire a guard stands in, or null while it keeps its post.</summary>
    public EntityUid? BlockedBy(EntityUid ship) => CompOrNull<WGShipGuardComponent>(ship)?.Blocking;

    /// <summary>What a guard is doing for the hull it defends, for the admin command.</summary>
    public readonly record struct GuardReport(EntityUid Grid, string Name, EntityUid Charge, EntityUid? Blocking);

    /// <summary>Every ship that defends a hull.</summary>
    public IEnumerable<GuardReport> Guards()
    {
        var guards = EntityQueryEnumerator<WGShipGuardComponent>();
        while (guards.MoveNext(out var uid, out var guard))
            yield return new GuardReport(uid, Name(uid), guard.Charge, guard.Blocking);
    }

    /// <summary>The vessels that have lately harmed a defended hull, the greatest threat first.</summary>
    public List<(EntityUid Ship, float Threat)> ThreatsTo(EntityUid charge)
    {
        var threats = new List<(EntityUid, float)>();
        if (TryComp<WGShipChargeComponent>(charge, out var comp))
        {
            foreach (var attacker in comp.Damage.Keys)
                threats.Add((attacker, ThreatOf(charge, attacker)));
        }

        threats.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        return threats;
    }

    /// <summary>A handheld shot at a shield is no ship weapon hit.</summary>
    private void OnShieldHit(ref WGShipShieldAttackedEvent args)
    {
        if (_alerts.IsShipWeapon(args.Weapon))
            Tally(args.Grid, args.AttackerGrid, args.Damage);
    }

    /// <summary>Puts a hit on a defended hull or one of its guards down to the vessel that made it; its own side's stray fire is passed over.</summary>
    private void Tally(EntityUid victim, EntityUid attacker, float damage)
    {
        var charge = HasComp<WGShipChargeComponent>(victim) ? victim : CompOrNull<WGShipGuardComponent>(victim)?.Charge;
        if (charge is not { } hull || attacker == hull || TerminatingOrDeleted(attacker)
            || !TryComp<WGShipChargeComponent>(hull, out var comp)
            || CompOrNull<WGShipGuardComponent>(attacker)?.Charge == hull || OwnSide(hull, attacker))
            return;

        comp.Damage[attacker] = comp.Damage.GetValueOrDefault(attacker) + (damage > 0f ? damage : WGPackGeometry.PlainHit);
    }

    /// <summary>Whether a vessel is an NPC ship of a hull's own faction.</summary>
    private bool OwnSide(EntityUid hull, EntityUid other)
    {
        var family = WGCompanyFamily.Of(CompOrNull<CompanyComponent>(hull)?.CompanyName.Id);
        return family.Length > 0 && family == WGCompanyFamily.Of(CompOrNull<CompanyComponent>(other)?.CompanyName.Id)
               && _alerts.NpcFlown(other);
    }

    /// <summary>Notes a pilot at the helm of a defended hull, whose doctrine weighs its attackers, or of a guard that holds station.</summary>
    private void Note(EntityUid pilot, EntityUid grid, WGPilotDutyComponent duty)
    {
        if (TryComp<WGShipChargeComponent>(grid, out var charge))
            charge.ThreatSize = (CompOrNull<WGShipDoctrineComponent>(pilot) ?? _plain).ThreatSize;

        if (duty.AtHelm && duty.Orders == WGPilotOrder.Hold && !duty.Docked && HasComp<WGShipGuardComponent>(grid))
            _holders[grid] = (pilot, duty, CompOrNull<WGShipDoctrineComponent>(pilot) ?? _plain);
    }

    /// <summary>Lets the tallies fade and gives every guard that holds station its place: in a line of fire, or back on its post.</summary>
    private void Defend(TimeSpan now)
    {
        var charges = EntityQueryEnumerator<WGShipChargeComponent>();
        while (charges.MoveNext(out _, out var charge))
        {
            if (charge.Damage.Count == 0)
                continue;

            foreach (var attacker in charge.Damage.Keys.ToArray())
            {
                var left = charge.Damage[attacker] * ThreatKept;
                if (left < ThreatGone || TerminatingOrDeleted(attacker))
                    charge.Damage.Remove(attacker);
                else
                    charge.Damage[attacker] = left;
            }
        }

        _threats.Clear();
        _lines.Clear();
        var guards = EntityQueryEnumerator<WGShipGuardComponent>();
        while (guards.MoveNext(out var uid, out var guard))
        {
            if (TerminatingOrDeleted(guard.Charge))
            {
                RemCompDeferred<WGShipGuardComponent>(uid);
                continue;
            }

            // A guard that is attacking, docked or has nobody at the helm is not ours to place; one that left its post
            // still goes back once it holds again.
            if (!_holders.TryGetValue(uid, out var holder) || Transform(uid).MapID != Transform(guard.Charge).MapID)
            {
                guard.Blocking = null;
                continue;
            }

            var centre = Centre(guard.Charge);
            guard.Post ??= _transform.GetWorldPosition(uid) - centre;
            var threat = Stands(uid, guard, holder.Doctrine, centre, now);
            if (threat is { } blocked)
            {
                if (!_lines.TryGetValue((guard.Charge, blocked), out var line))
                    _lines[(guard.Charge, blocked)] = line = new List<EntityUid>();
                line.Add(uid);
                continue;
            }

            if (!guard.OffPost)
                continue;

            // Back to its post at the same speed, and once there it trims its drift as any holding ship does.
            var post = centre + guard.Post.Value;
            var home = (_transform.GetWorldPosition(uid) - post).Length() <= PostRange;
            _pilots.SetHoldStation((holder.Pilot, holder.Duty), post, home ? null : holder.Doctrine.GuardSpeed);
            if (!home)
                continue;

            guard.Blocking = null;
            guard.OffPost = false;
            _numob.Log(holder.Pilot, "ShipPost");
        }

        foreach (var ((charge, threat), line) in _lines)
            Interpose(charge, threat, line, now);
    }

    /// <summary>
    /// The attacker a holding guard stands against: the greatest threat to the hull it defends within its doctrine's
    /// arc of its own post, the one it already blocks kept unless another is clearly greater. Null keeps its post, as
    /// a hurt guard does until it has recovered.
    /// </summary>
    private EntityUid? Stands(EntityUid ship, WGShipGuardComponent guard, WGShipDoctrineComponent doctrine, Vector2 centre, TimeSpan now)
    {
        if (doctrine.GuardArc <= 0f || guard.Post is not { } post || post.LengthSquared() < 1f)
            return null;

        if (doctrine.WithdrawHull > 0f && _status.HullShare(ship) < doctrine.WithdrawHull || doctrine.WithdrawOnShield && ShieldDown(ship))
        {
            if (guard.Blocking is { } left && now >= guard.RestUntil)
                Hail(ship, guard, "relieve", left, now);
            guard.RestUntil = now + GuardRest;
        }

        if (now < guard.RestUntil)
            return null;

        var arc = doctrine.GuardArc * MathF.PI / 180f;
        var bearing = MathF.Atan2(post.Y, post.X);
        var threats = Threats(guard.Charge, centre);
        _scores.Clear();
        var held = -1;
        for (var i = 0; i < threats.Count; i++)
        {
            var to = threats[i].At - centre;
            var reachable = WGPackGeometry.InArc(MathF.Atan2(to.Y, to.X), bearing, arc);
            _scores.Add(reachable ? threats[i].Threat : 0f);
            if (reachable && threats[i].Ship == guard.Blocking)
                held = i;
        }

        var pick = WGPackGeometry.TopThreat(_scores, held);
        return pick >= 0 ? threats[pick].Ship : null;
    }

    /// <summary>The vessels on a defended hull's map and within reach of it that have lately harmed it, with where they are; worked out once a tick.</summary>
    private List<(EntityUid Ship, float Threat, Vector2 At)> Threats(EntityUid charge, Vector2 centre)
    {
        if (_threats.TryGetValue(charge, out var known))
            return known;

        var threats = _threats[charge] = new List<(EntityUid, float, Vector2)>();
        if (!TryComp<WGShipChargeComponent>(charge, out var comp))
            return threats;

        var map = Transform(charge).MapID;
        foreach (var attacker in comp.Damage.Keys)
        {
            if (TerminatingOrDeleted(attacker) || Transform(attacker).MapID != map)
                continue;

            var at = Centre(attacker);
            if ((at - centre).Length() <= GuardReach)
                threats.Add((attacker, ThreatOf(charge, attacker), at));
        }

        return threats;
    }

    /// <summary>Places the guards that stand against one attacker abreast across its line of fire, each on the side its own post lies.</summary>
    private void Interpose(EntityUid charge, EntityUid threat, List<EntityUid> line, TimeSpan now)
    {
        var centre = Centre(charge);
        var toThreat = Centre(threat) - centre;
        var bearing = MathF.Atan2(toThreat.Y, toThreat.X);
        line.Sort((a, b) => PostSide(a).CompareTo(PostSide(b)));
        var widest = line.Max(Span);
        var least = Span(charge) / 2f + widest / 2f + GuardClear;
        for (var i = 0; i < line.Count; i++)
        {
            var ship = line[i];
            var guard = Comp<WGShipGuardComponent>(ship);
            var holder = _holders[ship];
            var offset = WGPackGeometry.Interpose(toThreat, guard.Post!.Value.Length(), least, i, line.Count, widest + GuardClear);
            if (offset == Vector2.Zero)
                continue;

            // The station is where the hull's origin goes; its middle is what stands in the line.
            var point = centre + offset - (Centre(ship) - _transform.GetWorldPosition(ship));
            _pilots.SetHoldStation((holder.Pilot, holder.Duty), point, holder.Doctrine.GuardSpeed, threat);
            guard.OffPost = true;
            if (guard.Blocking == threat)
                continue;

            guard.Blocking = threat;
            _numob.Log(holder.Pilot, "ShipGuard", new MapCoordinates(centre + offset, Transform(charge).MapID), ThreatOf(charge, threat));
            Hail(ship, guard, "guard", threat, now);
        }

        // How far round from the line of fire a guard's own post lies, the way bearings grow.
        float PostSide(EntityUid ship)
        {
            var post = Comp<WGShipGuardComponent>(ship).Post!.Value;
            return WGPackGeometry.Between(bearing, MathF.Atan2(post.Y, post.X));
        }
    }

    /// <summary>A hull's length from corner to corner.</summary>
    private float Span(EntityUid grid)
    {
        return TryComp<MapGridComponent>(grid, out var hull) ? hull.LocalAABB.Size.Length() : 0f;
    }

    /// <summary>Has a guard say what it is doing about an attacker, at most once in a while.</summary>
    private void Hail(EntityUid ship, WGShipGuardComponent guard, string key, EntityUid threat, TimeSpan now)
    {
        if (now < guard.NextLine || TerminatingOrDeleted(threat) || !_holders.TryGetValue(ship, out var holder))
            return;

        guard.NextLine = now + GuardQuiet;
        Voice(ship, holder.Pilot, key, threat, Name(guard.Charge), ref guard.LastLine);
    }
}
