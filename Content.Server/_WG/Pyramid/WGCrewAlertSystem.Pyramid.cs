using Content.Server._WG.Pyramid;

namespace Content.Server._WG.NpcCrew.Systems;

public sealed partial class WGCrewAlertSystem
{
    /// <summary>The Pyramid is no grid, but ship crews fight it as a vessel until it starts to collapse.</summary>
    private bool IsLivePyramid(EntityUid uid)
    {
        return TryComp<WGPyramidComponent>(uid, out var pyramid) && pyramid.Collapsing == null;
    }

    /// <summary>Reports the Pyramid to every crew of a ship's formation as a vessel that has opened fire on it.</summary>
    public void ReportPyramid(EntityUid grid, EntityUid pyramid) => ReportAttack(grid, pyramid, gunfire: true);
}
