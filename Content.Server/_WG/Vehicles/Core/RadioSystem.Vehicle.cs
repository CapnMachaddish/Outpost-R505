using Content.Shared._WG.Vehicles.Core;

namespace Content.Server.Radio.EntitySystems;

public sealed partial class RadioSystem
{
    /// <summary>Where a radio sends and hears from: the vehicle whose cabin it is in, else the radio itself.</summary>
    private EntityUid WgRadioOrigin(EntityUid radio)
    {
        return Transform(radio).MapUid is { } map
               && TryComp<VehicleInteriorLinkComponent>(map, out var link)
               && !TerminatingOrDeleted(link.Vehicle)
            ? link.Vehicle
            : radio;
    }
}
