using Content.Shared.Administration;

namespace Content.Shared._WG.Inspector;

/// <summary>Who may use the Inspector. The server checks it on every request, the window greys its controls by it.</summary>
public static class WGInspectorPermissions
{
    /// <summary>What changing anything needs.</summary>
    public const AdminFlags Change = AdminFlags.VarEdit;

    /// <summary>Whether someone holding these flags may look at an entity.</summary>
    public static bool CanLook(AdminFlags held)
    {
        return (held & (AdminFlags.Debug | AdminFlags.VarEdit)) != 0;
    }

    /// <summary>Whether someone holding these flags may change an entity.</summary>
    public static bool CanChange(AdminFlags held)
    {
        return (held & Change) == Change;
    }
}
