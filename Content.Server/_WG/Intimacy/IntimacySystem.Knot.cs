using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Intimacy;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics.Joints;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    /// <summary>The shortest nonzero limit wins, including the server maximum.</summary>
    internal int KnotDuration(EntityUid source, EntityUid target)
    {
        var limit = Math.Clamp(_cfg.GetCVar(WolfgateCVars.IntimacyKnottingSeconds), 1, 300);
        var first = Settings(source).KnotSeconds;
        var second = Settings(target).KnotSeconds;
        return Math.Min(limit, Math.Min(first == 0 ? limit : first, second == 0 ? limit : second));
    }

    private bool CanKnot(EntityUid source, EntityUid target)
    {
        return source != target && WolfgateCVars.AllowsClimax(_cfg) && _cfg.GetCVar(WolfgateCVars.IntimacyKnottingEnabled)
            && Comp<GenitalsComponent>(source).SourceProfile?.CanKnot == true
            && Comp<GenitalsComponent>(target).SourceProfile?.CanBeKnotted == true
            && Accessible(source, ContactSite.Penis) && HasComp<PhysicsComponent>(source) && HasComp<PhysicsComponent>(target)
            && Transform(source).MapID != MapId.Nullspace && Transform(source).MapID == Transform(target).MapID;
    }

    /// <summary>A short distance limit allows moving together without parenting either body to the other.</summary>
    private DistanceJoint Attach(EntityUid source, EntityUid target)
    {
        var joint = _joints.CreateDistanceJoint(source, target, minimumDistance: 0.1f);
        joint.MinLength = 0f;
        joint.MaxLength = 0.85f;
        joint.Length = 0.85f;
        joint.Stiffness = 0f;
        joint.Damping = 0f;
        return joint;
    }

    private bool HasJoint(DistanceJoint joint)
    {
        return TryComp<JointComponent>(joint.BodyAUid, out var joints)
            && joints.GetJoints.TryGetValue(joint.ID, out var existing) && existing == joint;
    }

    private void Detach(Session s)
    {
        if (s.Joint is { } joint && HasJoint(joint))
            _joints.RemoveJoint(joint);
        s.Joint = null;
    }
}
