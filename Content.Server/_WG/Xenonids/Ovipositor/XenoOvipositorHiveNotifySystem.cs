using Content.Server._WG.Xenonids.Announce;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Egg;

namespace Content.Server._WG.Xenonids.Ovipositor;

public sealed partial class XenoOvipositorHiveNotifySystem : EntitySystem
{
    [Dependency] private XenoAnnounceSystem _xenoAnnounce = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenoComponent, XenoOvipositorChangedEvent>(OnQueenChangedOvi);
    }

    private void OnQueenChangedOvi(Entity<XenoComponent> queen, ref XenoOvipositorChangedEvent args)
    {
        var message = args.Attached
            ? "rmc-xeno-queen-attach-ovipositor"
            : "rmc-xeno-queen-shed-ovipositor";

        _xenoAnnounce.AnnounceSameHive(queen.Owner, Loc.GetString(message));
    }
}
