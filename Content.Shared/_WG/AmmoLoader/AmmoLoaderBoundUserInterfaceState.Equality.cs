namespace Content.Shared._Lua.AmmoLoader;

/// <summary>Compared by content, so a refresh that changes nothing is neither sent nor drawn.</summary>
public sealed partial class AmmoLoaderBoundUserInterfaceState : IEquatable<AmmoLoaderBoundUserInterfaceState>
{
    public bool Equals(AmmoLoaderBoundUserInterfaceState? other)
    {
        if (other == null || CurrentCount != other.CurrentCount || MaxCapacity != other.MaxCapacity
            || MaxConnections != other.MaxConnections || Groups.Count != other.Groups.Count
            || LinkedTurrets.Count != other.LinkedTurrets.Count)
        {
            return false;
        }

        for (var i = 0; i < Groups.Count; i++)
        {
            var (a, b) = (Groups[i], other.Groups[i]);
            if (a.PrototypeId != b.PrototypeId || a.Count != b.Count || a.IsEmpty != b.IsEmpty || a.IsPartUsed != b.IsPartUsed)
                return false;
        }

        for (var i = 0; i < LinkedTurrets.Count; i++)
        {
            var (a, b) = (LinkedTurrets[i], other.LinkedTurrets[i]);
            if (a.Turret != b.Turret || a.TurretPrototype != b.TurretPrototype || a.TurretName != b.TurretName
                || a.LoadedAmmoPrototype != b.LoadedAmmoPrototype || a.AmmoCount != b.AmmoCount
                || a.AmmoCapacity != b.AmmoCapacity || a.CanModifyAmmo != b.CanModifyAmmo)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as AmmoLoaderBoundUserInterfaceState);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(CurrentCount, MaxCapacity, MaxConnections, Groups.Count, LinkedTurrets.Count);
    }
}
