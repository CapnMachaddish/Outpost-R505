using Content.Shared.Alert;
using Content.Shared.Radio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// A machine person that can put someone beside it through on one of its channels: those built into its body, and those of
/// the headset it wears.
/// </summary>
[RegisterComponent]
public sealed partial class WGPatchThroughComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGIpcPatchOffer";

    [DataField]
    public EntProtoId SignPrototype = "WGIpcOnAirSign";

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/quickbeep.ogg");

    /// <summary>
    /// Channels never offered. Everyone on Trinary is a machine who never chose to be on it, so nobody lets an outsider
    /// listen in on them.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<RadioChannelPrototype>> Private = new() { "Trinary" };

    /// <summary>Tiles between the two, for the whole of the line. A whisper is clear that far.</summary>
    [DataField]
    public float Range = 2f;

    /// <summary>How far either may shift and still count as standing still.</summary>
    [DataField]
    public float Slack = 0.3f;

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan Length = TimeSpan.FromMinutes(1);

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(2);

    /// <summary>Charge a second while the line is open: 5% of a medium cell (720) a minute, or as much of a full stomach.</summary>
    [DataField]
    public float Draw = 0.6f;

    /// <summary>How often the ON AIR line shows over the machine.</summary>
    [DataField]
    public TimeSpan SignInterval = TimeSpan.FromSeconds(10);

    /// <summary>Who was last offered a line, and on which channel.</summary>
    [ViewVariables]
    public (EntityUid Guest, ProtoId<RadioChannelPrototype> Channel)? Offer;

    /// <summary>The open line, if there is one.</summary>
    [ViewVariables]
    public WGPatchLine? Line;

    /// <summary>When the next line can be offered.</summary>
    [ViewVariables]
    public TimeSpan NextLine;
}

/// <summary>An open line: whose words go out, by which radio, on what, until when, and where the two stand.</summary>
public sealed class WGPatchLine
{
    public EntityUid Guest;

    /// <summary>The machine's own body, or the headset it wears.</summary>
    public EntityUid Radio;
    public ProtoId<RadioChannelPrototype> Channel;
    public TimeSpan Until;
    public TimeSpan NextSign;
    public EntityCoordinates HostAt;
    public EntityCoordinates GuestAt;
    public EntityUid Sign;
}

/// <summary>A radio that carries an open line now.</summary>
[RegisterComponent]
public sealed partial class WGPatchRadioComponent : Component
{
    [ViewVariables]
    public EntityUid Host;
}

/// <summary>Someone whose spoken words go out through a machine now.</summary>
[RegisterComponent]
public sealed partial class WGPatchedThroughComponent : Component
{
    [ViewVariables]
    public EntityUid Host;
}

/// <summary>Someone whose last line closed a short while ago, and who can't be put through again yet.</summary>
[RegisterComponent]
public sealed partial class WGPatchWaitComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Why a line closed.</summary>
public enum WGPatchEnd : byte
{
    Time,
    Moved,
    Power,
    Channel,
    Out,
}
