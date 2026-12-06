using Robust.Shared.Audio;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A pack of deep-blue for a Moyo patient: pressed to one, it adds to the deep-blue and heals the Bloodloss the gap
/// stood for. Deep-blue is a poison to anyone else, so it refuses every other body. Driven by WGMoyoDeepBlueSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoDeepBluePackComponent : Component
{
    /// <summary>Units of deep-blue one pack holds.</summary>
    [DataField]
    public float Amount = 30f;

    /// <summary>How long the pack takes to go in.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField]
    public SoundSpecifier? BeginSound = new SoundPathSpecifier("/Audio/Items/Medical/brutepack_begin.ogg");

    [DataField]
    public SoundSpecifier? EndSound = new SoundPathSpecifier("/Audio/Items/Medical/brutepack_end.ogg");
}
