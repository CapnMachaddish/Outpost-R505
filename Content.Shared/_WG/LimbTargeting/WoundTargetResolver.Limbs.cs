using System.Linq;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.LimbTargeting;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Random;

namespace Content.Shared._WG.Wolfmed.Targeting;

// Zones that hold several limbs: which one a hit lands on, and which one a treatment is given to.
public sealed partial class WoundTargetResolver
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>The part damage dealt now lands on, for callers that know it, such as surgery; set around the call.</summary>
    public EntityUid? Exact;

    /// <summary>The attached limbs in a zone, in the order they are numbered. The groin's are the tails and segments, then the torso.</summary>
    public List<EntityUid> GetLimbs(EntityUid body, TargetBodyPart zone)
    {
        var limbs = new List<(EntityUid Id, int Order)>();
        EntityUid? last = null;
        var (type, symmetry) = _body.ConvertTargetBodyPart(zone);
        var places = CompOrNull<WGLimbPlacesComponent>(body)?.Places;
        foreach (var (id, part) in _body.GetBodyChildren(body))
        {
            var order = CompOrNull<WGLimbComponent>(id)?.Order;
            if (zone == TargetBodyPart.Groin && part.PartType == BodyPartType.Torso)
            {
                last = id;
                continue;
            }

            var inZone = WGLimbTargeting.ExtraZone(part.PartType) is { } extra
                ? extra == zone
                : part.PartType == type && zone != TargetBodyPart.Groin
                  && (type is BodyPartType.Torso or BodyPartType.Head || part.Symmetry == symmetry);

            if (inZone || order != null && places != null && places.Exists(place => place.Order == order && (place.Zones & zone) != 0))
                limbs.Add((id, order ?? int.MaxValue));
        }

        // OrderBy keeps the body's own order between equals.
        var sorted = limbs.OrderBy(limb => limb.Order).Select(limb => limb.Id).ToList();
        if (last is { } torso)
            sorted.Add(torso);

        return sorted;
    }

    /// <summary>The limbs a custom body was made with in a zone, in the order they are numbered. Empty for any other body.</summary>
    private List<WGLimbPlace> Places(EntityUid body, TargetBodyPart zone)
    {
        return CompOrNull<WGLimbPlacesComponent>(body)?.Places.Where(place => (place.Zones & zone) != 0).ToList() ?? new List<WGLimbPlace>();
    }

    /// <summary>The share of the torso's hits that a head hidden in it takes: what a head weighs in a hit with no aim.</summary>
    public const float HiddenHeadShare = 0.2f;

    /// <summary>Whether a part is the head of a body that draws none, which is in its torso.</summary>
    public bool IsHidden(EntityUid body, EntityUid part)
    {
        return HidesHead(body) && CompOrNull<BodyPartComponent>(part)?.PartType == BodyPartType.Head;
    }

    private bool HidesHead(EntityUid body)
    {
        return CompOrNull<WGLimbPlacesComponent>(body)?.HidesHead == true;
    }

    /// <summary>The zone what is aimed at one hits.</summary>
    private TargetBodyPart HitZone(EntityUid body, TargetBodyPart zone)
    {
        return zone == TargetBodyPart.Head && HidesHead(body) ? TargetBodyPart.Torso : zone;
    }

    /// <summary>Whether a hit on a body's torso lands on the head hidden in it.</summary>
    private bool TryHitHiddenHead(EntityUid body, TargetBodyPart zone, out EntityUid head)
    {
        head = default;
        return zone == TargetBodyPart.Torso
               && HidesHead(body)
               && _random.Prob(HiddenHeadShare)
               && TryFind(body, BodyPartType.Head, BodyPartSymmetry.None, out head);
    }

    private EntityUid? LimbAt(EntityUid body, int order)
    {
        foreach (var (id, _) in _body.GetBodyChildren(body))
        {
            if (CompOrNull<WGLimbComponent>(id)?.Order == order)
                return id;
        }

        return null;
    }

    /// <summary>
    /// Every limb a custom body was made with: its zone, its name, numbered where the zone has others of that name, and
    /// the limb itself unless it is off. Null for any other body.
    /// </summary>
    public List<(TargetBodyPart Zone, string Name, EntityUid? Limb)>? NamedLimbs(EntityUid body)
    {
        if (!TryComp(body, out WGLimbPlacesComponent? comp))
            return null;

        var named = new List<(TargetBodyPart, string, EntityUid?)>();
        foreach (var place in comp.Places)
        {
            var name = place.Name;
            if (comp.Places.Count(other => other.Zone == place.Zone && other.Name == name) > 1)
            {
                var number = comp.Places.FindAll(other => other.Zone == place.Zone).IndexOf(place) + 1;
                name = Loc.GetString("wg-limb-targeting-limb", ("part", name), ("limb", number));
            }

            named.Add((place.Zone, name, LimbAt(body, place.Order)));
        }

        return named;
    }

    /// <summary>The number a limb is aimed at by in a zone, or 0 where the zone holds no other.</summary>
    public int NumberOf(EntityUid body, EntityUid part, TargetBodyPart zone)
    {
        var limbs = GetLimbs(body, zone);
        var places = Places(body, zone);
        if (places.Count == 0)
            return limbs.Count > 1 ? limbs.IndexOf(part) + 1 : 0;

        // The torso is the last of the groin's.
        var number = places.FindIndex(place => place.Order == CompOrNull<WGLimbComponent>(part)?.Order) + 1;
        if (number == 0)
            number = places.Count + 1;

        return places.Count > 1 || limbs.Count > 1 ? number : 0;
    }

    /// <summary>
    /// The limb of a zone with that number, or what it hung from if it is off, so that fire on it doesn't move on to
    /// the next. False if the body was made with fewer.
    /// </summary>
    private bool TryNumbered(EntityUid body, TargetBodyPart zone, byte limb, out EntityUid part, out string? lost)
    {
        part = default;
        lost = null;
        var places = Places(body, zone);
        if (limb == 0 || limb > places.Count)
            return false;

        var place = places[limb - 1];
        if (LimbAt(body, place.Order) is { } attached)
        {
            part = attached;
            return true;
        }

        lost = place.Name;
        var all = Comp<WGLimbPlacesComponent>(body).Places;
        for (var steps = 0; steps <= all.Count; steps++)
        {
            if (LimbAt(body, place.On) is { } carrier)
            {
                part = carrier;
                return true;
            }

            var on = place.On;
            var next = all.FindIndex(other => other.Order == on);
            if (next < 0)
                break;

            place = all[next];
        }

        return TryFind(body, BodyPartType.Torso, BodyPartSymmetry.None, out part);
    }

    /// <summary>
    /// What aiming at a zone of a body can hit, before any miss: the limbs, and the name of the one aimed at by number
    /// if it is off, when they are what it hung from.
    /// </summary>
    public List<EntityUid> Aimed(EntityUid body, TargetBodyPart zone, byte limb, out string? lost)
    {
        zone = HitZone(body, zone);
        var (type, symmetry) = _body.ConvertTargetBodyPart(zone);
        var found = AimedIn(body, zone, limb, out lost);
        if (found.Count == 0 && type is BodyPartType.Hand or BodyPartType.Foot
            && _body.GetTargetBodyPart(type == BodyPartType.Hand ? BodyPartType.Arm : BodyPartType.Leg, symmetry) is { } next)
        {
            found = AimedIn(body, next, limb, out lost);
        }

        if (found.Count == 0 && TryFind(body, BodyPartType.Torso, BodyPartSymmetry.None, out var torso))
            found.Add(torso);

        return found;
    }

    private List<EntityUid> AimedIn(EntityUid body, TargetBodyPart zone, byte limb, out string? lost)
    {
        if (TryNumbered(body, zone, limb, out var numbered, out lost))
            return new List<EntityUid> { numbered };

        var limbs = GetLimbs(body, zone);
        return limb > 0 && limbs.Count > 1
            ? new List<EntityUid> { limbs[Math.Clamp((int) limb, 1, limbs.Count) - 1] }
            : limbs;
    }

    /// <summary>The zone a part is hit in, with a tail or segment in the groin; null for a part no zone holds.</summary>
    public TargetBodyPart? GetZone(BodyPartComponent part)
    {
        return _body.GetTargetBodyPart(part) ?? WGLimbTargeting.ExtraZone(part.PartType);
    }

    /// <summary>The limb an attacker aims at in a zone, if that is the zone they aim at.</summary>
    public byte LimbFor(EntityUid? attacker, TargetBodyPart zone)
    {
        return TryComp(attacker, out TargetingComponent? targeting) && targeting.Target == zone ? targeting.Limb : (byte) 0;
    }

    /// <summary>
    /// The limb a hit on a zone lands on: the one aimed at, or what it hung from when it is off, or the last when the
    /// body never had as many, or any by size.
    /// </summary>
    private bool TryPick(EntityUid body, TargetBodyPart zone, byte limb, out EntityUid part)
    {
        zone = HitZone(body, zone);
        if (TryHitHiddenHead(body, zone, out part) || TryNumbered(body, zone, limb, out part, out _))
            return true;

        part = default;
        var limbs = GetLimbs(body, zone);
        if (limbs.Count == 0)
            return false;

        if (limb > 0 || limbs.Count == 1)
        {
            part = limbs[Math.Clamp((int) limb, 1, limbs.Count) - 1];
            return true;
        }

        // A limb drawn tiny is still hit, and one drawn huge doesn't take every hit.
        var sizes = limbs.Select(Size).ToList();
        var mean = sizes.Average();
        sizes = sizes.Select(size => Math.Clamp(size, mean * 0.5f, mean * 1.5f)).ToList();
        var roll = _random.NextFloat() * sizes.Sum();
        for (var i = 0; i < limbs.Count; i++)
        {
            part = limbs[i];
            roll -= sizes[i];
            if (roll < 0f)
                break;
        }

        return true;
    }

    /// <summary>The same for the zone that holds a type of limb, where a hand or foot is missing.</summary>
    private bool TryPickOf(EntityUid body, BodyPartType type, BodyPartSymmetry symmetry, byte limb, out EntityUid part)
    {
        part = default;
        return _body.GetTargetBodyPart(type, symmetry) is { } zone && TryPick(body, zone, limb, out part);
    }

    private float Size(EntityUid part)
    {
        return CompOrNull<WGLimbComponent>(part)?.Size ?? 1f;
    }

    /// <summary>
    /// The limb a treatment is for: the one the user aims at, or of a zone's limbs the worst hurt it can treat. When
    /// it can treat none of them it is the zone's own, so the refusal says why.
    /// </summary>
    public bool TryResolveTreatment(EntityUid body, EntityUid user, Func<EntityUid, bool>? canTreat, out EntityUid part)
    {
        part = default;
        if (!TryComp(user, out TargetingComponent? targeting) || !SharedTargetingSystem.IsSelectable(targeting.Target))
            return false;

        // One that is off is treated where it was, at the stump.
        if (TryNumbered(body, targeting.Target, targeting.Limb, out part, out _))
            return true;

        var limbs = GetLimbs(body, targeting.Target);
        if (limbs.Count == 1)
        {
            part = limbs[0];
            return true;
        }

        if (limbs.Count > 1)
        {
            if (targeting.Limb > 0)
                return TryPick(body, targeting.Target, targeting.Limb, out part);

            EntityUid? worst = null;
            var most = FixedPoint2.Zero;
            foreach (var limb in limbs)
            {
                var damage = CompOrNull<DamageableComponent>(limb)?.TotalDamage ?? FixedPoint2.Zero;
                if (worst != null && damage <= most || canTreat != null && !canTreat(limb))
                    continue;

                worst = limb;
                most = damage;
            }

            if (worst is { } found)
            {
                part = found;
                return true;
            }
        }

        if (TryResolveExact(body, targeting.Target, out part))
            return true;

        if (limbs.Count == 0)
            return false;

        part = limbs[0];
        return true;
    }
}
