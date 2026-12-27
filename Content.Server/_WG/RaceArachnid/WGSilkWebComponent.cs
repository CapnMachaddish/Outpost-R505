using Robust.Shared.Audio;
using Robust.Shared.Network;

namespace Content.Server._WG.RaceArachnid;

/// <summary>Something an Arachnid wove and left hanging or lying. A blade, a flame or a mop clears it.</summary>
[RegisterComponent, Access(typeof(WGSilkWebSystem))]
public sealed partial class WGSilkWebComponent : Component
{
    /// <summary>How many of these a player may have. One more, and the oldest falls apart.</summary>
    [DataField]
    public int Max = 5;

    [DataField]
    public SoundSpecifier TearSound = new SoundPathSpecifier("/Audio/Weapons/slash.ogg", AudioParams.Default.WithVolume(-8f));

    /// <summary>Whose it is. Never shown to anyone else.</summary>
    [ViewVariables]
    public WGWeaver? Weaver;

    /// <summary>Set once it is on its way out, so it tears once.</summary>
    [ViewVariables]
    public bool Torn;
}

/// <summary>Who wove something: the player, whichever body they are in, or the body if nobody plays it.</summary>
public readonly record struct WGWeaver(NetUserId? Player, EntityUid? Body);
