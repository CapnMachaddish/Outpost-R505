namespace Content.Shared._WG.AdBeacon;

/// <summary>A machine that plays an advert for its ship or shop to ships that come into range.</summary>
[RegisterComponent]
public sealed partial class WGAdBeaconComponent : Component
{
    /// <summary>The advert, as plain text.</summary>
    [DataField]
    public string Text = string.Empty;

    /// <summary>Metres the advert reaches ships, never less than <c>wg.ad_beacon.ship_range</c>.</summary>
    [DataField]
    public float ShipRange;

    /// <summary>Whether the advert carries the ship's name and coordinates.</summary>
    [DataField]
    public bool ShowShip;

    /// <summary>Whether the beacon is switched on. Set it through <c>WGAdBeaconSystem.TrySetEnabled</c>.</summary>
    [DataField]
    public bool Enabled;

    /// <summary>Saves taken from windows, for <see cref="WGAdBeaconState.Saves"/>.</summary>
    public int Saves;
}
