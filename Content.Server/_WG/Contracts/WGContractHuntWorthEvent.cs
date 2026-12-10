namespace Content.Server._WG.Contracts;

/// <summary>Raised on a hunt's quarry to ask what it is worth, such as a hive's level; 0 when nothing answers.</summary>
[ByRefEvent]
public record struct WGContractHuntWorthEvent(int Worth);
