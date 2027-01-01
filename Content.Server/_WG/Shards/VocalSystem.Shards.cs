using Content.Shared.Speech.Components;

namespace Content.Server.Speech.EntitySystems;

public sealed partial class VocalSystem
{
    /// <summary>Gives a body that was on disk its voice back.</summary>
    public void WGLoadSounds(EntityUid uid)
    {
        if (TryComp<VocalComponent>(uid, out var vocal) && vocal.EmoteSounds == null)
            LoadSounds(uid, vocal);
    }
}