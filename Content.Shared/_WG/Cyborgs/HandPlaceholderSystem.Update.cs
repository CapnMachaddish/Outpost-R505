using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Silicons.Borgs;

namespace Content.Shared._NF.Interaction.Systems;

public sealed partial class HandPlaceholderSystem
{
    /// <summary>Gives an existing placeholder its hand's current whitelist, and the label it shows while empty.</summary>
    public void WgUpdate(EntityUid placeholder, DroppableBorgItem hand)
    {
        if (!TryComp<HandPlaceholderComponent>(placeholder, out var comp))
            return;

        if (hand.WgLabel is { } label)
            _metadata.SetEntityName(placeholder, Loc.GetString(label));

        if (comp.Whitelist == hand.Whitelist)
            return;

        comp.Whitelist = hand.Whitelist;
        Dirty(placeholder, comp);
    }
}
