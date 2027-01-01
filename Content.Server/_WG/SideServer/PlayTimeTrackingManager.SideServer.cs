using System.Threading.Tasks;

namespace Content.Server.Players.PlayTimeTracking;

public sealed partial class PlayTimeTrackingManager
{
    /// <summary>The play times being saved now. An account is let go after them, or the other server would load older ones.</summary>
    public Task WGPendingSaves() => Task.WhenAll(_pendingSaveTasks.ToArray());
}
