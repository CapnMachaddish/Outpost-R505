using Content.Shared.Buckle.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Vehicles.Core;

/// <summary>Refuses a chimera every vehicle seat that drives or works a gun; passenger seats stay open to it. <see cref="WGVehicleSeatCVars.RefuseChimeras"/> turns it off.</summary>
public sealed partial class WGChimeraSeatSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> ChimeraTag = "Chimera";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;

    public override void Initialize()
    {
        // Driver, weapons and port gun seats all raise this on themselves, and all of them have a strap.
        SubscribeLocalEvent<StrapComponent, VehicleSeatAttemptEvent>(OnSeatAttempt);
    }

    private void OnSeatAttempt(Entity<StrapComponent> ent, ref VehicleSeatAttemptEvent args)
    {
        if (args.Cancelled || !_tags.HasTag(args.Occupant, ChimeraTag) || !_cfg.GetCVar(WGVehicleSeatCVars.RefuseChimeras))
            return;

        args.Cancelled = true;
        if (!args.Popup)
            return;

        var message = args.User == args.Occupant
            ? Loc.GetString("wg-vehicle-seat-chimera")
            : Loc.GetString("wg-vehicle-seat-chimera-other", ("occupant", Identity.Entity(args.Occupant, EntityManager)));
        _popup.PopupClient(message, ent, args.User);
    }
}
