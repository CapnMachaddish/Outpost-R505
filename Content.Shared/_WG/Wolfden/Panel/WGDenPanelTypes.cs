using Content.Shared._WG.Wolfden.Homes;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden.Panel;

/// <summary>The pages of the Wolfden panel.</summary>
[Serializable, NetSerializable]
public enum WGDenPanelPage : byte
{
    Zones,
    People,
    Server,
}

[Serializable, NetSerializable]
public enum WGDenZoneKind : byte
{
    /// <summary>The hub there is.</summary>
    Hub,

    /// <summary>A hub that is being built, or one from before that still has people in it.</summary>
    OtherHub,
    Home,
    Wild,
}

/// <summary>Where a zone is in its life, as staff see it.</summary>
[Serializable, NetSerializable]
public enum WGDenZoneState : byte
{
    Asleep,
    Queued,
    Building,
    Awake,

    /// <summary>It stands still for a moment while it is saved.</summary>
    Saving,
    GoingToSleep,
    GoingAway,
}

/// <summary>One zone in the list. Compared by value, so only rows that changed are sent.</summary>
/// <param name="Players">Who is there and on the server.</param>
/// <param name="People">Everybody who is there, those who sleep there as well.</param>
/// <param name="Visited">For a home, when somebody last came there.</param>
[Serializable, NetSerializable]
public sealed record WGDenZoneRow(Guid Id, WGDenZoneKind Kind, WGDenZoneState State, string Name, string Owner, bool Shared, int Players, int People, bool Fault, DateTime? Visited);

/// <summary>How a player is in the world.</summary>
[Serializable, NetSerializable]
public enum WGDenBodyState : byte
{
    /// <summary>In the lobby, or waiting to be let in.</summary>
    None,
    Ghost,
    Body,
}

/// <summary>A zone somebody has to do with: its ID and what it is called.</summary>
[Serializable, NetSerializable]
public readonly record struct WGDenZoneLink(Guid Id, string Name);

/// <summary>One player in the list. Compared by value, as a zone is.</summary>
/// <param name="Head">Where the edge of the hub leads them.</param>
/// <param name="Thinks">What they hold a thought of, or empty.</param>
[Serializable, NetSerializable]
public sealed record WGDenPersonRow(NetUserId User, string Username, string Character, WGDenBodyState Body, WGDenZoneLink? Zone, WGDenZoneLink? Home, WGDenZoneLink? Shared, WGDenZoneLink? Head, string Thinks);

/// <summary>Somebody in the zone that is open.</summary>
[Serializable, NetSerializable]
public sealed record WGDenOccupant(NetEntity Body, string Name, string Username, bool Online);

/// <summary>What the last of one kind of work on a zone cost.</summary>
/// <param name="Phase">0 making it, 1 saving, 2 loading, 3 taking it out of memory.</param>
[Serializable, NetSerializable]
public sealed record WGDenZoneCost(byte Phase, int Ms, int Ticks, float Longest, int Megabytes);

/// <summary>Something that will happen.</summary>
/// <param name="Minutes">Until then.</param>
/// <param name="Missed">Its time came and it could not begin.</param>
[Serializable, NetSerializable]
public sealed record WGDenPlannedRow(Guid Id, string Event, string Where, int Minutes, bool Missed);

/// <summary>Why the stone stirs.</summary>
/// <param name="Minutes">Until it ends, or null for when somebody takes it away.</param>
[Serializable, NetSerializable]
public sealed record WGDenCauseRow(string Name, float Strength, int? Minutes);

/// <summary>Whose home the open zone is and what it is like.</summary>
[Serializable, NetSerializable]
public sealed class WGDenHomeDetail
{
    public Guid Owner;
    public string OwnerName = string.Empty;
    public bool Shared;
    public string Name = string.Empty;
    public WGDenDoor Door;
    public string Code = string.Empty;
    public List<WGDenPerson> Members = new();
    public List<WGDenPerson> Asked = new();
    public List<WGDenPerson> Invited = new();

    public string Shape = string.Empty;
    public int Resets;
    public DateTime Visited;

