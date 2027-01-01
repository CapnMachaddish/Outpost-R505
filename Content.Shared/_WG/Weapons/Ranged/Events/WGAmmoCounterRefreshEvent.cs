using Robust.Shared.Serialization;

namespace Content.Shared._WG.Weapons.Ranged.Events;

/// <summary>
/// Sent to a shooter after the server fired their gun without their client predicting it, such as an execution, so
/// the client redraws that gun's ammo counter.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGAmmoCounterRefreshEvent(NetEntity gun) : EntityEventArgs
{
    public readonly NetEntity Gun = gun;
}
