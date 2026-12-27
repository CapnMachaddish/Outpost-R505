namespace Content.Server._WG.Numob;

/// <summary>
/// The hostility systems have claimed for a mob through <see cref="MobAggroSystem"/>: for each target, who claimed
/// it and until when. Added with the first claim and removed once none is left.
/// </summary>
[RegisterComponent, Access(typeof(MobAggroSystem))]
public sealed partial class MobAggroComponent : Component
{
    [ViewVariables]
    public Dictionary<EntityUid, MobAggroTarget> Targets = new();
}

/// <summary>The claims on one target of a mob's hostility.</summary>
public sealed class MobAggroTarget
{
    /// <summary>
    /// The target was hostile before the first claim, from a source the ledger doesn't track, so the ledger leaves
    /// that hostility in place when the last claim goes.
    /// </summary>
    [ViewVariables]
    public bool Held;

    /// <summary>Each owner's claim and when it runs out; zero lasts until released.</summary>
    [ViewVariables]
    public readonly Dictionary<string, TimeSpan> Claims = new();
}
