namespace Content.Shared.CombatMode;

public abstract partial class SharedCombatModeSystem
{
    /// <summary>Gives a body the combat mode action it was left without, if it was. Returns the action when it is new.</summary>
    public EntityUid? WGGiveAction(EntityUid uid)
    {
        if (!TryComp(uid, out CombatModeComponent? component) || component.CombatToggleActionEntity != null)
            return null;

        _actionsSystem.AddAction(uid, ref component.CombatToggleActionEntity, component.CombatToggleAction);
        _actionsSystem.SetToggled(component.CombatToggleActionEntity, component.IsInCombatMode);
        Dirty(uid, component);
        return component.CombatToggleActionEntity;
    }
}
