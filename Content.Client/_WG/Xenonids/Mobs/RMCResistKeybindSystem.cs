using Content.Client.Alerts;
using Content.Shared._WG.RMCCore.Input;
using Content.Shared.Alert;
using Robust.Client.GameObjects;
using Robust.Shared.Input.Binding;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Xenonids.Mobs;

public sealed partial class RMCResistKeybindSystem : EntitySystem
{
    [Dependency] private ClientAlertsSystem _alerts = default!;
    [Dependency] private InputSystem _input = default!;

    private static readonly ProtoId<AlertPrototype>[] ResistAlerts =
    [
        "Fire",
        "Handcuffed",
        "Ensnared",
        "Buckled",
        "Pulled",
    ];

    public override void Initialize()
    {
        base.Initialize();

        CommandBinds.Builder
            .Bind(CMKeyFunctions.RMCResist,
                // A press that was let through is run again while predicting, and must not click an alert that came since.
                new PointerInputCmdHandler((session, _, _) => !_input.Predicted && session?.AttachedEntity is { } ent && Resist(ent),
                    outsidePrediction: true))
            .Register<RMCResistKeybindSystem>();
    }

    /// <summary>
    /// Clicks every alert there is something to resist for. False when there is none, so another action on the same key
    /// still gets the press.
    /// </summary>
    private bool Resist(EntityUid ent)
    {
        var resisted = false;
        foreach (var alertId in ResistAlerts)
        {
            if (!_alerts.IsShowingAlert(ent, alertId))
                continue;

            _alerts.AlertClicked(alertId);
            resisted = true;
        }

        return resisted;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<RMCResistKeybindSystem>();
    }
}
