using Content.Client._WG.Liquids;
using Content.Shared._WG.Liquids;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._WG.BodyRig;

/// <summary>
/// A sprite view that may show somebody who is elsewhere, turned some other way. What a custom body has at anchors is
/// placed for the facing its wearer has there, so it is placed for the one shown while this draws.
/// </summary>
[Virtual]
public class BodyRigSpriteView : SpriteView
{
    public BodyRigSpriteView()
    {
    }

    public BodyRigSpriteView(NetEntity uid, IEntityManager entMan) : base(uid, entMan)
    {
    }

    protected override void Draw(IRenderHandle renderHandle)
    {
        using var stain = Entity is { } item && EntMan.HasComponent<WGCoatingComponent>(item.Owner)
            ? EntMan.System<WGCoatingVisualsSystem>().DrawIcon(item.Owner, renderHandle.DrawingHandleWorld)
            : default;

        if (Entity is not { } entity || !EntMan.TrySystem(out BodyRigSystem? bodies) || !bodies.IsWorn(entity))
        {
            base.Draw(renderHandle);
            return;
        }

        var facing = bodies.Turn(entity, FacingOf(entity.Comp2));
        try
        {
            base.Draw(renderHandle);
        }
        finally
        {
            bodies.Turn(entity, facing);
        }
    }

    private RsiDirection FacingOf(TransformComponent xform)
    {
        if (OverrideDirection is { } direction)
            return direction.Convert(RsiDirectionType.Dir4);

        var angle = (WorldRotation ?? EntMan.System<SharedTransformSystem>().GetWorldRotation(xform)) + EyeRotation;
        return SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, angle.Reduced().FlipPositive());
    }
}
