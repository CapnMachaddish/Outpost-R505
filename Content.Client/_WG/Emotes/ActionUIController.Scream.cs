using Content.Shared._WG.Emotes;
using Content.Shared.Actions;
using Content.Shared.Speech;
using Robust.Shared.Configuration;

namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController
{
    [Dependency] private IConfigurationManager _wgCfg = default!;

    /// <summary>Whether an action that is kept off the bar goes on it for this player: Scream, if they asked for it.</summary>
    private bool WgPutsOnBar(BaseActionComponent action)
    {
        return action is InstantActionComponent { Event: ScreamActionEvent } && _wgCfg.GetCVar(WGEmoteCVars.ScreamOnBar);
    }

    /// <summary>Puts the actions the player asked for after the others on a bar that was just filled.</summary>
    private void WgAddAskedFor()
    {
        if (_actionsSystem == null)
            return;

        foreach (var (id, action) in _actionsSystem.GetClientActions())
        {
            if (!action.AutoPopulate && WgPutsOnBar(action) && !_actions.Contains(id))
                _actions.Add(id);
        }
    }
}
