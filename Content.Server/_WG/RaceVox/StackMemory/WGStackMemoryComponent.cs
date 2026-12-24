using Content.Shared._EinsteinEngines.Language;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVox.StackMemory;

/// <summary>
/// A cortical stack that keeps the last words its Vox heard. What it heard is never a data field, so it is gone from a
/// saved ship.
/// </summary>
[RegisterComponent, Access(typeof(WGStackMemorySystem))]
public sealed partial class WGStackMemoryComponent : Component
{
    /// <summary>The most lines it keeps.</summary>
    [DataField]
    public int MaxLines = 5;

    /// <summary>How long before the end a line may have been spoken.</summary>
    [DataField]
    public TimeSpan Kept = TimeSpan.FromMinutes(1);

    /// <summary>How long the dead player has to answer.</summary>
    [DataField]
    public TimeSpan AnswerTime = TimeSpan.FromSeconds(30);

    /// <summary>The least time between two questions to the dead player, whoever presses.</summary>
    [DataField]
    public TimeSpan AskAgain = TimeSpan.FromMinutes(2);

    [ViewVariables]
    public List<WGHeardLine> Lines = new();

    /// <summary>The player who heard them, and the mind they had.</summary>
    [ViewVariables]
    public NetUserId? Player;

    [ViewVariables]
    public EntityUid? Mind;

    /// <summary>When the Vox died or lost the stack. Null while it still listens.</summary>
    [ViewVariables]
    public TimeSpan? EndedAt;

    [ViewVariables]
    public TimeSpan NextAsk;

    /// <summary>The players it has already spoken to.</summary>
    [ViewVariables]
    public HashSet<NetUserId> PlayedTo = new();
}

/// <summary>One spoken line, under the name the voice went by.</summary>
public readonly record struct WGHeardLine(TimeSpan Time, string Name, string Message, ProtoId<LanguagePrototype> Language);
