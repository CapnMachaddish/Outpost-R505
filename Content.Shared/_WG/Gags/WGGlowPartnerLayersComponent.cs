namespace Content.Shared._WG.Gags;

/// <summary>
/// An item whose glowing parts are separate states: in hand and worn, every layer whose state has a
/// <c>&lt;state&gt;&lt;suffix&gt;</c> partner in its RSI gets that partner drawn above it, unshaded. A partner that
/// ends in <c>-c&lt;N&gt;</c> is then tinted with the item's colour N. The item's own sprite lists its partners itself.
/// </summary>
[RegisterComponent]
public sealed partial class WGGlowPartnerLayersComponent : Component
{
    /// <summary>What a state's glowing partner adds to its name.</summary>
    [DataField]
    public string Suffix = "-glow-c1";

    /// <summary>The shader the partners draw with.</summary>
    [DataField]
    public string Shader = "unshaded";
}
