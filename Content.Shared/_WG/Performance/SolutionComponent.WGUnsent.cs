namespace Content.Shared.Chemistry.Components;

public sealed partial class SolutionComponent
{
    /// <summary>Server: changes to this solution aren't sent, as no client reads it (the gas in a lung).</summary>
    [ViewVariables]
    public bool WGUnsent;
}
