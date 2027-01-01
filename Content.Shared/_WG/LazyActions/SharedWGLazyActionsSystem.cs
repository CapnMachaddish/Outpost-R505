namespace Content.Shared._WG.LazyActions;

/// <summary>Says which action entities can be left unmade until a player could use them. Only the server leaves any.</summary>
public abstract partial class SharedWGLazyActionsSystem : EntitySystem
{
    /// <summary>Whether an item's action waits until somebody wears or holds the item.</summary>
    public virtual bool ItemsWait => false;

    /// <summary>Whether a body's own actions wait, because no player is in it.</summary>
    public virtual bool Waits(EntityUid body)
    {
        return false;
    }

    /// <summary>
    /// Whether a map init leaves a body without its action. The body can still hold actions, as it could with it.
    /// </summary>
    public virtual bool TryLeave(EntityUid body)
    {
        return false;
    }
}
