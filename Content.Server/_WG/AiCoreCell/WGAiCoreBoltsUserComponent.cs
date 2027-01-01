namespace Content.Server._WG.AiCoreCell;

/// <summary>A body an AI switches its core's floor bolts from: the brain in the core, or the cyborg it is out in.</summary>
[RegisterComponent]
public sealed partial class WGAiCoreBoltsUserComponent : Component
{
    [DataField]
    public EntityUid? Action;
}
