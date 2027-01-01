namespace Content.Shared._WG.EngineCompat;

/// <summary>
/// Since engine v292 a grid split or merge moves each anchored entity with an unanchor and an anchor. Handlers whose
/// unanchor drops state (guns, docks, armed devices, running machines, contents) ask this and skip the move.
/// </summary>
/// <remarks>
/// Lupine's <c>GridFixtureSystem.IsReanchoring</c> lives in <c>Robust.Server</c>, which the stock client lacks, so
/// shared code reaches it through the server override. Splits only run on the server; the client always says no.
/// Once the stock engine has <c>AnchorStateChangedEvent.Reanchoring</c> (upstream #7226, after v297), use that.
/// </remarks>
public abstract class SharedWGReanchorSystem : EntitySystem
{
    /// <summary>True while a grid split or merge moves this entity to the other grid.</summary>
    public virtual bool IsReanchoring(EntityUid uid) => false;
}
