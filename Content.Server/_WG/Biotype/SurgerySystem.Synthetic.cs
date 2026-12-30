using Content.Shared._WG.Biotype;

namespace Content.Server._Shitmed.Medical.Surgery;

public sealed partial class SurgerySystem
{
    [Dependency] private SharedWGBiotypeSystem _wgBiotype = default!;

    /// <summary>Whether the patient is a machine, which stays silent under the knife (#821).</summary>
    private bool WgIsSynthetic(EntityUid body)
    {
        return _wgBiotype.GetBiotype(body) == WGBiotype.Synthetic;
    }
}
