using Content.Shared._WG.RaceSkrell.Chronicle;
using Robust.Shared.Network;

namespace Content.Server._WG.RaceSkrell.Chronicle;

/// <summary>
/// A chronicle: the item that shows one character's pages. The pages live in the database, so a book that outlives its
/// round, on a saved ship or in a deposit box, is blank.
/// </summary>
[RegisterComponent, Access(typeof(WGChronicleSystem))]
public sealed partial class WGChronicleComponent : Component
{
    /// <summary>The character it belongs to, or 0 for nobody.</summary>
    [ViewVariables]
    public int ProfileId;

    /// <summary>Readers whose window has asked for the pages since they opened it. Each window gets one answer.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Answered = new();
}

/// <summary>One character's chronicle while its round lasts, whatever becomes of the book.</summary>
public sealed class WGChronicle(int profileId, NetUserId keeper)
{
    public readonly int ProfileId = profileId;
    public readonly NetUserId Keeper = keeper;

    /// <summary>Newest first.</summary>
    public List<WGChroniclePage> Pages = new();

    /// <summary>The page written this round.</summary>
    public int? Today;

    /// <summary>Whether this round's page was written, though staff may have removed it since.</summary>
    public bool Written;

    /// <summary>Whether something is on its way to the database. One thing at a time.</summary>
    public bool Saving;

    /// <summary>Whether the last text was turned away because another page was stored already.</summary>
    public bool Refused;

    /// <summary>When the keeper can ask for the next signature. It ends early only when someone signs.</summary>
    public TimeSpan NextAsk;

    /// <summary>Who signed this round's page.</summary>
    public readonly HashSet<NetUserId> Signers = new();

    /// <summary>When the keeper can read aloud again.</summary>
    public TimeSpan NextReading;
}

/// <summary>A stored page with the character it belongs to, for staff.</summary>
public sealed record WGStaffChroniclePage(int Id, string Character, int Round, DateTime Time, string Text, string Signatures);
