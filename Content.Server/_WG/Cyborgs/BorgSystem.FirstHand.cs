using Content.Shared._NF.Interaction.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    /// <summary>
    /// Starts a selected module on its first built-in tool, or else on its first hand that holds something.
    /// The gripper hands come first in the row, so the module used to open on one of those.
    /// </summary>
    private void WgSelectFirstTool(EntityUid chassis, EntityUid module)
    {
        if (!TryComp<HandsComponent>(chassis, out var hands))
            return;

        string? first = null;
        var tools = CompOrNull<ItemBorgModuleComponent>(module)?.ProvidedItems;
        foreach (var name in hands.SortedHands)
        {
            if (tools != null && tools.ContainsKey(name))
            {
                first = name;
                break;
            }

            if (first == null && hands.Hands[name].HeldEntity is { } held && !HasComp<HandPlaceholderComponent>(held))
                first = name;
        }

        if (first != null)
            _hands.TrySetActiveHand(chassis, first, hands);
    }
}
