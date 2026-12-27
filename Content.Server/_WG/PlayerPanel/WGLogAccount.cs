namespace Content.Server._WG.PlayerPanel;

/// <summary>
/// A player in an admin log by their account, for a log about somebody who may not be connected. Only for an account the
/// database knows: the log manager lists it among the log's players, and a log can't be stored with an unknown one.
/// </summary>
public readonly record struct WGLogAccount(string Name, Guid Player)
{
    /// <summary>What the log's text shows.</summary>
    public override string ToString() => Name;
}
