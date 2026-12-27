using System.Numerics;
using Content.Shared.CartridgeLoader;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Contracts;

[Serializable, NetSerializable]
public enum WGContractBoardUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum WGContractStatus : byte
{
    Offered,
    Active,
    Completed,
    Failed,
    Abandoned,

    /// <summary>Called off through no fault of the holder; the deposit was returned.</summary>
    Void,
}

/// <summary>One contract as the board and PDA show it.</summary>
[Serializable, NetSerializable]
public sealed class WGContractView
{
    public int Id;
    public string Title = string.Empty;
    public string Briefing = string.Empty;
    public string Contractor = string.Empty;
    public Color ContractorColor = Color.White;
    public WGContractCategory Category;
    public int Tier;
    public int Reward;
    public int Deposit;
    public WGContractStatus Status;

    /// <summary>Time allowed once accepted.</summary>
    public TimeSpan Duration;

    /// <summary>When an accepted contract runs out, or when an offer leaves the board.</summary>
    public TimeSpan? Deadline;

    public WGContractSite Site;

    /// <summary>Where to go, in words.</summary>
    public string Location = string.Empty;

    /// <summary>World coordinates of the target, for a contract in open space.</summary>
    public Vector2? Coordinates;

    /// <summary>For work on foot and cargo not picked up yet: which way the target or the cargo lies from the viewer, in words.</summary>
    public string? Bearing;

    public List<WGContractObjectiveView> Objectives = new();

    /// <summary>Why it cannot be accepted, if it cannot.</summary>
    public string? Locked;

    /// <summary>For a finished ship combat contract: the pay the viewer may still hand back, and the repairs it buys. 0 for none.</summary>
    public int RepairPay;
    public int RepairValue;

    /// <summary>Who holds it, for a contract a crewmate took.</summary>
    public string? Holder;

    /// <summary>Whether the viewer holds it and so may abandon it.</summary>
    public bool Mine;

    /// <summary>One of Rook's jobs, which one signature takes for the whole crew, heat included.</summary>
    public bool Ledger;

    /// <summary>Standing it costs with other contractors, in words.</summary>
    public List<string> Harms = new();

    /// <summary>Faction credits it pays besides thalers, in words.</summary>
    public string? Credits;

    /// <summary>Crew members in the round needed to take it.</summary>
    public int MinCrew = 1;

    /// <summary>What extra crewmates add to the pay, in words.</summary>
    public string? CrewBonus;

    /// <summary>What the viewer's crew would be paid, and each member's share, in words.</summary>
    public string? Share;

    /// <summary>Who the work is for: the contractor and the faction or company behind it.</summary>
    public string Employer = string.Empty;

    /// <summary>Items the taker must carry, in words.</summary>
    public List<string> Requires = new();

    /// <summary>The story this is a chapter of, its number from 1 and how many the story has; null outside a story.</summary>
    public string? Story;
    public int Chapter;
    public int Chapters;

    /// <summary>Where the work lies on the sector map, for the board's map; null for work with no place to show.</summary>
    public WGContractMapView? Map;

    /// <summary>What each member of the crew it is shown for is paid, how many share it, and the whole pool.</summary>
    public int PayEach;
    public int PayCrew = 1;
    public int PayPool;

    /// <summary>The hazard pay of the world the work is on, which its reward includes; 1 off the worlds.</summary>
    public float Hazard = 1f;

    /// <summary>What the viewer's rank with its contractor adds: more pay, a waived deposit; null when nothing.</summary>
    public string? Perk;

    /// <summary>Extra pay offered for doing it well, and once it is under way how each stands.</summary>
    public List<WGContractBonusView> Bonuses = new();

    /// <summary>Whether something may change once it is under way, paying extra if it does.</summary>
    public bool Twist;

    /// <summary>What did change, once a complication has fired.</summary>
    public string? TwistNote;

    /// <summary>Who would take the delivery instead, for how much more, and what it costs with the client, in words.</summary>
    public string? Rival;

    /// <summary>How the target is being found, while sightings narrow it down rather than a waypoint pinning it.</summary>
    public string? Clues;

    /// <summary>A staged contract's stages in order, and the one under way, from 0.</summary>
    public List<WGContractStageView> Stages = new();
    public int Stage;

