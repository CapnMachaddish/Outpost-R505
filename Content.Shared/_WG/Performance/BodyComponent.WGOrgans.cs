using Content.Shared.Body.Organ;

namespace Content.Shared.Body.Components;

public sealed partial class BodyComponent
{
    /// <summary>The organs in the body as last walked, or null after a part or organ went in or out.</summary>
    [ViewVariables]
    public List<Entity<OrganComponent>>? WGOrgans;

    /// <summary>When <see cref="WGOrgans"/> is walked again whatever happened.</summary>
    [ViewVariables]
    public TimeSpan WGOrgansUntil;
}
