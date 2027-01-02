using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfden.Homes;

/// <summary>The shapes the land around a home can have, with the key of each name.</summary>
[Serializable, NetSerializable]
public sealed class WGDenLandEuiState(List<(string Id, string Name)> shapes) : EuiStateBase
{
    public readonly List<(string Id, string Name)> Shapes = shapes;
}

/// <summary>What somebody picked. Null leaves it to chance.</summary>
[Serializable, NetSerializable]
public sealed class WGDenLandMessage(string? shape) : EuiMessageBase
{
    public readonly string? Shape = shape;
}
