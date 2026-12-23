using Content.Shared._NF.Interaction.Components;
using Content.Shared.Whitelist;

namespace Content.Shared._NF.Interaction.Systems;

public sealed partial class HandPlaceholderSystem
{
    /// <summary>Changes what an existing placeholder picks up.</summary>
    public void WgSetWhitelist(EntityUid placeholder, EntityWhitelist whitelist)
    {
        if (!TryComp<HandPlaceholderComponent>(placeholder, out var comp) || comp.Whitelist == whitelist)
            return;

        comp.Whitelist = whitelist;
        Dirty(placeholder, comp);
    }
}
