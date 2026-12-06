using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.AdminObserver;

/// <summary>Which manifested avatars have a rest pose. The server sets it and each client draws it.</summary>
public abstract partial class SharedWGAvatarRestSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The rest pose of a manifested observer's avatar, if its prototype has one.</summary>
    public bool TryGetRest(WGManifestedComponent manifested, [NotNullWhen(true)] out WGAvatarRestComponent? rest)
    {
        rest = null;
        return manifested.Kind is WGAvatarKind.Object or WGAvatarKind.Mob
               && _prototypes.TryIndex(manifested.Prototype, out var prototype)
               && prototype.TryComp(out rest, _factory);
    }
}
