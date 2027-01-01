using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.LimbTargeting;
using Content.Shared.Body.Part;
using Content.Shared.Damage;

namespace Content.Shared.Body.Systems;

// The status dolls have one picture per zone: where several limbs share one it shows the worst of those attached.
public partial class SharedBodySystem
{
    /// <summary>Whether hits on a body land on its limbs. Having a target to aim at isn't enough: a cyborg only aims.</summary>
    public bool TakesLimbHits(EntityUid body)
    {
        return _queryTargeting.TryComp(body, out var targeting) && targeting.TakesLimbHits;
    }

    /// <summary>Replaces the status of every zone that holds limbs of a custom body with the worst of them.</summary>
    public void WgShareZones(EntityUid body, Dictionary<TargetBodyPart, TargetIntegrity> status, EntityUid? lost = null)
    {
        var worst = new Dictionary<TargetBodyPart, TargetIntegrity>();
        var custom = false;
        var places = CompOrNull<WGLimbPlacesComponent>(body)?.Places;
        foreach (var (id, part) in GetBodyChildren(body))
        {
            if (id == lost || !TryComp<DamageableComponent>(id, out var damageable))
                continue;

            var limb = CompOrNull<WGLimbComponent>(id);
            custom |= limb != null;
            var integrity = GetIntegrityThreshold(part, damageable.TotalDamage.Float(), false);
            if ((GetTargetBodyPart(part) ?? WGLimbTargeting.ExtraZone(part.PartType)) is { } zone)
                Add(zone, integrity);

            // A zone the body has no limb for shows what does that limb's work.
            if (limb != null && places?.Find(place => place.Order == limb.Order) is { Zones: var zones })
            {
                foreach (var other in SharedTargetingSystem.GetValidParts())
                {
                    if ((zones & other) != 0)
                        Add(other, integrity);
                }
            }

            if (part.PartType == BodyPartType.Torso)
                Add(TargetBodyPart.Groin, integrity);
        }

        if (!custom)
            return;

        foreach (var place in places ?? new List<WGLimbPlace>())
        {
            foreach (var zone in SharedTargetingSystem.GetValidParts())
            {
                if ((place.Zones & zone) != 0 && !worst.ContainsKey(zone))
                    status[zone] = TargetIntegrity.Severed;
            }
        }

        foreach (var (zone, integrity) in worst)
        {
            status[zone] = integrity;
        }

        return;

        void Add(TargetBodyPart zone, TargetIntegrity integrity)
        {
            if (!worst.TryGetValue(zone, out var other) || integrity > other)
                worst[zone] = integrity;
        }
    }

    /// <summary>After a custom body's limb changed: shows the zones as their limbs are, unless the body is dead.</summary>
    private void WgShowZones(Entity<BodyPartComponent> part, TargetingComponent targeting, bool lost)
    {
        if (part.Comp.Body is not { } body
            || !HasComp<WGLimbComponent>(part)
            || targeting.BodyStatus.GetValueOrDefault(TargetBodyPart.Torso) == TargetIntegrity.Dead)
            return;

        WgShareZones(body, targeting.BodyStatus, lost ? part.Owner : null);
        Dirty(body, targeting);
    }
}
