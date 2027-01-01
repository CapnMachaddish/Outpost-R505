using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSwitchableTypeSystem
{
    /// <summary>
    /// The prototypes of the modules a chassis holds before its type is picked. The type doesn't bring those again: the fitted
    /// one, and for a gripper module the ID card in it, is the cyborg's own.
    /// </summary>
    private HashSet<string> WgFittedModules(BorgChassisComponent chassis)
    {
        var fitted = new HashSet<string>();
        foreach (var module in chassis.ModuleContainer.ContainedEntities)
        {
            if (Prototype(module)?.ID is { } id)
                fitted.Add(id);
        }

        return fitted;
    }
}
