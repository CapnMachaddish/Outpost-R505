namespace Content.Shared._WG.BodyRig;

/// <summary>The most animation a body may have, whatever the server's settings.</summary>
/// <param name="Frames">Frames of one animation.</param>
/// <param name="Poses">Poses. Each has an action (poses.yml).</param>
/// <param name="Loops">Loops. Each may have an action (poses.yml).</param>
/// <param name="TotalFrames">Frames of the walks, the talk and the poses together.</param>
/// <param name="LoopFrames">Frames of the loops together. They are all baked as soon as the body is seen.</param>
/// <param name="Redrawn">Sheets drawn anew for frames, over all animations.</param>
/// <param name="LoopSheets">
/// Sheets the body's runs of parts take, over all the steps of its loops. They are all baked as soon as the body is seen
/// too, and parts of different depths and orders can make many runs of a few loops.
/// </param>
public readonly record struct BodyRigCaps(int Frames, int Poses, int Loops, int TotalFrames, int LoopFrames, int Redrawn, int LoopSheets)
{
    /// <summary>What every account may have.</summary>
    public static readonly BodyRigCaps Ordinary = new(
        BodyRigRules.MaxFramesCap,
        BodyRigRules.MaxPosesCap,
        BodyRigRules.MaxLoopsCap,
        BodyRigRules.MaxTotalFrames,
        BodyRigRules.MaxLoopFrames,
        BodyRigRules.MaxRedrawn,
        BodyRigRules.MaxLoopSheets);

    /// <summary>What the accounts of <see cref="BodyRigCVars.RaisedAccounts"/> may have, and so the most that is ever read.</summary>
    public static readonly BodyRigCaps Raised = new(16, BodyRigRules.MaxPosesCap, 16, 192, 96, 512, 192);

    /// <summary>The most an encoded body may take up, in KiB, by default and for those accounts.</summary>
    public const int OrdinaryKib = 1024;

    public const int RaisedKib = 4096;

    /// <summary>The most frames the loops may have together, or the walks, the talk and the poses.</summary>
    public int Total(bool loops)
    {
        return loops ? LoopFrames : TotalFrames;
    }

    /// <summary>Whether a body has more animation than this.</summary>
    public bool IsExceededBy(BodyRigData rig)
    {
        var frames = Frames;
        return rig.Animations.Exists(animation => animation.Frames.Count > frames)
               || rig.Count(BodyRigTrigger.Pose) > Poses
               || rig.Count(BodyRigTrigger.Loop) > Loops
               || BodyRigRules.CountFrames(rig, false) > TotalFrames
               || BodyRigRules.CountFrames(rig, true) > LoopFrames
               || BodyRigRules.CountRedrawn(rig) > Redrawn
               || BodyRigLoops.CountSheets(rig) > LoopSheets;
    }
}
