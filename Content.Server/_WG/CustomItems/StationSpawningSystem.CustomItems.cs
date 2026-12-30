using Content.Server._WG.CustomItems;
using Content.Shared._WG.CustomItems;
using Content.Shared.Preferences.Loadouts;

namespace Content.Server.Station.Systems;

public sealed partial class StationSpawningSystem
{
    [Dependency] private WGCustomItemSystem _wgCustomItems = default!;

    protected override void ApplyWGCustomText(EntityUid wearer, LoadoutPrototype proto, Loadout loadout)
    {
        if (loadout.WGNestedText is { } nested)
            _wgCustomItems.ApplyNested(wearer, WgSpawned, nested);

        if (loadout is { WGCustomName: null, WGCustomDescription: null }
            || WGCustomItemRules.ItemOf(proto, PrototypeManager, Factory) is not { } id)
            return;

        foreach (var item in WgSpawned)
        {
            if (TerminatingOrDeleted(item) || MetaData(item).EntityPrototype?.ID != id.Id)
                continue;

            _wgCustomItems.Apply(wearer, item, loadout.WGCustomName, loadout.WGCustomDescription);
            return;
        }
    }
}
