namespace Content.Shared._Onyx.Wounds;

public sealed partial class PainComponent
{
    /// <summary>The recovery period this last took its step in, so a part that changes bodies takes only one.</summary>
    [ViewVariables]
    public int WGRecoveredIn;
}
