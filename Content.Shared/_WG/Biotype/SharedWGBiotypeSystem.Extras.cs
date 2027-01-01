using System.Linq;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Biotype;

public abstract partial class SharedWGBiotypeSystem
{
    /// <summary>Gives a body what goes with its biotype on its species, in place of what went with the last.</summary>
    /// <param name="doll">Only what shows on it.</param>
    protected void SetExtras(EntityUid mob, WGBiotype biotype, ProtoId<SpeciesPrototype> species, bool doll = false)
    {
        var wanted = WGBiotypeExtras.For(biotype, species, Proto).Where(extra => extra.Doll || !doll).ToList();
        if (TryComp(mob, out WGBiotypeExtrasComponent? had)
            && had.Extras.Select(extra => extra.Id).ToHashSet().SetEquals(wanted.Select(extra => extra.ID)))
            return;

        TakeExtras(mob);
        var added = new List<string>();
        foreach (var extra in wanted)
        {
            foreach (var name in extra.Components.Keys)
            {
                if (!HasComp(mob, Factory.GetRegistration(name).Type))
                    added.Add(name);
            }

            EntityManager.AddComponents(mob, extra.Components, removeExisting: false);
        }

        // A body that has it all by itself isn't marked.
        if (added.Count == 0)
            return;

        var extras = EnsureComp<WGBiotypeExtrasComponent>(mob);
        extras.Added = added;
        foreach (var extra in wanted)
        {
            extras.Extras.Add(extra.ID);
        }
    }

    /// <summary>Takes off what the last biotype added.</summary>
    protected void TakeExtras(EntityUid mob)
    {
        if (!TryComp(mob, out WGBiotypeExtrasComponent? extras))
            return;

        foreach (var name in extras.Added)
        {
            if (Factory.TryGetRegistration(name, out var registration))
                RemComp(mob, registration.Type);
        }

        RemComp(mob, extras);
    }
}