    /// <summary>A sector goal's progress, 0 to 100; null for any other contract.</summary>
    public int? Goal;

    /// <summary>Favours the viewer holds with its contractor, to spend on it.</summary>
    public int Favours;

    /// <summary>
    /// Whether it is held for the viewer or their crew for a few minutes: a chain's next step, a private lead, or an offer
    /// a favour or call-in keeps for them. Listed first and past every filter.
    /// </summary>
    public bool Reserved;

    /// <summary>Whether a favour may not swap it, as for an admin's event offer.</summary>
    public bool NoSwap;

    /// <summary>Until when a favour holds the offer for the viewer alone; null when it holds it for no one, or for someone else.</summary>
    public TimeSpan? HeldUntil;

    /// <summary>Whether a favour has already added time to it.</summary>
    public bool Extended;

    /// <summary>Whether it needs no ship: work on foot where the viewer stands.</summary>
    public bool OnFoot;

    /// <summary>Whether its contractor is short of hands this shift, so finishing it earns a discount at its station.</summary>
    public bool ShortHanded;
}

/// <summary>Where a contract's work lies, as the board's map draws it, in world coordinates on the sector map.</summary>
[Serializable, NetSerializable]
public sealed class WGContractMapView
{
    /// <summary>The middle of the circle a space site will be picked in, or of the world planetside work is on.</summary>
    public Vector2? Centre;

    /// <summary>The circle's radius in metres; zero for a world, which the map draws at its own size.</summary>
    public float Radius;

    /// <summary>The stations a run goes through, in order from where its cargo starts.</summary>
    public List<Vector2> Route = new();

    /// <summary>The world planetside work is on, by name.</summary>
    public string? World;

    /// <summary>Whether that work is in the world's cavern rather than on its surface.</summary>
    public bool Cavern;

    /// <summary>The Lattice band the work lies in, by name.</summary>
    public string? Band;
}

/// <summary>What the board's map draws behind the offers: the Lattice bands, the worlds and the contractors' stations.</summary>
[Serializable, NetSerializable]
public sealed class WGContractMapContext
{
    /// <summary>The bands from the centre out, each from its inner edge to the next one's.</summary>
    public List<WGContractMapBand> Bands = new();

    public List<WGContractMapWorld> Worlds = new();

    public List<WGContractMapStation> Stations = new();

    /// <summary>The Lattice's primary anchors, and how many of them still stand.</summary>
    public int Anchors;
    public int AnchorsStanding;

    /// <summary>Where each primary anchor stands, and whether it still does.</summary>
    public List<Vector2> AnchorPoints = new();
    public List<bool> AnchorAlive = new();

    /// <summary>The field the bands are traced from: anchors and strengths, edge thresholds and reach.</summary>
    public List<Vector2> FieldAnchors = new();
    public List<float> FieldStrengths = new();
    public List<float> Thresholds = new();
    public float Reach;

    /// <summary>The sector's map; a viewer elsewhere (a world, a pocket, FTL) is not drawn on the chart.</summary>
    public NetEntity? Sector;
}

/// <summary>A Lattice band: its name and inner edge, in metres from the centre, for an intact Lattice.</summary>
[Serializable, NetSerializable]
public sealed record WGContractMapBand(string Name, float Inner)
{
    /// <summary>Whether the viewer may work the band: null while no clearances are kept, so every band is open.</summary>
    public bool? Cleared;

    /// <summary>Whether names garble out there, as they do in the Coda.</summary>
    public bool Garbled;
}

/// <summary>A world of the sector: its name, where it lies, its radius in Earth's, its hazard pay and whether it is closed.</summary>
[Serializable, NetSerializable]
public sealed record WGContractMapWorld(string Name, Vector2 Position, float Radius, float Hazard, bool Quarantined);

/// <summary>A station contractors call home, in the colour of the first of them; <c>Board</c> for the public board's.</summary>
[Serializable, NetSerializable]
public sealed record WGContractMapStation(string Name, Color Color, Vector2 Position, bool Board);

/// <summary>A story on the Stories tab: its chapters and how far the viewer is through them.</summary>
[Serializable, NetSerializable]
public sealed record WGContractStoryView(string Name, string Contractor, Color Color, string Description, string Ending,
    List<WGContractChapterView> Chapters, int Done)
{
    /// <summary>Whether it is offered to newcomers, so the board shows it as their first steps.</summary>
    public bool Newcomer;

    /// <summary>The picture on its banner, if it has one.</summary>
    public WGContractStoryArt? Art;

    /// <summary>Whether it is a sector event for everyone, with how far the current chapter is, in words.</summary>
    public bool Sector;
    public string? Progress;
}

