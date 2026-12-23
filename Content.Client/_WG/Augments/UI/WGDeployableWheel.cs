using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Augments.UI;

/// <summary>
/// The wheel a deployable implant with several items opens: one sector per item, the one that is out lit and stowed by
/// picking it again.
/// </summary>
public sealed class WGDeployableWheel : WGAugmentWheel
{
    public WGDeployableWheel(IReadOnlyList<EntProtoId> items, int? deployed)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        var prototypes = IoCManager.Resolve<IPrototypeManager>();

        for (var i = 0; i < items.Count; i++)
        {
            if (!prototypes.TryIndex<EntityPrototype>(items[i], out var proto))
                continue;

            var toolTip = i == deployed ? Loc.GetString("wg-augment-deployable-stow", ("item", proto.Name)) : proto.Name;
            AddOption(i, toolTip, i == deployed, new EntityPrototypeView(items[i], entities)
            {
                SetSize = new Vector2(64, 64),
                // A view sizes itself for a sprite turned any way, and would fit this one in at less than double.
                Stretch = SpriteView.StretchMode.None,
                Scale = new Vector2(2, 2),
                OverrideDirection = Direction.South,
            });
        }
    }
}
