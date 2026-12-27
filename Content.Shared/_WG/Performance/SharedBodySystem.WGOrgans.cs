using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;

namespace Content.Shared.Body.Systems;

public partial class SharedBodySystem
{
    /// <summary>A kept organ list is walked again after this long, for a change that raised no container event.</summary>
    private static readonly TimeSpan WGOrgansKept = TimeSpan.FromSeconds(10);

    /// <summary>
    /// What <see cref="GetBodyOrgans"/> gives, kept until a part or organ goes in or out. For upkeep that asks on every
    /// turn; a handler of a container event may run before the list is dropped, so it should walk the body instead.
    /// Don't change the list.
    /// </summary>
    public List<Entity<OrganComponent>> WGKeptOrgans(Entity<BodyComponent> body)
    {
        var now = _timing.CurTime;
        if (body.Comp.WGOrgans is { } kept && now < body.Comp.WGOrgansUntil)
            return kept;

        // A new list each time, as the last one may still be being read.
        var organs = new List<Entity<OrganComponent>>();
        foreach (var (organ, comp) in GetBodyOrgans(body.Owner, body.Comp))
        {
            organs.Add((organ, comp));
        }

        body.Comp.WGOrgans = organs;
        body.Comp.WGOrgansUntil = now + WGOrgansKept;
        return organs;
    }

    /// <summary>Drops the kept organ list of the body that <paramref name="holder"/>, a body or a part, belongs to.</summary>
    private void WGDropKeptOrgans(EntityUid holder)
    {
        while (!TryComp(holder, out BodyComponent? _))
        {
            if (!HasComp<BodyPartComponent>(holder) || !TryComp(holder, out TransformComponent? xform))
                return;

            holder = xform.ParentUid;
        }

        Comp<BodyComponent>(holder).WGOrgans = null;
    }
}