/// <summary>A chapter on the Stories tab, with its debrief once it is done.</summary>
[Serializable, NetSerializable]
public sealed record WGContractChapterView(string Title, string? Debrief);

[Serializable, NetSerializable]
public sealed record WGContractObjectiveView(string Text, bool Done);

/// <summary>Standing with one contractor.</summary>
[Serializable, NetSerializable]
public sealed record WGContractStandingView(string Contractor, string Description, Color Color, string Rank, int Points,
    int RankFrom, int? NextRankAt, bool Present)
{
    /// <summary>What the rank opens, as short lines.</summary>
    public List<string> Perks = new();

    /// <summary>The next rank and what it adds, or null at the top.</summary>
    public string? Next;

    /// <summary>The latest changes this shift, newest first.</summary>
    public List<WGContractStandingChange> Ledger = new();

    /// <summary>The contractor's prototype id, for calling in a favour with it.</summary>
    public string Id = string.Empty;

    /// <summary>Favours the viewer holds with it, and the most they may.</summary>
    public int Favours;
    public int MaxFavours;

    /// <summary>The viewer's run of jobs for it this shift and what it adds, in words; null with none.</summary>
    public string? Streak;

    /// <summary>What bad standing costs at its station, in words; null when nothing.</summary>
    public string? Warning;

    /// <summary>Contractors it would put in a word with, by id.</summary>
    public List<string> Words = new();
}

/// <summary>A call-in on the Favours tab: costs, rank, limit and why it's locked.</summary>
[Serializable, NetSerializable]
public sealed record WGContractCallInView(string Id, string Contractor, string Name, string Description, int Favours, int Standing,
    string? Locked, int Used, int PerShift)
{
    /// <summary>The rank it needs, or null when anyone may ask.</summary>
    public string? Rank;

    /// <summary>Thalers it costs the viewer, their rank's discount taken off; 0 when it costs none.</summary>
    public int Thalers;
}

/// <summary>One change to standing and why.</summary>
[Serializable, NetSerializable]
public sealed record WGContractStandingChange(int Points, string Reason);

/// <summary>Everything the board shows one player.</summary>
[Serializable, NetSerializable]
public sealed class WGContractBoardState
{
    /// <summary>Private Customs report for the current reader.</summary>
    public string? Customs;

    public List<WGContractView> Offers = new();
    public List<WGContractView> Active = new();
    public List<WGContractView> History = new();
    public List<WGContractStandingView> Standing = new();

    /// <summary>The stories the viewer's character has started or may start.</summary>
    public List<WGContractStoryView> Stories = new();

    /// <summary>What each contractor will do for the viewer on the Favours tab.</summary>
    public List<WGContractCallInView> CallIns = new();

    /// <summary>The contractor short of hands this shift and what working for it earns, in words; null with none.</summary>
    public string? ShortHanded;

    /// <summary>The station holding a sale day this shift, in words; null with none.</summary>
    public string? SaleDay;

    /// <summary>The bands, worlds and stations the map view draws behind the offers.</summary>
    public WGContractMapContext? Map;

    /// <summary>The station the board being read stands on; null in the Contracts app.</summary>
    public string? Location;

    /// <summary>The viewer's character, and their best standing rank with any contractor.</summary>
    public string? Character;
    public string? Rank;

    /// <summary>Contracts the viewer's crew may hold at once, by its size.</summary>
    public int MaxActive;

    /// <summary>Members of the viewer's crew in the round, 1 outside a crew.</summary>
    public int CrewSize = 1;

    /// <summary>Crew members needed for the next contract slot.</summary>
    public int NextSlotAt;

    /// <summary>Pay owed to the player that could not be paid when it was earned.</summary>
    public int Owed;

    /// <summary>False when the viewer has no character to hold contracts, such as a ghost.</summary>
    public bool CanHold;
}

/// <summary>The board's state for one viewer, sent to them alone since it holds their own contracts.</summary>
[Serializable, NetSerializable]
public sealed class WGContractBoardStateMessage(WGContractBoardState state) : BoundUserInterfaceMessage
{
    public readonly WGContractBoardState State = state;
}

