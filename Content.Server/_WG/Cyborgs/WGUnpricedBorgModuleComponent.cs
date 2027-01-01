namespace Content.Server._WG.Cyborgs;

/// <summary>On a module an AI ship's cyborg got for free: it and the tools it makes are worth nothing.</summary>
[RegisterComponent]
public sealed partial class WGUnpricedBorgModuleComponent : Component
{
    /// <summary>Whether its built-in tools are worth nothing yet. Later on they may hold what the cyborg picked up.</summary>
    [DataField]
    public bool ToolsDone;
}
