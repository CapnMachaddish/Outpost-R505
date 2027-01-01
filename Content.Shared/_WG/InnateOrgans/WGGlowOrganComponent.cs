using Content.Shared.Actions;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>An organ that lights its body up. Its owner can dim it, but not while they are hurt.</summary>
[RegisterComponent]
public sealed partial class WGGlowOrganComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionToggleGlow";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>The light it puts on the body.</summary>
    [DataField]
    public EntProtoId Light = "WGGlowLight";

    /// <summary>The setting of the organ option that picks the colour.</summary>
    [DataField]
    public string Setting = "glow";

    /// <summary>The colours it can have, by the option of the setting.</summary>
    [DataField]
    public Dictionary<string, Color> Colours = new()
    {
        ["Blue"] = Color.FromHex("#5a8cff"),
        ["Cyan"] = Color.FromHex("#5ad7ff"),
        ["Green"] = Color.FromHex("#6cff7a"),
        ["Yellow"] = Color.FromHex("#ffe45a"),
        ["Orange"] = Color.FromHex("#ffa04d"),
        ["Red"] = Color.FromHex("#ff5a5a"),
        ["Pink"] = Color.FromHex("#ff7ac8"),
        ["Purple"] = Color.FromHex("#b06cff"),
        ["White"] = Color.FromHex("#f2f6ff"),
    };

    [DataField]
    public Color Colour = Color.FromHex("#5a8cff");

    /// <summary>The damage from which it can't be dimmed.</summary>
    [DataField]
    public float Hurt = 25f;

    [DataField]
    public bool Dimmed;

    /// <summary>The light on the body now.</summary>
    [ViewVariables]
    public EntityUid? LightEntity;

    [ViewVariables]
    public TimeSpan NextCheck;
}

public sealed partial class WGToggleGlowActionEvent : InstantActionEvent;
