using Content.Shared._WG.AiCockpit;
using Content.Shared.Silicons.StationAi;

namespace Content.Shared.Interaction;

public abstract partial class SharedInteractionSystem
{
    /// <summary>Lets an AI hear why a click is about to do nothing.</summary>
    private void WgAiClicked(EntityUid user, EntityUid? target)
    {
        if (target is not { } clicked || !HasComp<StationAiHeldComponent>(user))
            return;

        var ev = new WGAiClickedEvent(clicked);
        RaiseLocalEvent(user, ref ev);
    }
}
