namespace Content.Shared._WG.AiSight;

/// <summary>What the machines on an AI's ship tell it. The server knows; the client has what it was sent.</summary>
public abstract partial class SharedWGAiSightSystem : EntitySystem
{
    /// <summary>
    /// Whether a machine reports to its ship's AI, camera or not: it has power, its AI wire is whole and no EMP holds it. Safe
    /// to ask from several threads.
    /// </summary>
    public abstract bool Reports(EntityUid machine);
}
