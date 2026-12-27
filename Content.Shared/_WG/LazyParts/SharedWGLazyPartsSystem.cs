using System.Diagnostics.CodeAnalysis;
using Content.Shared.Containers;
using Robust.Shared.Containers;

namespace Content.Shared._WG.LazyParts;

/// <summary>
/// Knows which machines, doors and computers still hold their parts as data. Only the server leaves parts unmade and
/// makes them; the client can tell what a door's unmade electronics ask for.
/// </summary>
public abstract partial class SharedWGLazyPartsSystem : EntitySystem
{
    /// <summary>The container that holds a door's electronics or a computer's board.</summary>
    public const string BoardContainer = "board";

    /// <summary>
    /// Makes every part an entity still holds as data, so that its containers can be read or emptied. Parts are made
    /// off the map and go straight in, so this can be called while walking a grid's children.
    /// </summary>
    public virtual void Make(EntityUid uid)
    {
    }

    /// <summary>Whether a container is empty only because what belongs in it was never made.</summary>
    public virtual bool Waits(EntityUid uid, string container)
    {
        return TryGetWaitingBoards(uid, container, out _);
    }

    /// <summary>The prototypes of the boards that belong in a container and were never made.</summary>
    public virtual bool TryGetWaitingBoards(EntityUid uid, string container, [NotNullWhen(true)] out List<string>? boards)
    {
        boards = null;
        return container == BoardContainer
               && HasComp<WGUnmadeBoardComponent>(uid)
               && TryComp(uid, out ContainerFillComponent? fill)
               && fill.Containers.TryGetValue(container, out boards);
    }

    /// <summary>Whether a map init leaves this container's fill as data.</summary>
    public virtual bool TryLeaveFill(EntityUid uid, ContainerFillComponent fill, BaseContainer container)
    {
        return false;
    }
}
