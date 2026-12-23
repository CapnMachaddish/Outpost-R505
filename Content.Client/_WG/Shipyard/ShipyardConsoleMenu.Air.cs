using Content.Shared._WG.Shipyard;

namespace Content.Client._NF.Shipyard.UI;

/// <summary>The shipyard menu's choice of cold, normal or warm air for the next ship bought.</summary>
public sealed partial class ShipyardConsoleMenu
{
    /// <summary>The air picked; normal each time the menu opens.</summary>
    public WGShipAir WgAir { get; private set; }

    private void WgInitAir()
    {
        AirChoice.AddItem(Loc.GetString("wg-shipyard-air-normal"), (int) WGShipAir.Normal);
        AirChoice.AddItem(Loc.GetString("wg-shipyard-air-cold"), (int) WGShipAir.Cold);
        AirChoice.AddItem(Loc.GetString("wg-shipyard-air-warm"), (int) WGShipAir.Warm);
        AirChoice.OnItemSelected += args =>
        {
            AirChoice.SelectId(args.Id);
            WgAir = (WGShipAir) args.Id;
        };
    }
}
