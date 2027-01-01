namespace Content.Server._WG.AdBeacon;

/// <summary>Delivers adverts to ships.</summary>
public interface IWGAdChannel
{
    /// <summary>Whether anyone flying the ship would see an advert now. Asked before payment is taken.</summary>
    bool Reaches(EntityUid ship);

    /// <summary>Shows the ship an advert that has been paid for.</summary>
    void Deliver(WGAdvert advert, EntityUid ship);
}

/// <summary>An advert as handed to a channel, with the grid its beacon stands on.</summary>
public readonly record struct WGAdvert(EntityUid Ship, EntityUid Beacon, string Text, bool ShowShip);
