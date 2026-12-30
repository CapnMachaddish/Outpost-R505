using System.Numerics;
using Content.Shared._WG.GhostEvents;
using Content.Shared.StatusIcon;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Ghost;

/// <summary>
/// Sections of the ghost orbit menu, in display order.
/// </summary>
[Serializable, NetSerializable]
public enum GhostOrbitCategory : byte
{
    Interest,
    Critical,
    Alive,
    Xenonid,
    Disconnected,
    Dead,
    Ghost,

    /// <summary>A station, a wreck, a world or an anchor: one entry, whatever warp points it has.</summary>
    Place,

    /// <summary>A named warp point in a <see cref="Place"/>.</summary>
    Location,

    /// <summary>A site on the ground of a world.</summary>
    PlanetPoi,

    /// <summary>A thing with a warp of its own, such as a vehicle or the nuclear disk.</summary>
    Object,
    Ship,
    Npc,
}

/// <summary>
/// One thing a ghost can orbit.
/// </summary>
[Serializable, NetSerializable]
public record struct GhostOrbitTarget
{
    public NetEntity Entity;
    public string Name;
    public GhostOrbitCategory Category;

    /// <summary>Job name, or what kind of point of interest this is.</summary>
    public string? Detail;

    /// <summary>Prototype the client draws an icon from when there is no job icon.</summary>
    public string? Prototype;

    public ProtoId<JobIconPrototype>? JobIcon;

    /// <summary>The company rank whose custom job icon replaces <see cref="JobIcon"/>, or 0.</summary>
    public int CompanyRank;

    /// <summary>The player-run company on the target's ID and its tag, as anybody reads them by examining it. Null for none.</summary>
    public string? Company;
    public string? CompanyTag;

    /// <summary>Damage as a fraction of the dead threshold, 0 to 1. Null when the target has no health.</summary>
    public float? Damage;

    /// <summary>Ghosts currently following the target, admins excluded for non-admin viewers.</summary>
    public int Followers;

    /// <summary>Player mind with no client attached (SSD or catatonic).</summary>
    public bool Disconnected;

    /// <summary>Only listed because the viewer is an admin (admin warp points, admin ghosts).</summary>
    public bool AdminOnly;

    /// <summary>Rank among the crew or the xenonids, lowest first. Nothing else uses it.</summary>
    public int Order;

    /// <summary>The faction of a player or ship, by its company's family, or null for none.</summary>
    public string? Faction;

    /// <summary>The faction's own colour, for its mark.</summary>
    public Color? FactionColor;

    /// <summary>A few letters for the faction, shown with its colour.</summary>
    public string? FactionTag;

    /// <summary>Where the target is: the sector, a world, or in transit.</summary>
    public string? Place;

    /// <summary>Sort rank of <see cref="Place"/>: the sector first, then worlds, then transit and the rest.</summary>
    public int PlaceOrder;

    /// <summary>
    /// The ship or place it is aboard, by grid; its own grid for a ship or a place. Invalid for anything afloat or on a
    /// planet's ground. Every hull named here is a target of its own.
    /// </summary>
    public NetEntity Hull;

    /// <summary>The section of the Places tab a place or an object is in.</summary>
    public ProtoId<WGGhostPlacesPrototype>? Section;

    /// <summary>The map it is on and where on it, to the metre, so the client can tell what is near.</summary>
    public MapId Map;
    public Vector2 Position;

    /// <summary>For a planet, how many people are at each of its layers. Null for anything else.</summary>
    public GhostPlanetPeople? Planet;

    /// <summary>How whole a ship is, 0 to 1, or null when nobody has worked it out.</summary>
    public float? Condition;

    /// <summary>A ship's owner as its deed names them.</summary>
    public string? OwnerName;

    /// <summary>
    /// A ship's owner among the listed targets, or invalid. Admins get whoever plays on the owner's account; everybody
    /// else only a listed character with the name on the deed, since the account would tie two characters together.
    /// </summary>
    public NetEntity Owner;

    /// <summary>How pressing a live event is. Only live events use it.</summary>
    public WGLiveEventUrgency Urgency;

    /// <summary>What sort of thing a live event is.</summary>
    public WGLiveEventKind Kind;

    /// <summary>The live event's key, the same while it lives.</summary>
    public string? EventKey;

    /// <summary>How much a live event is worth watching, for the auto-observer.</summary>
    public float Interest;

