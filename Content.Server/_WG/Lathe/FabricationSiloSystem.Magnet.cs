using Content.Server._WG.MachineMagnet;
using Content.Shared._WG.Lathe;

namespace Content.Server._WG.Lathe;

/// <summary>Stores the parts a parts silo's magnet reaches.</summary>
public sealed partial class FabricationSiloSystem
{
    [Dependency] private WGMachineMagnetSystem _magnet = default!;

    private void InitializeMagnet()
    {
        SubscribeLocalEvent<FabricationSiloComponent, WGMachineMagnetPullEvent>(OnMagnetPull);
    }

    private void OnMagnetPull(Entity<FabricationSiloComponent> ent, ref WGMachineMagnetPullEvent args)
    {
        args.Full = IsPartsFull(ent);
        args.Taken = !args.Full && TryStorePart(ent, args.Item);
    }
}
