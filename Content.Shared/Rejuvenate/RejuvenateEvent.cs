namespace Content.Shared.Rejuvenate;

public sealed class RejuvenateEvent : EntityEventArgs
{
    // WOLFGATE(Lattice) START: a heal that isn't an admin's can leave loose body parts, which may be anyone's, alone
    /// <summary>Whether the body deletes loose parts that look like its own.</summary>
    public bool WGCleanupLooseParts = true;
    // WOLFGATE END
}
