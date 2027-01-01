using Content.Shared._WG.InnateOrgans;
using Content.Shared.Preferences;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>Has the server put the profile's picked organs in the body.</summary>
    private void ApplyInnateOrgans(EntityUid uid, HumanoidCharacterProfile profile)
    {
        var ev = new WGApplyInnateOrgansEvent(profile);
        RaiseLocalEvent(uid, ref ev);
    }
}
