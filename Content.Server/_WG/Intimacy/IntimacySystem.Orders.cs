using System.Linq;
using Content.Shared._WG.Intimacy;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private HypnosisSystem _hypnosis = default!;

    private static readonly TimeSpan OrderInterval = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan StillTime = TimeSpan.FromSeconds(30);

    /// <summary>The pleasure from which somebody comes when told to.</summary>
    private const int ComesFrom = 60;

    /// <summary>How many different lines there are for begging.</summary>
    private const int BegLines = 4;

    /// <summary>Whether a player was told not to climax and is still under. Snapping out of it is all it takes to end it.</summary>
    private bool Denied(Session s, Participant who) =>
        who.Denied && !s.Solo && _hypnosis.DepthUnder(s.Other(who).Body, who.Body) != null;

    /// <summary>Forgets an order not to climax as soon as the trance is over, so that a later one starts without it.</summary>
    private void CheckDenied(Session s)
    {
        var over = false;
        foreach (var who in new[] { s.First, s.Second })
        {
            if (!who.Denied || Denied(s, who))
                continue;

            who.Denied = false;
            over = true;
        }

        if (over)
            Refresh(s);
    }

    /// <summary>What a player can tell a partner under their gaze. A deeper trance takes more.</summary>
    private TranceOrder[] Orders(Session s, Participant who)
    {
        if (s.Solo || s.Paused || _hypnosis.DepthUnder(who.Body, s.Other(who).Body) is not { } depth)
            return Array.Empty<TranceOrder>();

        var other = s.Other(who);
        var orders = new List<TranceOrder> { TranceOrder.Still, TranceOrder.Beg };
        if (depth >= 1 && MayClimax(s, other) && !Denied(s, other))
            orders.Add(TranceOrder.Hold);
        if (MayClimax(s, other) && !Recovering(other.Body) && (depth >= 2 || Denied(s, other)))
            orders.Add(TranceOrder.Come);
        return orders.ToArray();
    }

    private void Order(Session s, Participant who, TranceOrder order)
    {
        if (_time.CurTime < who.NextOrder || !Orders(s, who).Contains(order))
            return;

        who.NextOrder = _time.CurTime + OrderInterval;
        var other = s.Other(who);
        var key = $"wg-intimacy-order-{order}";
        switch (order)
        {
            case TranceOrder.Still:
                _hypnosis.HoldStill(other.Body, StillTime);
                break;
            case TranceOrder.Beg:
                key += $"-{_random.Next(BegLines)}";
                Gain(other, who, 3, 0);
                break;
            case TranceOrder.Hold:
                other.Denied = true;
                other.ClimaxAt = null;
                break;
            case TranceOrder.Come:
                other.Denied = false;
                if (other.Pleasure.Value < ComesFrom)
                {
                    key += "-early";
                    Gain(other, who, 5, 100);
                }
                break;
        }

        s.Revision = ++_revision;
        Publish(s, who, key, key);
        ShareLine(s, who, key);
        if (order != TranceOrder.Come || other.Pleasure.Value < ComesFrom)
            return;

        other.Pleasure.Adjust(10000);
        Resolve(s, other);
    }
}
