namespace Content.Server._WG.Numob.HTN;

/// <summary>
/// Says whether a node sets or only reads the blackboard key a data field names, for the behaviour editor. Without
/// it the editor goes by the node's name: a Pick, Find or Set node sets its keys and every other node reads them.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class NumobKeyAttribute : Attribute
{
    public readonly bool Writes;

    public NumobKeyAttribute(bool writes)
    {
        Writes = writes;
    }
}
