using System.Linq;
using Content.Shared._WG.Feedback;
using Robust.Shared.Network;

namespace Content.Server._WG.Feedback;

/// <summary>
/// What the server took down of each player when they opened the report form, the newest only. Held by account, so it
/// outlives a reconnect and a round restart.
/// </summary>
public sealed class FeedbackMoments
{
    /// <summary>Least time between two snapshots of one player, however often their client says that the form opened.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>How long the time a form was opened is known, after its snapshot has gone.</summary>
    public static readonly TimeSpan Remembered = TimeSpan.FromHours(2);

    private readonly Dictionary<NetUserId, Moment> _held = new();

    /// <param name="Id">Made up by the client.</param>
    /// <param name="Snapshot">The server's half of the context as JSON, or null once it is too old.</param>
    public sealed record Moment(Guid Id, DateTime OpenedUtc, int RoundId, string? Snapshot);

    /// <summary>
    /// Takes the player down as they are now. Kept as it was if they came back to the form it was taken for, or if the
    /// last one is only seconds old, which then counts for this form.
    /// </summary>
    public void Open(NetUserId user, Guid id, DateTime now, int roundId, Func<string> snapshot)
    {
        if (id == Guid.Empty)
            return;

        if (_held.TryGetValue(user, out var held) && held.Snapshot != null)
        {
            var age = now - held.OpenedUtc;
            if (held.Id == id && age < FeedbackRules.MomentHold)
                return;

            if (age < Interval)
            {
                _held[user] = held with { Id = id };
                return;
            }
        }

        _held[user] = new Moment(id, now, roundId, snapshot());
    }

    /// <summary>The moment the player's report names, or null when the server doesn't have it.</summary>
    public Moment? Find(NetUserId user, Guid id, DateTime now)
    {
        Expire(now);
        return id != Guid.Empty && _held.TryGetValue(user, out var held) && held.Id == id ? held : null;
    }

    /// <summary>Lets go of what is too old.</summary>
    public void Expire(DateTime now)
    {
        foreach (var (user, held) in _held.ToArray())
        {
            var age = now - held.OpenedUtc;
            if (age >= Remembered)
                _held.Remove(user);
            else if (age >= FeedbackRules.MomentHold && held.Snapshot != null)
                _held[user] = held with { Snapshot = null };
        }
    }
}
