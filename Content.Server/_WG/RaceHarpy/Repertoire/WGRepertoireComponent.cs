using Content.Shared._WG.RaceHarpy.Repertoire;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceHarpy.Repertoire;

/// <summary>Learns sounds by listening and makes them again. What was learned belongs to the player, not to this body.</summary>
[RegisterComponent, Access(typeof(WGRepertoireSystem))]
public sealed partial class WGRepertoireComponent : Component
{
    /// <summary>How many sounds a player can hold.</summary>
    [DataField]
    public int Slots = 6;

    /// <summary>How long it has to listen.</summary>
    [DataField]
    public TimeSpan ListenTime = TimeSpan.FromSeconds(3);

    /// <summary>How close it has to be to listen, in tiles.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>
    /// The wait after a learned sound, for the next one and for its other vocal emotes, and after one of those for a learned
    /// sound.
    /// </summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    /// <summary>How near others have to be to see who made the sound, in tiles.</summary>
    [DataField]
    public float SeenRange = 3f;

    /// <summary>When it can make a learned sound again.</summary>
    [ViewVariables]
    public TimeSpan NextSound;

    /// <summary>When it can use its other vocal emotes again.</summary>
    [ViewVariables]
    public TimeSpan NextEmote;

    /// <summary>The vocal emote its player just picked, and when. Its sound is what starts the wait.</summary>
    [ViewVariables]
    public (string Emote, TimeSpan At)? Chosen;

    /// <summary>The sound it is about to make, until its emote has gone through.</summary>
    [ViewVariables]
    public ProtoId<WGMimicSoundPrototype>? Making;
}