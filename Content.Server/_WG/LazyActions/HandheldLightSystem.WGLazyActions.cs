using Content.Shared.Light.Components;

namespace Content.Server.Light.EntitySystems;

public sealed partial class HandheldLightSystem
{
    /// <summary>Gives a light that a player is now playing its own toggle, if it was left without.</summary>
    public void WGGiveAction(EntityUid uid)
    {
        if (TryComp(uid, out HandheldLightComponent? light) && light.SelfToggleActionEntity == null)
            _actions.AddAction(uid, ref light.SelfToggleActionEntity, light.ToggleAction);
    }
}
