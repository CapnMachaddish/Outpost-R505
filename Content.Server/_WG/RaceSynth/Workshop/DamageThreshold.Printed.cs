using Content.Server.Destructible.Thresholds.Behaviors;

namespace Content.Server.Destructible.Thresholds;

public sealed partial class DamageThreshold
{
    /// <summary>Takes out whatever this threshold would spawn. The thing still breaks.</summary>
    public void WgLeaveNothing()
    {
        _behaviors.RemoveAll(behavior => behavior is SpawnEntitiesBehavior);
    }
}
