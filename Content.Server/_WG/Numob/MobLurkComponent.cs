using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Makes the mob stay out of a hostile's sight until something makes it commit to the fight.</summary>
[RegisterComponent]
public sealed partial class MobLurkComponent : Component
{
    /// <summary>The mob commits when it or a living member of its group is this close to the target.</summary>
    [DataField]
    public float Range = 5f;

    /// <summary>The mob starts lurking once the target is this close.</summary>
    [DataField]
    public float Notice = 12f;

    /// <summary>Longest lurk before the mob commits. A hit also makes it commit for this long.</summary>
    [DataField]
    public TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>The mob commits when it senses more allies than this.</summary>
    [DataField]
    public int MaxAllies;

    /// <summary>
    /// With more than one hostile known, the mob lets the first come close and commits when a second one does.
    /// </summary>
    [DataField]
    public bool LetPass;

    /// <summary>
    /// With <see cref="LetPass"/> and one hostile known: how long that one has to be close before the mob springs,
    /// so a second has time to show up.
    /// </summary>
    [DataField]
    public TimeSpan LetPassWait = TimeSpan.FromSeconds(4);

    /// <summary>When the only known hostile came close.</summary>
    [ViewVariables]
    public TimeSpan CloseSince;

    /// <summary>
    /// Lurks with its allies that have this set: they wait together and all commit in the same moment.
    /// </summary>
    [DataField]
    public bool Group;

    /// <summary>Group: allies this close lurk as one group.</summary>
    [DataField]
    public float GroupRange = 15f;

    /// <summary>Group: the group commits once the target is this close to <see cref="MinInReach"/> of them.</summary>
    [DataField]
    public float Zone = 6f;

    /// <summary>Group: how many of the group the target must be close to.</summary>
    [DataField]
    public int MinInReach = 2;

    /// <summary>
    /// Group: share of the group that goes to where the target was first noticed when the group commits, to stand
    /// in its way out.
    /// </summary>
    [DataField]
    public float BlockShare;

    /// <summary>Group: how long a mob keeps going to that place.</summary>
    [DataField]
    public TimeSpan BlockTime = TimeSpan.FromSeconds(12);

    /// <summary>Group: how near that place counts as reached.</summary>
    [DataField]
    public float BlockReach = 1.5f;

    /// <summary>Group: whether a mob that reached that place stays on it, so the way out is held.</summary>
    [DataField]
    public bool HoldsExit = true;

    /// <summary>Group: how long it stays there once it has arrived.</summary>
    [DataField]
    public TimeSpan HoldTime = TimeSpan.FromSeconds(30);

    /// <summary>Group: a hostile this close to the place is fought. The mob goes back when it backs off.</summary>
    [DataField]
    public float HoldReach = 2.5f;

    /// <summary>Whether the mob has reached the place it holds.</summary>
    [ViewVariables]
    public bool BlockArrived;

    /// <summary>Where the target was when the mob first noticed it.</summary>
    [ViewVariables]
    public EntityCoordinates Entry = EntityCoordinates.Invalid;

    /// <summary>The place the mob goes to stand in the target's way out, until <see cref="BlockUntil"/>.</summary>
    [ViewVariables]
    public EntityCoordinates BlockPosition = EntityCoordinates.Invalid;

    [ViewVariables]
    public TimeSpan BlockUntil;

    /// <summary>Whether the trace already holds this block.</summary>
    [ViewVariables]
    public bool BlockNoted;

    /// <summary>Whether the target has come within notice range.</summary>
    [ViewVariables]
    public bool Aware;

    /// <summary>When the mob became aware or last committed.</summary>
    [ViewVariables]
    public TimeSpan Since;

    /// <summary>The mob has committed to the fight and no longer lurks.</summary>
    [ViewVariables]
    public bool Committed;

    /// <summary>Result of the last check: the mob is lurking.</summary>
    [ViewVariables]
    public bool Lurking;

    /// <summary>Where the hostile or the contact alert was.</summary>
    [ViewVariables]
    public EntityCoordinates Target = EntityCoordinates.Invalid;

    /// <summary>A hit keeps the mob committed until this time.</summary>
    [ViewVariables]
    public TimeSpan HurtUntil;

    /// <summary>When the mob is next checked.</summary>
    [ViewVariables]
    public TimeSpan NextCheck;
}

/// <summary>Why a lurking mob committed, for the decision log.</summary>
public enum MobLurkCommit : byte
{
    None,
    Close,
    Allies,
    Time,
    Hurt,
    NoPath,
    Group,

    /// <summary>Its own module saw an opening and sprang it (<see cref="MobLurkSystem.Spring"/>).</summary>
    Opening,
}
