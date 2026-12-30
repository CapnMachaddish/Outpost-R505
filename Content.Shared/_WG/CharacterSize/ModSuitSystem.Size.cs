using Content.Shared._WG.Modsuits.Components;

namespace Content.Shared._WG.Modsuits.Systems;

public sealed partial class ModSuitSystem
{
    /// <summary>Only a deployed, powered suit takes the strain off its wearer.</summary>
    public bool SupportsLoad(EntityUid wearer)
    {
        return _inventory.TryGetSlotEntity(wearer, "back", out var back)
            && TryComp<ModSuitComponent>(back, out var suit)
            && suit.State == ModSuitState.Active && suit.Powered;
    }
}
