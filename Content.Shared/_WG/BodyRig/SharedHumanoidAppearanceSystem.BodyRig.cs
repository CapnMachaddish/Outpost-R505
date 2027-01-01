using Content.Shared._WG.BodyRig;
using Content.Shared.Preferences;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>The custom body a profile puts on a humanoid: none while the feature is off.</summary>
    public string? ProfileBodyRig(HumanoidCharacterProfile profile)
    {
        return _cfgManager.GetCVar(BodyRigCVars.Enabled) && BodyRigRules.IsValidHash(profile.BodyRig)
            ? profile.BodyRig
            : null;
    }

    /// <summary>Has the server fit the limbs to the profile's custom body.</summary>
    private void ApplyBodyRig(EntityUid uid, HumanoidCharacterProfile profile)
    {
        var ev = new BodyRigApplyEvent(profile);
        RaiseLocalEvent(uid, ref ev);
    }
}
