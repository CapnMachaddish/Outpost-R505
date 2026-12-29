using Content.Shared.Climbing.Components;
using Robust.Shared.Network;

namespace Content.Shared.Climbing.Systems;

/// <summary>
/// Keeps the bodies being moved onto something in a list. Every mob can climb, and each physics step walked them all to
/// find the one or two that were. Clients, which get the state from the server, still walk the few they know of.
/// </summary>
public sealed partial class ClimbSystem
{
    [Dependency] private INetManager _wgNet = default!;

    private readonly HashSet<EntityUid> _wgClimbing = new();
    private readonly List<EntityUid> _wgClimbingNow = new();

    private void WGInitializeClimbing()
    {
        SubscribeLocalEvent<ClimbingComponent, ComponentStartup>(OnWGClimbingStartup);
    }

    /// <summary>A body saved on its way up goes on when it is loaded.</summary>
    private void OnWGClimbingStartup(Entity<ClimbingComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.NextTransition != null)
            WGKeepClimbing(ent);
    }

    private void WGKeepClimbing(EntityUid uid)
    {
        if (_wgNet.IsServer)
            _wgClimbing.Add(uid);
    }

    private void WGStepClimbing(float frameTime)
    {
        if (_wgClimbing.Count == 0)
            return;

        _wgClimbingNow.Clear();
        _wgClimbingNow.AddRange(_wgClimbing);
        foreach (var uid in _wgClimbingNow)
        {
            if (!TryComp(uid, out ClimbingComponent? comp) || comp.NextTransition == null)
                _wgClimbing.Remove(uid);
            else if (!Paused(uid))
                WGStepClimb(uid, comp, _timing.CurTime, frameTime);
        }
    }
}
