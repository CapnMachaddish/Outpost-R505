using System.Linq;
using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Intimacy;
using Content.Shared.Tag;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private BodyRigShapeSystem _shape = default!;

    /// <summary>The initiator stays fixed even if the other participant leads the next action.</summary>
    private sealed record HeldPosition(PartnerHold Kind, Participant Actor, EntityUid? Wall, TimeSpan Since, bool Shared);

    /// <summary>Compare fitted height and physical bulk, excluding cosmetic decorations.</summary>
    internal static bool CanLift(CharacterSizeMetrics actor, CharacterSizeMetrics partner) =>
        actor.Height >= partner.Height && actor.Bulk >= partner.Bulk
        && (actor.Height >= partner.Height * 1.25f || actor.Bulk >= partner.Bulk * 1.5f);

    private bool UsableWall(EntityUid body, EntityUid wall, float range) =>
        !TerminatingOrDeleted(wall) && Transform(wall).Anchored && Transform(wall).GridUid == Transform(body).GridUid
        && _tags.HasTag(wall, Wall)
        && Vector2.DistanceSquared(_transform.GetWorldPosition(body), _transform.GetWorldPosition(wall)) <= range * range;

    private EntityUid? NearestWall(EntityUid body, float range)
    {
        EntityUid? result = null;
        var origin = _transform.GetWorldPosition(body);
        var best = float.MaxValue;
        foreach (var wall in _lookup.GetEntitiesInRange<TagComponent>(Transform(body).Coordinates, range))
        {
            if (!UsableWall(body, wall.Owner, range))
                continue;
            var distance = Vector2.DistanceSquared(origin, _transform.GetWorldPosition(wall.Owner));
            if (distance < best)
            {
                best = distance;
                result = wall.Owner;
            }
        }
        return result;
    }

    /// <summary>Resolve the environment on the server. An existing slam stays bound to its original wall.</summary>
    private bool FitsHold(Session s, Participant actor, PartnerHold kind, ref EntityUid? wall)
    {
        if (!Pairing || s.Solo || s.Phase == IntimacyPhase.Closed
            || s.Phase == IntimacyPhase.Attached && s.Hold?.Kind != kind)
            return false;

        var other = s.Other(actor);
        if (kind == PartnerHold.Nestle)
            return CanHold(s, PairPose.Spooning) && Fits(actor.Body, other.Body, PairPose.Spooning);
        if (Posture(actor.Body) != InteractionPosture.Standing)
            return false;

        var a = _shape.Metrics(actor.Body);
        var b = _shape.Metrics(other.Body);
        if (kind == PartnerHold.Lap)
            return CanHold(s, PairPose.Lap) && Posture(other.Body) == InteractionPosture.Seated && a.Bulk <= b.Bulk;

        if (Posture(other.Body) != InteractionPosture.Standing)
            return false;
        if (kind is PartnerHold.Cradle or PartnerHold.Piggyback)
            return CanHold(s, PairPose.Embrace) && (kind == PartnerHold.Cradle ? CanLift(a, b) : CanLift(b, a));

        if (kind is not (PartnerHold.WallSlam or PartnerHold.NeckLift) || !CanLift(a, b)
            || actor.Blocks(IntimacyGroup.Touch) || other.Blocks(IntimacyGroup.Touch)
            || !_consent.HasStrictConsent(actor.Body, "WGIntimacyStrongHolds")
            || !_consent.HasStrictConsent(other.Body, "WGIntimacyStrongHolds"))
            return false;
        if (kind == PartnerHold.NeckLift)
            return true;

        wall ??= NearestWall(other.Body, 1f);
        return wall is { } anchor && UsableWall(other.Body, anchor, 1f);
    }

    private bool MaySetHold(Session s, Participant who, PartnerHold kind, out EntityUid? wall)
    {
        wall = null;
        return !s.Paused && s.Hold?.Kind != kind && _time.CurTime >= s.NextHold && _time.CurTime >= who.HoldAfter
            && _time.CurTime >= _contactAfter.GetValueOrDefault((who.Player.UserId, s.Other(who).Player.UserId))
            && FitsHold(s, who, kind, ref wall);
    }

    private void DescribeHold(Session s, Participant who, IntimacyView view)
    {
        if (!Pairing || s.Solo)
            return;
        if (s.Hold is { } held)
        {
            view.Hold = held.Kind;
            view.HeldSince = held.Since;
            view.StartedHold = who == held.Actor;
            if (held.Wall is { } wall)
                view.HoldWall = GetNetEntity(wall);
        }
        view.Holds = Enum.GetValues<PartnerHold>()
            .Where(kind => kind != PartnerHold.None && MaySetHold(s, who, kind, out _)).ToArray();
    }

    /// <summary>Dropping an invalid hold never ends the underlying action.</summary>
    private bool ValidateHold(Session s)
    {
        var valid = true;
        if (s.Posed && (!Pairing || !Fits(s.Initiator.Body, s.Other(s.Initiator).Body, s.Stance)
            || s.Embrace && !CanHold(s, s.Stance)))
        {
            s.Stance = PairPose.Free;
            s.Embrace = false;
            valid = false;
        }
        if (s.Hold is not { } held)
            return valid;
        var wall = held.Wall;
        if (FitsHold(s, held.Actor, held.Kind, ref wall))
            return valid;
        s.Hold = null;
        return false;
    }

    private void SetHold(Session s, Participant who, PartnerHold kind)
    {
        if (!MaySetHold(s, who, kind, out var wall))
            return;

        s.Hold = new HeldPosition(kind, who, wall, _time.CurTime, s.SharesChat);
        s.NextHold = _time.CurTime + TimeSpan.FromSeconds(1);
        var notice = $"wg-intimacy-pose-{kind}";
        HoldChanged(s, notice);
        ShareLine(s, who, notice);
    }

    private void ShareRelease(Session s, HeldPosition held)
    {
        if (held.Shared)
            ShareLine(s, held.Actor, $"wg-intimacy-release-{held.Kind}");
    }

    private void HoldChanged(Session s, string notice)
    {
        s.Revision = ++_revision;
        Publish(s, s.First, notice, notice);
    }
}
