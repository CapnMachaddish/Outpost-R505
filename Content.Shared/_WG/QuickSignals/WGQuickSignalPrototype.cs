using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.QuickSignals;

/// <summary>One signal a player can send over shortband from the signal wheel.</summary>
[Prototype("wgQuickSignal")]
public sealed partial class WGQuickSignalPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The signal's full name, as the notice and the chat line give it.</summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>A word short enough for the wheel.</summary>
    [DataField(required: true)]
    public LocId Label;

    [DataField]
    public Color Color = Color.White;

    /// <summary>A white glyph, tinted <see cref="Color"/> on the wheel and the notice.</summary>
    [DataField]
    public SpriteSpecifier? Icon;

    /// <summary>Tells every listener where the sender was, as a bearing, a distance and coordinates.</summary>
    [DataField]
    public bool Locate;

    /// <summary>Reaches more people in a crowd, and a busy channel doesn't fold it away.</summary>
    [DataField]
    public bool Urgent;

    /// <summary>Seconds the notice stays up.</summary>
    [DataField]
    public float Duration = 6f;

    /// <summary>Its place in the order round the wheel, which starts at the top.</summary>
    [DataField]
    public int Order;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/quickbeep.ogg");
}
