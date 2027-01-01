using System.Numerics;
using Content.Shared._WG.RaceArachnid.Dragline;
using Content.Shared._WG.Tether;
using Content.Shared.Atmos.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.RaceArachnid.Dragline;

/// <summary>What a line does to those on it, tick by tick. Nothing here touches a hull.</summary>
public sealed partial class WGDraglineSystem
{
    /// <summary>How close to the hull end counts as home.</summary>
    private const float HomeRange = 1.5f;

    /// <summary>The same for a load, which arrives beside its spinner.</summary>
    private const float LoadHomeRange = 2.2f;

    /// <summary>How long a line may go without getting any shorter before the spinner gives up reeling.</summary>
    private static readonly TimeSpan StuckAfter = TimeSpan.FromSeconds(4);

    /// <summary>How often a load is searched for anyone who climbed in.</summary>
    private static readonly TimeSpan SearchEvery = TimeSpan.FromSeconds(0.5);

    private readonly List<(EntityUid Holder, string Reason)> _ended = new();

    private void OnReel(Entity<WGDraglineHolderComponent> ent, ref WGReelDraglineEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Reeling)
            SetReeling(ent, false);
        else
            TryReel(ent);
    }

    /// <summary>Starts reeling in, or tells the spinner why it can't.</summary>
    public bool TryReel(Entity<WGDraglineHolderComponent> ent)
    {
        if (!_silk.CanAct(ent, standing: false))
            return false;

        var refusal = !_hands.TryGetEmptyHand(ent, out _) ? "wg-dragline-hand"
            : IsHome(ent, ent.Comp.Anchor, HomeRange) && (ent.Comp.Load is not { } load || IsHome(load, ent.Comp.Anchor, LoadHomeRange))
                ? "wg-dragline-nothing-to-reel"
                : null;
        if (refusal != null)
        {
            _silk.Tell(ent, refusal);
            return false;
        }

        ent.Comp.Left = float.MaxValue;
        ent.Comp.LeftAt = _timing.CurTime;
        SetReeling(ent, true);
        return true;
    }

    private void SetReeling(Entity<WGDraglineHolderComponent> ent, bool reeling)
    {
        ent.Comp.Reeling = reeling;
        _actions.SetToggled(ent.Comp.ReelActionEntity, reeling);
    }

    /// <inheritdoc/>
    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        base.UpdateBeforeSolve(prediction, frameTime);
        if (prediction || frameTime <= 0f)
            return;

        _ended.Clear();
        // Paused ones too: a body that is put away has to let go of its load.
        var query = AllEntityQuery<WGDraglineHolderComponent, WGDraglineComponent>();
        while (query.MoveNext(out var uid, out var line, out var spinner))
        {
            if (PartReason(uid, line) is { } reason)
            {
                _ended.Add((uid, reason));
                continue;
            }

            if (line.Load is { } load && IsLoose(line, load))
            {
                Unclip((uid, line));
                _silk.Tell(uid, "wg-dragline-load-parted");
            }

            Reel((uid, line));
            Hold((uid, line), spinner, frameTime);
        }

        foreach (var (holder, reason) in _ended)
        {
            End(holder, reason);
        }
    }

    /// <summary>Why a line is no more, or null while it holds. The rope itself goes when it is cut, or stretched too far.</summary>
    private string? PartReason(EntityUid uid, WGDraglineHolderComponent line)
    {
        if (Paused(uid) || TerminatingOrDeleted(line.Anchor) || TerminatingOrDeleted(line.Rope)
            || Transform(uid).MapUid != line.Map || Transform(line.Anchor).MapUid != line.Map
            || _containers.IsEntityInContainer(uid) || HasLeft(line.Player))
            return "wg-dragline-parted";

        return IsBurning(uid) ? "wg-dragline-burned" : null;
    }

    private bool IsLoose(WGDraglineHolderComponent line, EntityUid load)
    {
        if (TerminatingOrDeleted(load) || line.Strand is not { } strand || TerminatingOrDeleted(strand)
            || Transform(load).MapUid != line.Map || Transform(load).Anchored
            || _containers.IsEntityInContainer(load) || HasLeft(line.LoadPlayer) || IsBurning(load))
            return true;

        if (_timing.CurTime < line.NextSearch)
            return false;

        line.NextSearch = _timing.CurTime + SearchEvery;
        return HoldsSomeone(load);
    }

    private bool IsBurning(EntityUid uid)
    {
        return TryComp<FlammableComponent>(uid, out var fire) && fire.OnFire;
    }

    /// <summary>Stops the reeling once everyone is home, or once it gets nowhere.</summary>
    private void Reel(Entity<WGDraglineHolderComponent> ent)
    {
        var line = ent.Comp;
        if (!line.Reeling)
            return;

        if (!_silk.CanAct(ent, standing: false, popup: false) || !_hands.TryGetEmptyHand(ent, out _))
        {
            SetReeling(ent, false);
            _silk.Tell(ent, "wg-dragline-reel-stopped");
            return;
        }

        if (line.Load is { } arrived && IsHome(arrived, line.Anchor, LoadHomeRange))
        {
            _popup.PopupEntity(Loc.GetString("wg-dragline-load-home", ("target", Identity.Entity(arrived, EntityManager))), ent, ent);
            Unclip(ent);
            Settle(arrived, line.Anchor);
        }

        var left = IsHome(ent, line.Anchor, HomeRange) ? 0f : Distance(ent, line.Anchor);
        if (line.Load is { } load)
            left += Distance(load, line.Anchor);

        if (left <= 0f)
        {
            SetReeling(ent, false);
            Settle(ent, line.Anchor);
            _silk.Tell(ent, "wg-dragline-home");
            return;
        }

        if (left < line.Left - 0.1f)
        {
            line.Left = left;
            line.LeftAt = _timing.CurTime;
        }
        else if (_timing.CurTime > line.LeftAt + StuckAfter)
        {
            SetReeling(ent, false);
            _silk.Tell(ent, "wg-dragline-stuck");
        }
    }

    /// <summary>Holds whoever drifts within the line's length, and draws them in while it is reeled.</summary>
    private void Hold(Entity<WGDraglineHolderComponent> ent, WGDraglineComponent spinner, float frameTime)
    {
        var line = ent.Comp;
        var home = TransformSystem.GetWorldPosition(line.Anchor);
        var homeSpeed = PhysicsSystem.GetMapLinearVelocity(Transform(line.Anchor).Coordinates);
        var reelSelf = line.Reeling && !IsHome(ent, line.Anchor, HomeRange);
        Draw(ent, home, homeSpeed, spinner.Length, reelSelf, spinner, frameTime);
        Slacken(line.Rope, Distance(ent, line.Anchor), spinner.Length);

        if (line.Load is not { } load || line.Strand is not { } strand)
            return;

        // Once the spinner is home, the load comes the rest of the way to the hull.
        if (line.Reeling && !reelSelf)
        {
            Settle(ent, line.Anchor);
            Draw(load, home, homeSpeed, spinner.ClipLength, true, spinner, frameTime);
        }
        else
            Draw(load, TransformSystem.GetWorldPosition(ent), PhysicsSystem.GetMapLinearVelocity(ent), spinner.ClipLength, false, spinner, frameTime);

        Slacken(strand, Distance(ent, load), spinner.ClipLength * 2f);
    }

    /// <summary>
    /// Speeds a drifting body towards a point, up to the reeling speed as the point sees it. Without reeling, only once
    /// it is farther off than the line is long.
    /// </summary>
    private void Draw(EntityUid uid, Vector2 to, Vector2 toSpeed, float length, bool reel, WGDraglineComponent spinner, float frameTime)
    {
        if (!Drifts(uid) || !IsFree(uid) || TryComp<PullableComponent>(uid, out var pullable) && pullable.Puller != null
            || !TryComp<PhysicsComponent>(uid, out var body))
            return;

        var way = to - TransformSystem.GetWorldPosition(uid);
        var distance = way.Length();
        if (distance < 0.01f || !reel && distance <= length)
            return;

        var towards = way / distance;
        var speed = PhysicsSystem.GetMapLinearVelocity(uid, body) - toSpeed;
        var closing = Vector2.Dot(speed, towards);
        var wanted = reel ? spinner.ReelSpeed : MathF.Min((distance - length) * 2f, spinner.ReelSpeed);
        var change = towards * Math.Clamp(wanted - closing, 0f, spinner.Pull * frameTime);

        // Reeling takes the swing out as well, or they would circle the hull end.
        if (reel)
            change -= (speed - towards * closing) * MathF.Min(1f, 2f * frameTime);

        Push(uid, body, change);
    }

    /// <summary>Stops someone who has come home beside the hull end, so they don't sail on across the deck.</summary>
    private void Settle(EntityUid uid, EntityUid anchor)
    {
        if (Drifts(uid) && IsFree(uid) && TryComp<PhysicsComponent>(uid, out var body))
            Push(uid, body, PhysicsSystem.GetMapLinearVelocity(Transform(anchor).Coordinates) - PhysicsSystem.GetMapLinearVelocity(uid, body));
    }

    private void Push(EntityUid uid, PhysicsComponent body, Vector2 change)
    {
        if (change == Vector2.Zero || !float.IsFinite(change.X) || !float.IsFinite(change.Y))
            return;

        // A body's speed is kept in the frame of what it stands on.
        var parent = Transform(uid).ParentUid;
        if (parent.IsValid())
            change = (-TransformSystem.GetWorldRotation(parent)).RotateVec(change);

        PhysicsSystem.SetLinearVelocity(uid, body.LinearVelocity + change, body: body);
    }

    /// <summary>Lets the rope hang a little loose instead of lying about in coils. It still parts when stretched past its full length.</summary>
    private void Slacken(EntityUid rope, float distance, float most)
    {
        if (!TryComp<RopeComponent>(rope, out var comp))
            return;

        var wanted = Math.Clamp(MathF.Ceiling(distance) + 1f, 2f, most);
        if (MathF.Abs(comp.Length - wanted) >= 1f || comp.Length < distance)
            _ropes.SetLength(rope, wanted);
    }

    /// <summary>Whether nothing holds a body down: it is off any grid, or weightless on one.</summary>
    private bool Drifts(EntityUid uid)
    {
        return Transform(uid).GridUid == null || _gravity.IsWeightless(uid);
    }

    private bool IsHome(EntityUid uid, EntityUid anchor, float range)
    {
        return !Drifts(uid) || Distance(uid, anchor) <= range;
    }

    private float Distance(EntityUid from, EntityUid to)
    {
        return Offset(from, to).Length();
    }
}
