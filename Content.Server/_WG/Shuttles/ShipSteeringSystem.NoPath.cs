using Content.Server._Mono.Shuttles;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.RadarMenu;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Shuttles.Events;
using Robust.Shared.Map;

namespace Content.Server._Mono.NPC.HTN;

public sealed partial class ShipSteererComponent
{
    /// <summary>Since when a helm's autopilot has had no safe way to go; once it brakes, since when it has braked.</summary>
    [ViewVariables]
    public TimeSpan? WGNoPathSince;

    /// <summary>Whether the autopilot has given up on this trip and is only bringing the ship to a stop.</summary>
    [ViewVariables]
    public bool WGNoPathBraking;

    /// <summary>The closest a helm's autopilot has come to its destination, counted in steps worth calling progress.</summary>
    [ViewVariables]
    public float WGClosest = float.PositiveInfinity;

    /// <summary>When it last came closer, or started out.</summary>
    [ViewVariables]
    public TimeSpan WGProgressAt;

    /// <summary>Seconds since then that it spent dodging instead of flying on.</summary>
    [ViewVariables]
    public float WGDodgedFor;

    /// <summary>The destination all of the above is about; another one starts them afresh.</summary>
    [ViewVariables]
    public EntityCoordinates WGNoPathTarget;
}

public sealed partial class ShipSteeringSystem
{
    [Dependency] private ShuttleConsoleAutopilotSystem _wgAutopilot = default!;

    /// <summary>How long every way has to stay blocked before the autopilot gives up, so a passing ship is still dodged.</summary>
    private static readonly TimeSpan WGNoPathPatience = TimeSpan.FromSeconds(1.5);

    /// <summary>How long it may go without coming closer to its destination, if obstacles are what keeps it.</summary>
    private static readonly TimeSpan WGStallPatience = TimeSpan.FromSeconds(25);

    /// <summary>How much closer, in metres, counts as progress: a ship creeping round something still makes it.</summary>
    private const float WGProgressStep = 5f;

    /// <summary>Seconds of dodging within a stall that put it down to obstacles, and not to a slow ship.</summary>
    private const float WGStallDodge = 5f;

    /// <summary>The longest it brakes for; a ship that can't stop itself is handed back moving.</summary>
    private static readonly TimeSpan WGNoPathBrakeLimit = TimeSpan.FromSeconds(30);

    /// <summary>The speed, in m/s, at which the ship counts as stopped.</summary>
    private const float WGStoppedSpeed = 0.5f;

    /// <summary>
    /// Whether a player's autopilot has no safe way left to its destination and should only brake. Once the ship has
    /// stopped it switches the autopilot off and says why.
    /// </summary>
    private bool WgGivesUp(ref SteeringContext ctx, in SteeringConfig config, in AvoidanceResult avoidance)
    {
        if (ctx.PilotUid is not { } pilot || !WgIsHelmAutopilot(pilot))
            return false;

        var steerer = ctx.Steerer;
        if (steerer.WGNoPathTarget != steerer.Coordinates)
        {
            steerer.WGNoPathTarget = steerer.Coordinates;
            steerer.WGNoPathSince = null;
            steerer.WGNoPathBraking = false;
            steerer.WGClosest = float.PositiveInfinity;
        }

        var now = _wgTiming.CurTime;
        var speed = ctx.ShipBody.LinearVelocity.Length();
        if (!steerer.WGNoPathBraking)
        {
            if (!avoidance.AllBad)
                steerer.WGNoPathSince = null;
            else
                steerer.WGNoPathSince ??= now;

            var stalled = WgStalled(ref ctx, avoidance.AvoidVec != null, now);
            if (!stalled && (steerer.WGNoPathSince is not { } since || now - since < WGNoPathPatience))
                return false;

            steerer.WGNoPathBraking = true;
            steerer.WGNoPathSince = now;
            if (speed > WGStoppedSpeed)
                _wgAutopilot.WgTellNoPath(pilot);
        }

        if (speed > WGStoppedSpeed && now - steerer.WGNoPathSince < WGNoPathBrakeLimit)
        {
            _shuttle.SetInertiaDampening(ctx.ShipUid, ctx.ShipBody, ctx.Shuttle, ctx.ShipXform,
                speed >= config.AnchorMaxVelocity ? InertiaDampeningMode.Anchor : InertiaDampeningMode.Dampen);
            return true;
        }

        // Left dampening, so the ship stays put rather than drifting into what blocked it.
        _shuttle.SetInertiaDampening(ctx.ShipUid, ctx.ShipBody, ctx.Shuttle, ctx.ShipXform, InertiaDampeningMode.Dampen);
        _wgAutopilot.WgSwitchOffNoPath(pilot);
        RemCompDeferred<ShipSteererComponent>(pilot);
        return true;
    }

    /// <summary>
    /// Whether obstacles have kept the ship from coming any closer to its destination for a while. With one big thing
    /// straight ahead, backing off it is always safe, so every way is never blocked and the ship only goes back and forth.
    /// </summary>
    private bool WgStalled(ref SteeringContext ctx, bool dodging, TimeSpan now)
    {
        var steerer = ctx.Steerer;
        var distance = (ctx.TargetEntPos.Position - ctx.ShipPos.Position).Length();

        // Once in range it steers for where it is, to stop and turn: that is arriving, not stalling.
        var arriving = ctx.DestMapPos.Position == ctx.ShipPos.Position;
        if (arriving || distance <= steerer.WGClosest - WGProgressStep)
        {
            steerer.WGClosest = MathF.Min(steerer.WGClosest, distance);
            steerer.WGProgressAt = now;
            steerer.WGDodgedFor = 0f;
            return false;
        }

        if (dodging)
            steerer.WGDodgedFor += ctx.FrameTime;

        return now - steerer.WGProgressAt >= WGStallPatience && steerer.WGDodgedFor >= WGStallDodge;
    }

    /// <summary>Takes the ships docked to a helm's own ship out of what its autopilot dodges: they move with it.</summary>
    private void WgForgetDocked(ref SteeringContext ctx)
    {
        if (ctx.PilotUid is not { } pilot || !WgIsHelmAutopilot(pilot) && !HasComp<WGKeepStationComponent>(pilot))
            return;

        var docked = new HashSet<EntityUid>();
        _shuttle.GetAllDockedShuttlesIgnoringFTLLock(ctx.ShipUid, docked);
        _avoidPotentialEnts.RemoveAll(entry => docked.Contains(entry.Uid));
    }

    /// <summary>
    /// Whether a pilot is a helm's own autopilot, flying to a destination a player set. A docking has its own tries and
    /// messages, and crosses close to the hull it docks with; a ship keeping station follows a target that moves.
    /// </summary>
    private bool WgIsHelmAutopilot(EntityUid pilot)
    {
        return HasComp<ShuttleConsoleComponent>(pilot) && !HasComp<WGAutoDockComponent>(pilot) && !HasComp<WGKeepStationComponent>(pilot)
               && !HasComp<WGPilotDutyComponent>(pilot);
    }
}
