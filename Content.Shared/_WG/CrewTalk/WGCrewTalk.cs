using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.CrewTalk;

/// <summary>Why a message wasn't delivered.</summary>
[Serializable, NetSerializable]
public enum WGCrewTalkRefusal : byte
{
    None,
    /// <summary>Too long, empty, or not plain text on one line.</summary>
    Text,
    /// <summary>Another message too soon.</summary>
    TooFast,
    /// <summary>The crew is gone, or its host isn't here or can't talk.</summary>
    NoHost,
    /// <summary>The player asking can't join a crew right now, or this one takes no questions.</summary>
    CantAsk,
    /// <summary>The player a host answers left, joined a crew or can't join one any more.</summary>
    GuestGone,
    /// <summary>The host hasn't answered the last few messages.</summary>
    Unanswered,
    /// <summary>The player is waiting on answers from too many crews.</summary>
    TooManyCrews,
    /// <summary>The host stopped the exchange.</summary>
    Stopped,
    /// <summary>The exchange has reached its length.</summary>
    Full,
}

/// <summary>The state and limits of one exchange between a crew's host and a player who may join.</summary>
public sealed class WGCrewTalk
{
    /// <summary>Messages a player can send before the host answers.</summary>
    public const int MaximumUnanswered = 3;

    /// <summary>Lines one exchange can hold, both sides together.</summary>
    public const int MaximumLines = 40;

    /// <summary>Crews a player can be waiting on an answer from at once.</summary>
    public const int MaximumWaiting = 3;

    /// <summary>The least time between two messages from one player.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(1.5);

    public int Unanswered { get; private set; }
    public int Lines { get; private set; }
    public bool Stopped { get; private set; }

    private NetUserId? _host;

    /// <summary>Starts the exchange afresh if the crew has another host, who saw none of it. A stopped one stays stopped.</summary>
    public void SetHost(NetUserId host)
    {
        if (_host == host)
            return;

        _host = host;
        Unanswered = 0;
        Lines = 0;
    }

    /// <summary>Whether the player asking waits on this host: one who has their questions, in an exchange with room for an answer.</summary>
    public bool WaitsOn(NetUserId host) => Unanswered > 0 && Lines < MaximumLines && _host == host;

    /// <summary>Counts a message from the player asking, or says why it can't be sent.</summary>
    /// <param name="waiting">How many crews the player waits on an answer from.</param>
    public WGCrewTalkRefusal Ask(int waiting = 0)
    {
        if (Stopped)
            return WGCrewTalkRefusal.Stopped;
        if (Lines >= MaximumLines)
            return WGCrewTalkRefusal.Full;
        if (Unanswered >= MaximumUnanswered)
            return WGCrewTalkRefusal.Unanswered;
        if (Unanswered == 0 && waiting >= MaximumWaiting)
            return WGCrewTalkRefusal.TooManyCrews;

        Unanswered++;
        Lines++;
        return WGCrewTalkRefusal.None;
    }

    /// <summary>Counts an answer from the host, or says why it can't be sent.</summary>
    public WGCrewTalkRefusal Answer()
    {
        if (Stopped)
            return WGCrewTalkRefusal.Stopped;
        if (Lines >= MaximumLines)
            return WGCrewTalkRefusal.Full;

        Unanswered = 0;
        Lines++;
        return WGCrewTalkRefusal.None;
    }

    /// <summary>Ends the exchange for the rest of the crew's life.</summary>
    public void Stop()
    {
        Stopped = true;
        Unanswered = 0;
    }
}
