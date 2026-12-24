using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceArachnid.WordWeb;

/// <summary>Weaves hanging webs with words in them.</summary>
[RegisterComponent, Access(typeof(WGWordWebSystem))]
public sealed partial class WGWordWeaverComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionWeaveWords";

    [DataField]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId Web = "WGWordWeb";

    [DataField]
    public int SilkCost = 5;

    [DataField]
    public TimeSpan WeaveTime = TimeSpan.FromSeconds(10);

    /// <summary>The longest text, in characters.</summary>
    [DataField]
    public int MaxLength = 60;

    /// <summary>What is being woven, and where.</summary>
    [ViewVariables]
    public WGWordsInHand? Weaving;
}

/// <summary>The words someone is at work on, and the tile they will hang on.</summary>
public readonly record struct WGWordsInHand(EntityUid Grid, Vector2i Tile, string Text);

/// <summary>A hanging web that reads as it was written, until someone walks through it.</summary>
[RegisterComponent, Access(typeof(WGWordWebSystem))]
public sealed partial class WGWordWebComponent : Component
{
    [DataField]
    public string Text = string.Empty;
}
