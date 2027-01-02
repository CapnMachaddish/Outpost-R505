using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Administration;
using Content.Shared.Eui;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden.Panel;

/// <summary>Names the Wolfden panel's command knows.</summary>
public static class WGDenPanelCommands
{
    public const string Panel = "wolfden";

    /// <summary>The zone the admin is in.</summary>
    public const string Here = "here";
    public const string Hub = "hub";
    public const string People = "people";
    public const string Server = "server";
}

/// <summary>Server to window: whether there is a Wolfden here, what the viewer may do, and what there is to pick from.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelSetupMessage : EuiMessageBase
{
    public bool Enabled;
    public AdminFlags Flags;
    public List<WGDenChoice> Forms = new();
    public List<WGDenChoice> Folks = new();
    public List<WGDenChoice> Events = new();
    public List<WGDenChoice> Weathers = new();
}

/// <summary>Server to window: come to the front on this page.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelShowMessage(WGDenPanelPage page) : EuiMessageBase
{
    public readonly WGDenPanelPage Page = page;
}

/// <summary>Server to window: the zones, or only the rows that changed and the zones that are gone.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelZonesMessage(bool full, List<WGDenZoneRow> rows, List<Guid> gone) : EuiMessageBase
{
    public readonly bool Full = full;
    public readonly List<WGDenZoneRow> Rows = rows;
    public readonly List<Guid> Gone = gone;
}

/// <summary>Server to window: the zone that is open. Null for none, also when it is gone.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelZoneMessage(WGDenZoneDetail? zone) : EuiMessageBase
{
    public readonly WGDenZoneDetail? Zone = zone;
}

/// <summary>Server to window: the players, or only the rows that changed and the players who are gone.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelPeopleMessage(bool full, List<WGDenPersonRow> rows, List<NetUserId> gone) : EuiMessageBase
{
    public readonly bool Full = full;
    public readonly List<WGDenPersonRow> Rows = rows;
    public readonly List<NetUserId> Gone = gone;
}

[Serializable, NetSerializable]
public sealed class WGDenPanelLoadMessage(WGDenLoadRow load) : EuiMessageBase
{
    public readonly WGDenLoadRow Load = load;
}

[Serializable, NetSerializable]
public sealed class WGDenPanelServerMessage(WGDenServerDetail server) : EuiMessageBase
{
    public readonly WGDenServerDetail Server = server;
}

/// <summary>Server to window: how the last action went.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelResultMessage(bool done, string text) : EuiMessageBase
{
    public readonly bool Done = done;
    public readonly string Text = text;
}

/// <summary>Server to window: the files a zone could go back to, oldest first. The last in use is named.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelFilesMessage(Guid zone, List<string> files, string used) : EuiMessageBase
{
    public readonly Guid Zone = zone;
    public readonly List<string> Files = files;
    public readonly string Used = used;
}

/// <summary>Server to window: the plan of a hub that isn't built.</summary>
/// <param name="runs">Pairs of a colour, by its place in the list, and for how many squares it goes on, row by row from the top left.</param>
[Serializable, NetSerializable]
public sealed class WGDenPanelPlanMessage(string name, string form, string folk, int number, int width, byte[] runs, List<WGDenPlanColour> colours) : EuiMessageBase
{
    public readonly string Name = name;
    public readonly string Form = form;
    public readonly string Folk = folk;
    public readonly int Number = number;
    public readonly int Width = width;
    public readonly byte[] Runs = runs;
    public readonly List<WGDenPlanColour> Colours = colours;
}

/// <summary>Window to server: another page is open.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelPageMessage(WGDenPanelPage page) : EuiMessageBase
{
    public readonly WGDenPanelPage Page = page;
}

/// <summary>Window to server: open a zone, or none.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelSelectMessage(Guid? zone) : EuiMessageBase
{
    public readonly Guid? Zone = zone;
}

/// <summary>Window to server: show what is on a shop's shelves, or close them.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelShelvesMessage(NetEntity? keeper) : EuiMessageBase
{
    public readonly NetEntity? Keeper = keeper;
}

/// <summary>Window to server: which files there are of a zone.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelFilesRequest(Guid zone) : EuiMessageBase
{
    public readonly Guid Zone = zone;
}

/// <summary>Window to server: do this. Which of the fields count depends on the action; all of them are untrusted.</summary>
[Serializable, NetSerializable]
public sealed class WGDenPanelWish(WGDenPanelAction action) : EuiMessageBase
{
    public readonly WGDenPanelAction Action = action;

    /// <summary>The zone it is about. Null for an event means everywhere somebody is.</summary>
    public Guid? Zone;

    /// <summary>The player, the member of a home, or for <see cref="WGDenPanelAction.ForgetEvent"/> what was planned.</summary>
    public Guid Who;
    public NetEntity Keeper;

    /// <summary>What was typed: a name, a cause, words, or the name of a file.</summary>
    public string Text = string.Empty;

    /// <summary>What was picked, such as an event or a form. Empty leaves it open.</summary>
    public string Choice = string.Empty;

    /// <summary>A second thing that was picked: who lives in a hub.</summary>
    public string Folk = string.Empty;

    /// <summary>A hub's number, or a door or rank as its number.</summary>
    public int Number;
    public float Strength;

    /// <summary>0 is now, or for good.</summary>
    public float Minutes;
    public WGDenHomeAction Home;

    /// <summary>The viewer read the warning and pressed again.</summary>
    public bool Confirmed;
}
