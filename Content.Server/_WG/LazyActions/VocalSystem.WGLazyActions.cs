using Content.Shared.Speech.Components;

namespace Content.Server.Speech.EntitySystems;

public sealed partial class VocalSystem
{
    /// <summary>Gives a body the scream action it was left without, if it was.</summary>
    public void WGGiveAction(EntityUid uid)
    {
        if (!TryComp(uid, out VocalComponent? component) || component.ScreamActionEntity != null)
            return;

        _actions.AddAction(uid, ref component.ScreamActionEntity, component.ScreamAction);
        Dirty(uid, component);
    }
}
