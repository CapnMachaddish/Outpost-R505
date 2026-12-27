namespace Content.Client._WG.Ghost;

// What the ghost menu forgets once its player hid somebody.
public sealed partial class GhostOrbitSystem
{
    /// <summary>
    /// Drops what the player hid from their ghost: the Now Watching bar, and an event held open. A list that is already here is
    /// asked for again, since only the server knows what else is about them.
    /// </summary>
    public void LetGo(IReadOnlySet<NetEntity> hidden)
    {
        if (Model.Held is { } held && hidden.Contains(held.Entity))
            Model.Hold(null);

        if (hidden.Contains(Watched))
        {
            _left = Watching ? Watched : NetEntity.Invalid;
            Watched = NetEntity.Invalid;
            Watching = false;
            WatchedTarget = null;
            WatchedHull = null;
        }

        _pendingStep = 0;
        if (_listedAt != null)
            RequestTargets(Model.NpcsListed);
        Changed?.Invoke();
    }
}
