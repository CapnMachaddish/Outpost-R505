using Robust.Shared.GameStates;

namespace Content.Shared._WG.Xenonids.HiveHeart;

/// <summary>
/// A hive structure that strengthens weeds around it: xenos of its hive, or any xeno if it has no hive, heal and
/// recover plasma faster on weeds the closer they are to it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHiveHeartComponent : Component
{
    /// <summary>Distance in tiles at which the bonus fades out.</summary>
    [DataField]
    public float Radius = 12f;

    /// <summary>Weed healing and plasma multiplier right next to the structure.</summary>
    [DataField]
    public float Multiplier = 1.5f;
}
