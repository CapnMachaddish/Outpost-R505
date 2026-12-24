using Content.Shared._WG.RaceArachnid.SpareLegs;

namespace Content.Shared.Body.Systems;

public partial class SharedBodySystem
{
    /// <summary>Whether something other than its legs holds a body up.</summary>
    private bool WgOnSpareLegs(EntityUid body)
    {
        return HasComp<WGOnSpareLegsComponent>(body);
    }
}
