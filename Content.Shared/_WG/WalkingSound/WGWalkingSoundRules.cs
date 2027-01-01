using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.WalkingSound;

/// <summary>Validation, storage and lookup of a profile's walking sound.</summary>
public static class WGWalkingSoundRules
{
    /// <summary>The walking sound every profile starts with: the floor's and species' own.</summary>
    public static readonly ProtoId<WGWalkingSoundPrototype> Default = "WGWalkingSoundDefault";

    /// <summary>The walking sound if it exists, otherwise <see cref="Default"/>.</summary>
    public static ProtoId<WGWalkingSoundPrototype> Validate(ProtoId<WGWalkingSoundPrototype> sound, IPrototypeManager proto)
    {
        return proto.HasIndex(sound) ? sound : Default;
    }

    /// <summary>The walking sound read back from the database; an empty value is the default.</summary>
    public static ProtoId<WGWalkingSoundPrototype> FromStored(string? stored)
    {
        return string.IsNullOrEmpty(stored) ? Default : new ProtoId<WGWalkingSoundPrototype>(stored);
    }

    /// <summary>Every walking sound in dropdown order.</summary>
    public static List<WGWalkingSoundPrototype> Ordered(IPrototypeManager proto)
    {
        return proto.EnumeratePrototypes<WGWalkingSoundPrototype>()
            .OrderBy(p => p.Order)
            .ThenBy(p => p.ID)
            .ToList();
    }
}
