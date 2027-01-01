using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared.Hands.Components;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    /// <summary>
    /// Starts a selected module on its first built-in tool, or else on its first hand that holds something.
    /// The gripper hands come first in the row, so the module used to open on one of those. A module whose main item is
    /// in a gripper hand opens on that.
    /// </summary>
    private void WgSelectFirstTool(EntityUid chassis, EntityUid module)
    {
        if (!TryComp<HandsComponent>(chassis, out var hands))
            return;

        string? first = null;
        var tools = CompOrNull<ItemBorgModuleComponent>(module)?.ProvidedItems;
        var gripperFirst = CompOrNull<DroppableBorgModuleComponent>(module)?.WgOpenFirst == true;
        foreach (var name in hands.SortedHands)
        {
            var isTool = tools != null && tools.ContainsKey(name);
            if (hands.Hands[name].HeldEntity is not { } held || HasComp<HandPlaceholderComponent>(held))
                continue;

            if (isTool != gripperFirst)
            {
                first = name;
                break;
            }

            first ??= name;
        }

        if (first != null)
            _hands.TrySetActiveHand(chassis, first, hands);
    }
}
