namespace Content.Server.NPC.Components;

public sealed partial class NPCSteeringComponent
{
    /// <summary>Until when the NPC smashes obstacles it could climb, since its last climb was turned down.</summary>
    [ViewVariables]
    public TimeSpan WgSmashUntil;
}
