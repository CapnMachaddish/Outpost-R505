using Robust.Shared.Player;

namespace Content.Server._WG.MentorHelp;

/// <summary>What the History tab asks of the live system.</summary>
public sealed partial class WGMentorHelpSystem
{
    /// <summary>
    /// Whether a player may read spoiler-safe questions now, by the queue's rule: staff, or out of the round with no
    /// live body to go back to.
    /// </summary>
    public bool MaySeeSecrets(ICommonSession session)
    {
        return IsStaff(session) || !InRound(session) && !HasLiveBody(session);
    }
}
