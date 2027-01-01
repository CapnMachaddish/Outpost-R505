using Content.Server.Power.EntitySystems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.DockingTube;

// Jumps. While a drive spools up, an empty passage casts off and comes in by itself. One with something in it warns, and is
// torn early enough to leak before the ships go.
public sealed partial class WGDockingTubeSystem
{
    /// <summary>Ships whose drive has just begun to spool, looked at on the next update when the jump is set up.</summary>
    private readonly HashSet<EntityUid> _spooling = new();

    /// <summary>Passages of ships about to jump, watched until each is stowed or torn.</summary>
    private readonly Dictionary<EntityUid, Jump> _jumping = new();

    private readonly List<EntityUid> _settled = new();

    private sealed class Jump
    {
        /// <summary>The ships whose drives spool up. The first to go counts.</summary>
        public readonly HashSet<EntityUid> Ships = new();

        /// <summary>It has been asked to come in.</summary>
        public bool Tried;

        /// <summary>Those inside know that it can't.</summary>
        public bool Warned;
    }

    /// <summary>
    /// Clears every passage of the ships about to jump together, and any other ship's passage docked to one of them, while
    /// they are still where they were. An empty one is taken in; one with something in it is torn off.
    /// </summary>
    public void TearForJump(EntityUid ship)
    {
        if (_out.Count == 0)
            return;

        foreach (var tube in JumpingWith(ship))
        {
            _jumping.Remove(tube);
            if (tube.Comp.State != WGDockingTubeState.Leaking && tube.Comp.GripGrid != ship && this.IsPowered(tube, EntityManager) && IsEmpty(tube))
                Stow(tube);
            else
                TearOff(tube, "wg-docking-tube-torn-jump");
        }
    }

    private void OnJumpSpool(Entity<FTLComponent> ent, ref ComponentStartup args)
    {
        if (_out.Count > 0 && HasComp<MapGridComponent>(ent))
            _spooling.Add(ent);
    }

    private List<Entity<WGDockingTubeComponent>> JumpingWith(EntityUid ship)
    {
        var group = new HashSet<EntityUid>();
        _shuttles.GetAllDockedShuttles(ship, group);
        return OutOn(group.Contains, true);
    }

    private bool IsEmpty(Entity<WGDockingTubeComponent> ent)
    {
        return TryGetMount(ent, out var mount) && FirstInside(mount, 1, ent.Comp.Sections.Count) == null;
    }

    private void CheckJumps()
    {
        foreach (var ship in _spooling)
        {
            if (TerminatingOrDeleted(ship) || !IsSpooling(ship, out _))
                continue;

            foreach (var tube in JumpingWith(ship))
            {
                if (!_jumping.TryGetValue(tube, out var known))
                    _jumping[tube] = known = new Jump();

                known.Ships.Add(ship);
            }
        }

        _spooling.Clear();
        _settled.Clear();
        foreach (var (uid, jump) in _jumping)
        {
            if (!TryComp<WGDockingTubeComponent>(uid, out var comp) || !_out.Contains(uid) || NextJump(uid, jump) is not { } next)
            {
                _settled.Add(uid);
                continue;
            }

            var (ship, left) = next;
            if (comp.State == WGDockingTubeState.Leaking)
            {
                // Torn before this drive began to spool, which may leave less time than was said.
                _settled.Add(uid);
                if (_timing.CurTime + left < comp.LeakUntil)
                    LeakFor((uid, comp), left);
                continue;
            }

            // On its way in. One that is held up, by an outage or by someone in it, is warned and torn like any other.
            if (comp.State == WGDockingTubeState.Retracting && this.IsPowered(uid, EntityManager) && IsEmpty((uid, comp)))
            {
                jump.Tried = true;
                jump.Warned = false;
                continue;
            }

            // One that holds on to a ship against its will doesn't let go because that ship means to leave.
            var holds = comp.GripGrid == ship;
            if (!holds && (!jump.Tried || left > comp.LeakTime) && ComeIn((uid, comp)))
                continue;

            jump.Tried |= !holds;
            if (left <= comp.LeakTime)
            {
                _settled.Add(uid);
                Tear((uid, comp), "wg-docking-tube-torn-jump");
            }
            else if (!jump.Warned)
            {
                jump.Warned = true;
                Warn((uid, comp), "wg-docking-tube-warn-jump");
            }
        }

        foreach (var uid in _settled)
        {
            _jumping.Remove(uid);
        }
    }

    private bool IsSpooling(EntityUid ship, out TimeSpan left)
    {
        left = TimeSpan.Zero;
        if (!TryComp<FTLComponent>(ship, out var ftl) || ftl.State != FTLState.Starting)
            return false;

        left = ftl.StateTime.End - _timing.CurTime;
        return true;
    }

    /// <summary>
    /// The first jump to come that would tear a passage, or null. One that was called off doesn't count, nor one of a ship
    /// it is no longer joined to.
    /// </summary>
    private (EntityUid Ship, TimeSpan Left)? NextJump(EntityUid tube, Jump jump)
    {
        (EntityUid Ship, TimeSpan Left)? next = null;
        foreach (var ship in jump.Ships)
        {
            if (TerminatingOrDeleted(ship) || !IsSpooling(ship, out var left) || next is { } first && first.Left <= left)
                continue;

            if (JumpingWith(ship).Exists(joined => joined.Owner == tube))
                next = (ship, left > TimeSpan.Zero ? left : TimeSpan.Zero);
        }

        return next;
    }

    /// <summary>How long a passage that tears now can leak: its own time, or what is left until a jump takes it.</summary>
    private TimeSpan LeakTimeLeft(Entity<WGDockingTubeComponent> ent)
    {
        return _jumping.TryGetValue(ent, out var jump) && NextJump(ent, jump) is { } next && next.Left < ent.Comp.LeakTime
            ? next.Left
            : ent.Comp.LeakTime;
    }

    /// <summary>Casts a passage off and starts taking it in, if it is empty and has power.</summary>
    private bool ComeIn(Entity<WGDockingTubeComponent> ent)
    {
        if (!this.IsPowered(ent, EntityManager) || !IsEmpty(ent))
            return false;

        CastOff(ent);
        if (RetractRefusal(ent) != null)
            return false;

        _hatches.SetLocked(ent, true);
        if (!TryShut(ent))
        {
            // Someone holds the hatch open. Asked again for as long as the drive spools.
            _hatches.SetLocked(ent, ent.Comp.State != WGDockingTubeState.Out);
            return false;
        }

        SetState(ent, WGDockingTubeState.Retracting);
        Activate(ent, TimeSpan.Zero);
        Say(ent, Loc.GetString("wg-docking-tube-jump-in"));
        return true;
    }
}