    /// <summary>When new land is due, or null where that is turned off or nobody has come home since it was turned on.</summary>
    public DateTime? Due;

    /// <summary>Whether new land can be ordered.</summary>
    public bool CanRenew;
}

/// <summary>What the hub is made of, and its stone.</summary>
[Serializable, NetSerializable]
public sealed class WGDenHubDetail
{
    public string Form = string.Empty;
    public string Folk = string.Empty;
    public int Number;
    public int Season;

    /// <summary>What is being built to take its place, or empty.</summary>
    public string Next = string.Empty;
    public WGDenStoneMood Mood;
    public int Wear;
    public List<WGDenCauseRow> Causes = new();
}

/// <summary>Everything the panel shows about the open zone.</summary>
[Serializable, NetSerializable]
public sealed class WGDenZoneDetail
{
    public Guid Id;
    public WGDenZoneKind Kind;
    public WGDenZoneState State;
    public string Name = string.Empty;
    public string KindName = string.Empty;

    /// <summary>Whether all of it is saved. Of a hub only the people are, so it can't be put to sleep.</summary>
    public bool Kept;
    public int Seed;

    /// <summary>Tiles from one edge to the other.</summary>
    public int Size;
    public int Things;
    public string Fault = string.Empty;
    public DateTime? SavedAt;

    /// <summary>The name of the file that counts, or empty before the first save.</summary>
    public string File = string.Empty;
    public int Players;
    public int People;
    public List<WGDenOccupant> Occupants = new();
    public List<WGDenZoneCost> Costs = new();
    public WGDenHomeDetail? Home;
    public WGDenHubDetail? Hub;

    /// <summary>Minutes until something happens there by itself, or null if nothing will.</summary>
    public int? NextEvent;
    public List<string> Fitting = new();
    public List<WGDenPlannedRow> Planned = new();
}

/// <summary>How busy the server is, and what it holds back.</summary>
/// <param name="Step">0 nothing, 1 new homes, 2 new wild zones, 3 empty zones leave soon, 4 animals and events.</param>
/// <param name="Own">What it would hold back by itself.</param>
/// <param name="Asked">What the web panel has asked for.</param>
/// <param name="Strain">Milliseconds of a tick that staff add to try this out.</param>
[Serializable, NetSerializable]
public sealed record WGDenLoadRow(byte Step, byte Own, byte Asked, float TickMs, float? FreeGb, float Strain);

/// <summary>From what on a step counts. 0 turns either off.</summary>
[Serializable, NetSerializable]
public sealed record WGDenLimitRow(float TickMs, float FreeGb);

[Serializable, NetSerializable]
public sealed record WGDenKeeperRow(NetEntity Keeper, string Name, int Sorts, int Goods, string Wants, bool Buys);

[Serializable, NetSerializable]
public sealed record WGDenGoodsRow(string Name, int Left, int Price);

/// <summary>The Server page but for <see cref="WGDenLoadRow"/>, which changes all the time.</summary>
[Serializable, NetSerializable]
public sealed class WGDenServerDetail
{
    /// <summary>Whether zones can be made and loaded yet.</summary>
    public bool Ready;
    public int Awake;
    public int Asleep;
    public int Busy;
    public int Homes;
    public int Online;
    public List<WGDenLimitRow> Limits = new();

    /// <summary>The settings that say when things happen by themselves. 0 is never.</summary>
    public float EmptySeconds;
    public float SaveMinutes;
    public float EventMinutes;
    public float ResetHours;
    public List<WGDenPlannedRow> Planned = new();
    public List<WGDenKeeperRow> Keepers = new();

    /// <summary>Whose shelves are open, and what is on them.</summary>
    public NetEntity? Open;
    public List<WGDenGoodsRow> Goods = new();
}

/// <summary>Something to pick in a list.</summary>
[Serializable, NetSerializable]
public readonly record struct WGDenChoice(string Id, string Name);

/// <summary>A colour of a hub's plan, as <c>#rrggbb</c>, and what it stands for.</summary>
[Serializable, NetSerializable]
public readonly record struct WGDenPlanColour(string Name, string Colour);
