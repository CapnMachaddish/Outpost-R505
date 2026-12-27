using System.Linq;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.InnateOrgans;

// What an organ gives the body it works in. The body notes which organ gave what, so one organ's loss takes away
// neither what its species has by itself nor what another organ still gives.
public sealed partial class InnateOrganSystem
{
    private void InitializeGrants()
    {
        SubscribeLocalEvent<WGInnateOrganComponent, OrganAddedToBodyEvent>(OnAdded);
        SubscribeLocalEvent<WGInnateOrganComponent, OrganRemovedFromBodyEvent>(OnRemoved);
        SubscribeLocalEvent<WGInnateOrganComponent, OrganEnableChangedEvent>(OnEnableChanged);
        SubscribeLocalEvent<WGInnateOrganComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnAdded(Entity<WGInnateOrganComponent> ent, ref OrganAddedToBodyEvent args)
    {
        NoteLost(args.Body, ent, false);
        SetWorking(ent, TryComp<OrganComponent>(ent, out var organ) && organ.Enabled ? args.Body : null);
    }

    /// <summary>Raised for one that comes off with its limb too, when no other event says it stopped working.</summary>
    private void OnRemoved(Entity<WGInnateOrganComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        NoteLost(args.OldBody, ent, true);
        SetWorking(ent, null);
    }

    private void OnEnableChanged(Entity<WGInnateOrganComponent> ent, ref OrganEnableChangedEvent args)
    {
        if (!TryComp<OrganComponent>(ent, out var organ))
            return;

        SetWorking(ent, args.Enabled && organ.CanEnable ? organ.Body : null);
    }

    /// <summary>A rebuilt body deletes its organs without a word to them.</summary>
    private void OnShutdown(Entity<WGInnateOrganComponent> ent, ref ComponentShutdown args)
    {
        SetWorking(ent, null);
    }

    /// <summary>Notes a picked organ that left its owner's body, or came back.</summary>
    private void NoteLost(EntityUid body, EntityUid organ, bool lost)
    {
        if (!TryComp<WGInnateOrgansComponent>(body, out var organs))
            return;

        foreach (var (slot, built) in organs.Organs)
        {
            if (built != organ)
                continue;

            if (lost)
                organs.Lost.Add(slot);
            else
                organs.Lost.Remove(slot);
        }
    }

    /// <summary>Has an organ work in a body, or in none. Safe to call again.</summary>
    private void SetWorking(Entity<WGInnateOrganComponent> ent, EntityUid? body)
    {
        if (ent.Comp.WorksIn == body)
            return;

        if (ent.Comp.WorksIn is { } old)
        {
            ent.Comp.WorksIn = null;
            if (!TerminatingOrDeleted(old))
            {
                Revoke(old, ent);
                var stopped = new InnateOrganWorkingEvent(old, false);
                RaiseLocalEvent(ent, ref stopped);
            }
        }

        if (body is not { } now || TerminatingOrDeleted(now))
            return;

        ent.Comp.WorksIn = now;
        Grant(now, ent);
        var started = new InnateOrganWorkingEvent(now, true);
        RaiseLocalEvent(ent, ref started);
        UpdateWings(now);
    }

    private void Grant(EntityUid body, Entity<WGInnateOrganComponent> organ)
    {
        if (organ.Comp.Grants.Count == 0)
            return;

        var grants = EnsureComp<WGOrganGrantsComponent>(body);
        foreach (var (name, entry) in organ.Comp.Grants)
        {
            if (grants.Sources.TryGetValue(name, out var sources))
            {
                sources.Add(organ);
                continue;
            }

            // The body's own, from its species or anything else, which no organ takes away.
            if (HasComp(body, entry.Component.GetType()))
            {
                // But for a damage buff, which takes this one's modifiers in beside its own.
                if (_buffs.Merge(body, entry.Component))
                    grants.Sources[name] = new HashSet<EntityUid> { organ };

                continue;
            }

            grants.Sources[name] = new HashSet<EntityUid> { organ };
            EntityManager.AddComponents(body, new ComponentRegistry { [name] = entry }, removeExisting: false);
        }
    }

    private void Revoke(EntityUid body, Entity<WGInnateOrganComponent> organ)
    {
        if (!TryComp<WGOrganGrantsComponent>(body, out var grants))
            return;

        foreach (var (name, entry) in organ.Comp.Grants.Reverse())
        {
            if (!grants.Sources.TryGetValue(name, out var sources) || !sources.Remove(organ) || sources.Count > 0)
                continue;

            grants.Sources.Remove(name);
            if (!_buffs.Unmerge(body, entry.Component))
                RemComp(body, entry.Component.GetType());
        }
    }
}
