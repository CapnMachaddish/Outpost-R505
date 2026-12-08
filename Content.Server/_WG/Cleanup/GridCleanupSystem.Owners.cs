using Content.Server._WG.ShipAdmin;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Cleanup;

/// <summary>Keeps a deeded ship from grid cleanup while one of its owners is in the round, and gives it a longer wait after.</summary>
public sealed partial class GridCleanupSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;
    [Dependency] private IPlayerManager _wgPlayers = default!;
    [Dependency] private MobStateSystem _wgMobState = default!;
    [Dependency] private SharedMindSystem _wgMind = default!;
    [Dependency] private WGShipAccessSystem _wgAccess = default!;
    [Dependency] private WGShipAdminSystem _wgShips = default!;

    /// <summary>A wait that never ends.</summary>
    private static readonly TimeSpan WGNever = TimeSpan.MaxValue;

    /// <summary>Longest wait or timer step, in seconds: about 3,000 years, so adding the two can't overflow.</summary>
    private const double WGLongest = 1e11;

    /// <summary>How long a deeded ship waits once no owner is in the round; zero leaves it the wait every grid has.</summary>
    private TimeSpan _wgOwnedWait;

    /// <summary>The wait as a time span; one that isn't a number, or is too long to hold, never ends.</summary>
    private static TimeSpan WGDuration(float seconds)
    {
        if (float.IsNaN(seconds) || seconds >= WGLongest)
            return WGNever;

        return TimeSpan.FromSeconds(MathF.Max(seconds, 0f));
    }

    /// <summary>What one pass adds to a grid's timer.</summary>
    private TimeSpan WGStep(float acceleration, float scale)
    {
        var seconds = WGPassStep.TotalSeconds * acceleration / scale;
        return double.IsNaN(seconds) ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Clamp(seconds, 0, WGLongest));
    }

    /// <summary>One check of the cleanup timer, for tests.</summary>
    internal bool WGShouldEntityCleanup(EntityUid uid) => ShouldEntityCleanup(uid);

    /// <summary>
    /// Whether an owner keeps a grid that would otherwise be timed for cleanup, starting the timer over. Logs the ship
    /// once it has been kept for as long as cleanup waits.
    /// </summary>
    private bool WGOwnerKeeps(Entity<GridCleanupGridComponent> grid, TimeSpan step)
    {
        if (!HasComp<ShuttleDeedComponent>(grid) || !WGOwnerInRound(grid, out var owner))
        {
            grid.Comp.WGKeptFor = TimeSpan.Zero;
            return false;
        }

        grid.Comp.CleanupAccumulator = TimeSpan.Zero;
        if (grid.Comp.WGKeptFor >= _duration)
            return true;

        grid.Comp.WGKeptFor += step;
        if (grid.Comp.WGKeptFor >= _duration)
            Log.Info($"Kept owned ship {ToPrettyString(grid)} from cleanup: {owner} is in the round");

        return true;
    }

    /// <summary>
    /// Runs a deeded ship's own wait, which goes by the clock: debug passes, its size and its acceleration don't
    /// shorten it. Returns false for a grid that waits like any other.
    /// </summary>
    private bool WGOwnedShipWait(Entity<GridCleanupGridComponent> grid, TimeSpan step, out bool due)
    {
        due = false;
        if (_wgOwnedWait <= TimeSpan.Zero || !HasComp<ShuttleDeedComponent>(grid))
        {
            grid.Comp.WGWaitingSince = null;
            return false;
        }

        // anything that starts the wait over zeroes the ordinary timer
        var now = _wgTiming.CurTime;
        if (grid.Comp.WGWaitingSince is not { } since || grid.Comp.CleanupAccumulator <= TimeSpan.Zero)
        {
            grid.Comp.WGWaitingSince = since = now;
            grid.Comp.CleanupAccumulator = step > TimeSpan.Zero ? step : TimeSpan.FromTicks(1);
        }

        due = _wgOwnedWait != WGNever && now - since >= _wgOwnedWait;
        return true;
    }

    /// <summary>
    /// Whether anyone who owns the ship is in the round: connected and out of the lobby, by account or by carrying its
    /// deed, or disconnected with a living body.
    /// </summary>
    private bool WGOwnerInRound(EntityUid grid, out string owner)
    {
        var accounts = _wgShips.OwnerAccounts(grid);
        foreach (var session in _wgPlayers.Sessions)
        {
            if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { } body)
                continue;

            if (!accounts.Contains(session.UserId) && !_wgAccess.HasDeedFor(body, grid))
                continue;

            owner = session.Name;
            return true;
        }

        foreach (var account in accounts)
        {
            if (!WGHasLivingBody(account, out var body))
                continue;

            owner = ToPrettyString(body);
            return true;
        }

        owner = string.Empty;
        return false;
    }

    /// <summary>The account's living body, if it has one. Going into cryosleep leaves it for a ghost.</summary>
    private bool WGHasLivingBody(NetUserId account, out EntityUid body)
    {
        body = default;
        if (!_wgMind.TryGetMind(account, out _, out var mind)
            || mind.OwnedEntity is not { } owned
            || TerminatingOrDeleted(owned)
            || HasComp<GhostComponent>(owned)
            || !TryComp<MobStateComponent>(owned, out var mob)
            || _wgMobState.IsDead(owned, mob))
            return false;

        body = owned;
        return true;
    }
}
