using Robust.Shared.Serialization;

namespace Content.Shared._WG.Contracts;

/// <summary>What an admin asks of the contracts window.</summary>
[Serializable, NetSerializable]
public enum WGContractAdminAction : byte
{
    /// <summary>Only asks for the current state.</summary>
    Refresh,

    /// <summary>Sets a character's standing with a contractor to Value.</summary>
    SetStanding,

    /// <summary>Moves a character's standing with a contractor by Value.</summary>
    AddStanding,

    /// <summary>Sets how many favours a contractor owes a character to Value.</summary>
    SetFavours,

    /// <summary>Sets how many chapters of a story a character has finished to Value; a granted admin story at 0.</summary>
    SetStory,

    /// <summary>Posts an offer from Prototype, reserved for the picked character, with any request overrides.</summary>
    Post,

    /// <summary>Makes the contractor in Prototype the one short of hands this shift.</summary>
    ShortHanded,

    /// <summary>Gives the contractor in Prototype's station this shift's sale day.</summary>
    SaleDay,

    /// <summary>Starts the sector event in Prototype at chapter Value.</summary>
    StartSector,

    /// <summary>Moves the sector event in Prototype on to its next chapter now.</summary>
    AdvanceSector,

    /// <summary>Ends the sector event in Prototype.</summary>
    StopSector,

    /// <summary>Takes an offer, by id in Value, off the board.</summary>
    Withdraw,

    /// <summary>Reads a character who isn't in the round, by player name in Prototype and Character, into the list.</summary>
    LookUp,

    /// <summary>Takes a looked-up character off the list.</summary>
    Forget,
}

/// <summary>An admin's request from the contracts window. Every request is answered with the current state.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminRequest : EntityEventArgs
{
    public WGContractAdminAction Action;

    /// <summary>The character acted on, by player and name; empty for none.</summary>
    public Guid User;
    public string Character = string.Empty;

    /// <summary>The contractor acted on, for standing and favours.</summary>
    public string Contractor = string.Empty;

    /// <summary>The template, contractor, story or sector event acted on.</summary>
    public string Prototype = string.Empty;

    public int Value;

    /// <summary>An offer of the admin's own: blanks and zeros keep the template's.</summary>
    public string Title = string.Empty;
    public string Briefing = string.Empty;
    public int Reward;
    public int Minutes;
    public int Copies = 1;
}

/// <summary>Sent to an admin's client to open the contracts window, from the wg_contracts command.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminOpenEvent : EntityEventArgs;

/// <summary>The contracts window's state: characters in the round, what can be posted, and the shift's events.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminState : EntityEventArgs
{
    public List<WGContractAdminCharacter> Characters = new();
    public List<WGContractAdminContractor> Contractors = new();
    public List<WGContractAdminTemplate> Templates = new();
    public List<WGContractAdminStory> Stories = new();
    public List<WGContractAdminOffer> Offers = new();
    public string? ShortHanded;
    public string? SaleDay;

    /// <summary>Why the last request did nothing, or what it did.</summary>
    public string Message = string.Empty;
}

/// <summary>A character in the round, with their standing, favours and stories.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminCharacter
{
    public Guid User;
    public string Player = string.Empty;
    public string Character = string.Empty;

    /// <summary>False until their stored standing has been read; until then it shows only this round's change.</summary>
    public bool Loaded;

    /// <summary>Whether they are in the round now; false for one looked up.</summary>
    public bool Online = true;

    public int Owed;
    public List<WGContractAdminStanding> Standing = new();

    /// <summary>Chapters done by story id, for every story they have started or been granted.</summary>
    public Dictionary<string, int> Stories = new();

    /// <summary>Their live contracts, as titles.</summary>
    public List<string> Live = new();
}

/// <summary>A character's standing with one contractor: points, rank, favours owed and run.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminStanding
{
    public string Contractor = string.Empty;
    public int Points;
    public string Rank = string.Empty;
    public int Favours;
    public int Streak;
}

/// <summary>A contractor as the window lists it.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminContractor
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public Color Color;
}

/// <summary>A contract template the window can post.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminTemplate
{
    public string Id = string.Empty;
    public string Title = string.Empty;
    public string Contractor = string.Empty;
    public int Tier;
    public string Kind = string.Empty;
}

/// <summary>A story, and how far it has got if it is a sector event running now.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminStory
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public string Contractor = string.Empty;
    public int Chapters;
    public bool Sector;
    public bool Admin;

    /// <summary>For a sector event running now: the chapter under way, how many of it are done and need doing, and who took part.</summary>
    public bool Running;
    public int Chapter;
    public int Done;
    public int Needed;
    public int Participants;
}

/// <summary>An offer or live contract on the board.</summary>
[Serializable, NetSerializable]
public sealed class WGContractAdminOffer
{
    public int Id;
    public string Title = string.Empty;
    public string Contractor = string.Empty;
    public int Reward;

    /// <summary>Its <see cref="WGContractStatus"/> by name, shown through the board's status strings.</summary>
    public string Status = string.Empty;
    public string Holder = string.Empty;
}
