namespace Content.Shared.Hands.Components;

public sealed partial class HandsComponent
{
    /// <summary>
    /// The sprite layers of what each hand holds, by the hand's name, as several hands may be on one side.
    /// <see cref="RevealedLayers"/> has those of the hand drawn last on each side. Used by the client.
    /// </summary>
    public readonly Dictionary<string, HashSet<string>> WgHeldLayers = new();
}