/// <summary>Sent by the window once it is open, so its first state cannot arrive before it does.</summary>
[Serializable, NetSerializable]
public sealed class WGContractRefreshMessage : BoundUserInterfaceMessage;

/// <summary>Requests the buyer's own standing when the Grail window opens.</summary>
[Serializable, NetSerializable]
public sealed class WGRookHullRequest : BoundUserInterfaceMessage;

/// <summary>Private progress and locked vessels for one shipyard viewer.</summary>
[Serializable, NetSerializable]
public sealed class WGRookHullState : BoundUserInterfaceMessage
{
    public readonly Dictionary<string, string> Progress = new();
    public readonly HashSet<string> Locked = new();
}

[Serializable, NetSerializable]
public sealed class WGContractAcceptMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}

[Serializable, NetSerializable]
public sealed class WGContractAbandonMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}

/// <summary>What a favour with a contractor can be spent on.</summary>
[Serializable, NetSerializable]
public enum WGContractFavour : byte
{
    /// <summary>Swaps one of its offers for a new one.</summary>
    Reroll,

    /// <summary>Holds one of its offers for the caller alone for a while.</summary>
    Hold,

    /// <summary>Adds time to one of its live contracts.</summary>
    Extend,

    /// <summary>Ends one of its live contracts with no standing lost and the deposit back.</summary>
    LetOff,

    /// <summary>Turns into standing with another contractor.</summary>
    Word,

    /// <summary>Not a favour, and costs none: hands a finished contract's pay back for repairs.</summary>
    Repairs,
}

/// <summary>Spends a favour on a contract by <c>Id</c>, or a <see cref="WGContractFavour.Word"/> from <c>Contractor</c> to <c>Target</c>.</summary>
[Serializable, NetSerializable]
public sealed class WGContractFavourMessage(WGContractFavour favour, int id, string? contractor = null, string? target = null) : BoundUserInterfaceMessage
{
    public readonly WGContractFavour Favour = favour;
    public readonly int Id = id;
    public readonly string? Contractor = contractor;
    public readonly string? Target = target;
}

/// <summary>The Contracts PDA app's state: every board's offers the holder may take, their contracts, history and standing.</summary>
[Serializable, NetSerializable]
public sealed class WGContractCartridgeUiState(int sequence) : BoundUserInterfaceState
{
    public readonly int Sequence = sequence;
}

/// <summary>Private PDA content matched to a single loader refresh, in either network arrival order.</summary>
[Serializable, NetSerializable]
public sealed class WGContractPrivateState(int sequence, WGContractBoardState state) : EntityEventArgs
{
    public readonly int Sequence = sequence;
    public readonly WGContractBoardState State = state;
}

[Serializable, NetSerializable]
public sealed class WGContractCartridgeAbandonMessage(int id) : CartridgeMessageEvent
{
    public readonly int Id = id;
}

/// <summary>Asks a contractor for something on the Favours tab, by its <see cref="WGContractCallInPrototype"/> id.</summary>
[Serializable, NetSerializable]
public sealed class WGContractCallInMessage(string id) : BoundUserInterfaceMessage
{
    public readonly string Id = id;
}

/// <summary>Asks for a call-in from the PDA, as <see cref="WGContractCallInMessage"/>.</summary>
[Serializable, NetSerializable]
public sealed class WGContractCartridgeCallInMessage(string id) : CartridgeMessageEvent
{
    public readonly string Id = id;
}

/// <summary>Spends a favour from the PDA, as <see cref="WGContractFavourMessage"/>.</summary>
[Serializable, NetSerializable]
public sealed class WGContractCartridgeFavourMessage(WGContractFavour favour, int id, string? contractor = null, string? target = null) : CartridgeMessageEvent
{
    public readonly WGContractFavour Favour = favour;
    public readonly int Id = id;
    public readonly string? Contractor = contractor;
    public readonly string? Target = target;
}

/// <summary>Takes an offer from the PDA; its cargo is left at the nearest board its contractor posts on.</summary>
[Serializable, NetSerializable]
public sealed class WGContractCartridgeAcceptMessage(int id) : CartridgeMessageEvent
{
    public readonly int Id = id;
}
