namespace Content.Client.Players.PlayTimeTracking;

public sealed partial class JobRequirementsManager
{
    /// <summary>Refreshes job UI when per-character faction locks arrive or change.</summary>
    public void NotifyFactionLockUpdated() => Updated?.Invoke();
}
