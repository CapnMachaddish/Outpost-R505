namespace Content.Client.VendingMachines.UI;

public sealed partial class VendingMachineItem
{
    /// <summary>Shows an entity the menu keeps instead of one spawned from the product's prototype.</summary>
    public void WgShowSample(EntityUid sample)
    {
        ItemPrototype.SetPrototype(null);
        ItemPrototype.SetEntity(sample);
    }
}
