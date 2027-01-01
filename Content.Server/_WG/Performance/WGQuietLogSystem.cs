using Robust.Shared.Log;

namespace Content.Server._WG.Performance;

/// <summary>
/// Keeps the engine's map sawmill to warnings. It logs an info line for every grid that changes map or is removed, which
/// in a busy round is about half of the log, and each line can make the game wait for the console. The
/// <c>loglevel system.map Info</c> command brings the lines back.
/// </summary>
public sealed partial class WGQuietLogSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;

    public override void Initialize()
    {
        base.Initialize();
        _maps.Log.Level = LogLevel.Warning;
    }
}
