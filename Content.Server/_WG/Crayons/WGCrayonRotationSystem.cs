using Content.Server.Crayon;
using Content.Shared._WG.Crayons;

namespace Content.Server._WG.Crayons;

/// <summary>Keeps the rotation picked in a crayon's window.</summary>
public sealed class WGCrayonRotationSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CrayonComponent, WGCrayonRotateMessage>(OnRotate);
    }

    private void OnRotate(Entity<CrayonComponent> ent, ref WGCrayonRotateMessage args)
    {
        if (!double.IsFinite(args.Rotation.Theta))
            return;

        var comp = EnsureComp<WGCrayonRotationComponent>(ent);
        comp.Rotation = args.Rotation.Reduced();
        Dirty(ent.Owner, comp);
    }

    /// <summary>How far a crayon's drawings are turned.</summary>
    public Angle GetRotation(EntityUid uid)
    {
        return CompOrNull<WGCrayonRotationComponent>(uid)?.Rotation ?? Angle.Zero;
    }
}
