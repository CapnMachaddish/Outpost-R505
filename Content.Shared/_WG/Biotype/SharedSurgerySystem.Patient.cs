using Content.Shared._WG.Biotype;

namespace Content.Shared._Shitmed.Medical.Surgery;

public abstract partial class SharedSurgerySystem
{
    [Dependency] private SharedWGBiotypeSystem _wgPatientBiotype = default!;

    /// <summary>Whether the patient is a machine, which a surgeon without gloves or a mask has no germs for.</summary>
    private bool WgPatientIsMachine(EntityUid patient)
    {
        return _wgPatientBiotype.GetBiotype(patient) == WGBiotype.Synthetic;
    }
}