    /// <summary>When a live event began, in game time.</summary>
    public TimeSpan? StartedAt;

    /// <summary>The account playing the target, or owning a ship. Only in an admin's list.</summary>
    public string? Username;

    /// <summary>That account's playtime. Only in an admin's list.</summary>
    public TimeSpan? Playtime;

    /// <summary>What the character has in the bank, in thalers. Only in an admin's list.</summary>
    public int? Balance;

    /// <summary>Whether the player is an antagonist. Only in an admin's list.</summary>
    public bool Antagonist;
}

/// <summary>Where a ghost can be at a planet.</summary>
[Serializable, NetSerializable]
public enum GhostPlanetLayer : byte
{
    /// <summary>Around the planet's body on the sector map.</summary>
    Space,

    /// <summary>The top layer of the planet's own map.</summary>
    Orbit,

    /// <summary>The ground, with the air over it and the caves under it.</summary>
    Planetside,
}

/// <summary>How many people are at each layer of a planet.</summary>
[Serializable, NetSerializable]
public record struct GhostPlanetPeople
{
    /// <summary>Whether the viewer may go to the planet's own map. Only an admin may, and only an admin is told of who is there.</summary>
    public bool Surface;
    public int Space;
    public int Orbit;
    public int Planetside;

    public readonly int At(GhostPlanetLayer layer)
    {
        return layer switch
        {
            GhostPlanetLayer.Orbit => Orbit,
            GhostPlanetLayer.Planetside => Planetside,
            _ => Space,
        };
    }
}

/// <summary>
/// Client asks for everything it can orbit. Answered with <see cref="GhostOrbitTargetsEvent"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class GhostOrbitRequestEvent : EntityEventArgs
{
    /// <summary>List NPCs too. Without it the answer only counts them.</summary>
    public bool Npcs;
}

[Serializable, NetSerializable]
public sealed class GhostOrbitTargetsEvent(List<GhostOrbitTarget> targets, int burrowedLarva = 0) : EntityEventArgs
{
    public List<GhostOrbitTarget> Targets = targets;

    /// <summary>Burrowed larva waiting across all hives.</summary>
    public int BurrowedLarva = burrowedLarva;

    /// <summary>How many NPCs there are, listed or not.</summary>
    public int Npcs;

    /// <summary>Whether <see cref="Targets"/> has the NPCs in it.</summary>
    public bool NpcsListed;

    /// <summary>Whether this is an admin's list, with usernames and the rest.</summary>
    public bool Admin;

    /// <summary>The notices of the last few minutes whose source is still there, oldest first.</summary>
    public List<GhostNoticeEvent> Notices = new();
}

/// <summary>
/// Client asks to orbit a target. Anything that moves is followed; fixed warp points are teleported to.
/// </summary>
[Serializable, NetSerializable]
public sealed class GhostOrbitWarpEvent(NetEntity target) : EntityEventArgs
{
    public NetEntity Target = target;
}

/// <summary>Client asks to go to a layer of a planet. Its own map is for admins only.</summary>
[Serializable, NetSerializable]
public sealed class GhostOrbitLayerEvent(NetEntity planet, GhostPlanetLayer layer) : EntityEventArgs
{
    public NetEntity Planet = planet;
    public GhostPlanetLayer Layer = layer;
}

/// <summary>Tells a ghost's client that it was put down at a target that isn't followed, such as a planet's site or its ground.</summary>
[Serializable, NetSerializable]
public sealed class GhostOrbitArrivedEvent(NetEntity target) : EntityEventArgs
{
    public NetEntity Target = target;
}

/// <summary>Client asks about one target, for a menu folded up to its bar. Answered with <see cref="GhostOrbitWatchEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class GhostOrbitWatchRequestEvent(NetEntity target) : EntityEventArgs
{
    public NetEntity Target = target;
}

[Serializable, NetSerializable]
public sealed class GhostOrbitWatchEvent(NetEntity entity, GhostOrbitTarget? target, string? hull, bool admin) : EntityEventArgs
{
    public NetEntity Entity = entity;

    /// <summary>The target as the list would have it, or null when the viewer can't orbit it.</summary>
    public GhostOrbitTarget? Target = target;

    /// <summary>The name of the ship or site it is aboard.</summary>
    public string? Hull = hull;

    /// <summary>Whether <see cref="Target"/> comes from an admin's list.</summary>
    public bool Admin = admin;
}
