using Content.Shared.Examine;
using Content.Shared.Silicons.StationAi;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Keeps the eye an AI looks through out of its own right-click menu. It has the AI's name, so over the core it stood there as a
/// second core without the core's entries. A hologram on a holopad stays, and so does an eye for anybody else who sees it.
/// </summary>
public sealed partial class WGAiOwnEyeSystem : EntitySystem
{
    [Dependency] private SharedStationAiSystem _stationAi = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAiEyeComponent, ExamineAttemptEvent>(OnExamineAttempt);
    }

    private void OnExamineAttempt(Entity<WGAiEyeComponent> ent, ref ExamineAttemptEvent args)
    {
        if (_stationAi.WGTryGetCore(args.Examiner, out var core) && core.Comp is { Remote: true } && core.Comp.RemoteEntity == ent.Owner)
            args.Cancel();
    }
}
