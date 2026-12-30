namespace Content.Shared.Rejuvenate;

public sealed class RejuvenateEvent : EntityEventArgs
{
    // WOLFGATE(Lattice) START: a heal that isn't an admin's can leave loose body parts, which may be anyone's, alone
    /// <summary>Whether the body deletes loose parts that look like its own.</summary>
    public bool WGCleanupLooseParts = true;
    // WOLFGATE END

    // WOLFGATE(Wolfmed) START: only a heal by staff empties the stomach, drops what is stuck in the body and closes surgeries
    /// <summary>Whether staff heal the body, rather than something in the game.</summary>
    public bool WGStaff;
    // WOLFGATE END
}
