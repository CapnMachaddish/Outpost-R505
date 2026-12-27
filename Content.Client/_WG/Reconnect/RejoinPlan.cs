namespace Content.Client._WG.Reconnect;

public enum RejoinCause : byte
{
    /// <summary>The line or the file channel broke while the server ran on.</summary>
    LostLine,

    /// <summary>The server said it was shutting down.</summary>
    Restart,
}

public enum RejoinStep : byte
{
    None,
    Connect,

    /// <summary>Go through the launcher, which fetches the restarted server's new key and any update.</summary>
    Relaunch,
}

/// <summary>
/// Decides when a client that lost its connection tries again. Each pause is longer than the last and has a random
/// part, so that players dropped in the same moment don't all come back in one.
/// </summary>
public sealed class RejoinPlan
{
    /// <summary>A session this long was a real return, so the next loss starts with all tries again.</summary>
    public static readonly TimeSpan Settled = TimeSpan.FromMinutes(2);

    // Shortest pause before each try, in seconds; the longest is twice that.
    private static readonly float[] LostLinePauses = { 3, 10, 25, 45 };
    private static readonly float[] RestartPauses = { 20, 25, 30, 40, 50, 60, 60, 60, 60, 60 };

    private const float RelaunchPause = 2;
    private const float RelaunchSpread = 18;

    private TimeSpan? _joinedAt;
    private TimeSpan? _dueAt;

    /// <summary>Whether a try is waiting or running.</summary>
    public bool Active { get; private set; }

    public RejoinCause Cause { get; private set; }

    /// <summary>Tries made so far.</summary>
    public int Tries { get; private set; }

    public int MaxTries => Pauses(Cause).Length;

    /// <summary>Set once every try has failed, until the player acts.</summary>
    public bool GaveUp { get; private set; }

    /// <summary>Whether the next step is the launcher and not another try.</summary>
    public bool Relaunching { get; private set; }

    /// <summary>Time to the next step, or null while a try is running or none is planned.</summary>
    public TimeSpan? Remaining(TimeSpan now)
    {
        if (!Active || _dueAt is not { } due)
            return null;

        return due > now ? due - now : TimeSpan.Zero;
    }

    /// <summary>The player is in the server.</summary>
    public void Joined(TimeSpan now)
    {
        Active = false;
        GaveUp = false;
        Relaunching = false;
        _dueAt = null;
        _joinedAt = now;
    }

    /// <summary>The connection was lost, or a try got through and was lost again before the player was in.</summary>
    /// <param name="roll">Random number from 0 to 1.</param>
    public void Lost(RejoinCause cause, TimeSpan now, double roll)
    {
        if (cause != Cause || _joinedAt is { } joined && now - joined >= Settled)
            Tries = 0;

        Cause = cause;
        _joinedAt = null;
        Relaunching = false;
        Schedule(now, roll);
    }

    /// <summary>A try failed. Ignored when the player made the try themselves.</summary>
    /// <param name="again">Whether this kind of failure may pass by itself.</param>
    /// <param name="relaunch">Whether the server is up again but wants the client to come through the launcher.</param>
    /// <param name="roll">Random number from 0 to 1.</param>
    public void Failed(bool again, bool relaunch, TimeSpan now, double roll)
    {
        if (!Active)
            return;

        if (relaunch)
        {
            Relaunching = true;
            _dueAt = now + TimeSpan.FromSeconds(RelaunchPause + RelaunchSpread * roll);
            return;
        }

        if (again)
            Schedule(now, roll);
        else
            Stop();
    }

    /// <summary>Drops the plan: the player chose something else, or the server doesn't want them back.</summary>
    public void Stop()
    {
        Active = false;
        GaveUp = false;
        Relaunching = false;
        Tries = 0;
        _dueAt = null;
    }

    /// <summary>Ends the running pause: the player doesn't want to wait. A try made this way counts like any other.</summary>
    /// <returns>False when there is no pause to end.</returns>
    public bool Hurry(TimeSpan now)
    {
        if (Remaining(now) == null)
            return false;

        _dueAt = now;
        return true;
    }

    /// <summary>What to do now. Returns each step once.</summary>
    public RejoinStep Update(TimeSpan now)
    {
        if (!Active || _dueAt is not { } due || now < due)
            return RejoinStep.None;

        _dueAt = null;
        if (Relaunching)
        {
            Stop();
            return RejoinStep.Relaunch;
        }

        Tries++;
        return RejoinStep.Connect;
    }

    private void Schedule(TimeSpan now, double roll)
    {
        if (Tries >= MaxTries)
        {
            Active = false;
            GaveUp = true;
            _dueAt = null;
            return;
        }

        Active = true;
        GaveUp = false;
        _dueAt = now + TimeSpan.FromSeconds(Pauses(Cause)[Tries] * (1 + roll));
    }

    private static float[] Pauses(RejoinCause cause)
    {
        return cause == RejoinCause.Restart ? RestartPauses : LostLinePauses;
    }
}
