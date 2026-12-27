using System.Diagnostics.CodeAnalysis;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Biotype;

/// <summary>The extras a body has now, on one that got any.</summary>
[RegisterComponent]
public sealed partial class WGBiotypeExtrasComponent : Component
{
    [DataField]
    public List<ProtoId<WGBiotypeExtraPrototype>> Extras = new();

    /// <summary>The names of the components they added, to be taken off again.</summary>
    [DataField]
    public List<string> Added = new();
}

/// <summary>Finds what goes with a biotype on a species.</summary>
public static class WGBiotypeExtras
{
    /// <summary>The extras of a species' bodies of a biotype, which can't be Default.</summary>
    public static List<WGBiotypeExtraPrototype> For(WGBiotype biotype, ProtoId<SpeciesPrototype> species, IPrototypeManager prototypes)
    {
        var found = new List<WGBiotypeExtraPrototype>();
        foreach (var extra in prototypes.EnumeratePrototypes<WGBiotypeExtraPrototype>())
        {
            if (extra.Biotype == biotype && (extra.Species.Count == 0 || extra.Species.Contains(species)))
                found.Add(extra);
        }

        return found;
    }

    /// <summary>
    /// A component as a character's body has it: from the mob of its species, else from what its biotype adds.
    /// </summary>
    public static bool TryGet<T>(
        ProtoId<SpeciesPrototype> species,
        WGBiotype biotype,
        IPrototypeManager prototypes,
        IComponentFactory factory,
        [NotNullWhen(true)] out T? component) where T : class, IComponent, new()
    {
        component = null;
        if (!prototypes.TryIndex(species, out var proto))
            return false;

        if (prototypes.TryIndex(proto.Prototype, out var body) && body.TryComp(out component, factory))
            return true;

        foreach (var extra in For(WGBiotypeRules.Resolve(biotype, proto), species, prototypes))
        {
            if (extra.Components.TryGetComponent(factory, out component))
                return true;
        }

        return false;
    }
}
