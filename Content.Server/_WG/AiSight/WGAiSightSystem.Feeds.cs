using System.Linq;
using Content.Shared._WG.AiSight;
using Content.Shared._WG.Cyborgs;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.AiSight;

/// <summary>
/// A body camera counts as a camera while an AI watches it: its wearer and whoever it shows are sent. The wearer's own eye
/// takes the layer of the unseen, and a watcher is sent whatever any of their views may see, round the core too. So the AI
/// watches from a stand-in on the wearer, which has no eye.
/// </summary>
public sealed partial class WGAiSightSystem
{
    /// <summary>How far a watched body camera shows people, in tiles: the half width of a screen.</summary>
    private const float FeedRange = 15f;

    [Dependency] private ViewSubscriberSystem _views = default!;

    /// <summary>By the AI and the one it watches, the stand-in.</summary>
    private readonly Dictionary<(EntityUid Ai, EntityUid Wearer), EntityUid> _feeds = new();

    private void OnViewAdded(ViewSubscriberAddedEvent args)
    {
        if (args.Subscriber.AttachedEntity is not { } ai)
            return;

        // An AI that begins to look round has people hidden from it in the same moment.
        if (HasComp<WGAiEyeComponent>(args.View))
            WakeNow();
        else if (_blind.Contains(ai))
            StandIn(ai, args.View, args.Subscriber);
    }

    /// <summary>An AI that loses its eye is looked after in the next tick, when all of the change is through.</summary>
    private void OnViewRemoved(ViewSubscriberRemovedEvent args)
    {
        if (HasComp<WGAiEyeComponent>(args.View))
            _nextAwake = TimeSpan.Zero;
    }

    /// <summary>Swaps an AI's view of somebody whose eye sees the unseen for a stand-in on them.</summary>
    private void StandIn(EntityUid ai, EntityUid wearer, ICommonSession session)
    {
        if (!TryComp<EyeComponent>(wearer, out var eye) || (eye.VisibilityMask & WGAiSightLayer.Unseen) == 0)
            return;

        if (!_feeds.ContainsKey((ai, wearer)))
        {
            var standIn = SpawnAttachedTo(null, new EntityCoordinates(wearer, default));
            _feeds[(ai, wearer)] = standIn;
            _views.AddViewSubscriber(standIn, session);
            LookSoon();
        }

        _views.RemoveViewSubscriber(wearer, session);
    }

    /// <summary>Swaps the views an AI has already as it turns blind.</summary>
    private void StandInAll(EntityUid ai)
    {
        if (!TryComp<ActorComponent>(ai, out var actor))
            return;

        foreach (var view in actor.PlayerSession.ViewSubscriptions.ToArray())
        {
            StandIn(ai, view, actor.PlayerSession);
        }
    }

    /// <summary>Takes away the stand-ins nobody watches from any more. An AI that sees everyone again gets the wearer's own view back.</summary>
    private void EndFeeds()
    {
        if (_feeds.Count == 0)
            return;

        foreach (var ((ai, wearer), standIn) in _feeds.ToArray())
        {
            var watches = !TerminatingOrDeleted(wearer) && TryComp<EyeComponent>(ai, out var eye) && eye.Target == wearer;
            if (watches && _blind.Contains(ai) && !TerminatingOrDeleted(standIn))
                continue;

            _feeds.Remove((ai, wearer));
            if (TryComp<ActorComponent>(ai, out var actor))
            {
                if (watches)
                    _views.AddViewSubscriber(wearer, actor.PlayerSession);
                if (!TerminatingOrDeleted(standIn))
                    _views.RemoveViewSubscriber(standIn, actor.PlayerSession);
            }

            QueueDel(standIn);
        }
    }

    private bool IsWatched(EntityUid wearer)
    {
        foreach (var feed in _feeds.Keys)
        {
            if (feed.Wearer == wearer)
                return true;
        }

        return false;
    }

    /// <summary>Counts the wearers aboard an AI watches among the ship's cameras, whichever ship the AI is on.</summary>
    private void AddFeeds(ShipSight ship)
    {
        foreach (var feed in _feeds.Keys)
        {
            if (!TerminatingOrDeleted(feed.Wearer) && Transform(feed.Wearer).GridUid == ship.Ship)
                ship.Cameras.Add(feed.Wearer);
        }
    }
}
