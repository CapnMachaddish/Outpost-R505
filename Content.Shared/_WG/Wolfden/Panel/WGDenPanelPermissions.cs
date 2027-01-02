using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Administration;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden.Panel;

/// <summary>Everything the Wolfden panel can do.</summary>
[Serializable, NetSerializable]
public enum WGDenPanelAction : byte
{
    // A zone.
    Jump,
    Wake,
    Sleep,
    Save,
    Empty,
    Rewind,
    Delete,

    // A home.
    /// <summary>What its owner could do themselves, see <see cref="WGDenPanelWish.Home"/>.</summary>
    ForOwner,
    GiveAway,
    NewLand,

    // The hub and its stone.
    BuildHub,
    PreviewHub,
    Stir,
    Calm,

    // Events, in one zone or everywhere somebody is.
    BeginEvent,
    EndEvents,
    ForgetEvent,
    Say,
    SetWeather,

    // A player.
    ToHub,
    ToHome,
    ToPlayer,
    MakeHome,

    // A shop.
    FillShelves,
    BuyAgain,
}

/// <summary>
/// The one table of what each action needs. The server checks it on every message and the window greys its buttons by it.
/// The flags are those of the commands <c>wgden</c>, <c>wgshard</c> and <c>wolfweather</c>.
/// </summary>
public static class WGDenPanelPermissions
{
    /// <summary>What opens the panel, and what every action needs.</summary>
    public const AdminFlags Base = AdminFlags.Server;

    private const AdminFlags Zones = Base | AdminFlags.Mapping;

    /// <param name="hub">Whether it is about the hub, which <c>wgden tp</c> leads to as well.</param>
    public static AdminFlags Required(WGDenPanelAction action, bool hub = false)
    {
        return action switch
        {
            WGDenPanelAction.Jump => hub ? Base : Zones,
            WGDenPanelAction.Wake or WGDenPanelAction.Sleep or WGDenPanelAction.Save or WGDenPanelAction.Empty or WGDenPanelAction.Rewind or WGDenPanelAction.Delete => Zones,
            WGDenPanelAction.SetWeather => Base | AdminFlags.Fun,
            _ => Base,
        };
    }

    public static bool Allowed(AdminFlags held, WGDenPanelAction action, bool hub = false)
    {
        var required = Required(action, hub);
        return (held & required) == required;
    }

    /// <summary>Whether an action can't be taken back, so that it has to be confirmed.</summary>
    public static bool Warns(WGDenPanelAction action, WGDenHomeAction home)
    {
        return action is WGDenPanelAction.Empty or WGDenPanelAction.Rewind or WGDenPanelAction.Delete or WGDenPanelAction.GiveAway or WGDenPanelAction.NewLand or WGDenPanelAction.BuildHub
               || action == WGDenPanelAction.ForOwner && home == WGDenHomeAction.Remove;
    }
}
