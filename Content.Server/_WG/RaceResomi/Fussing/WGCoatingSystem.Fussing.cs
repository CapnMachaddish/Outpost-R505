using Content.Shared._WG.Liquids;

namespace Content.Server._WG.Liquids;

public sealed partial class WGCoatingSystem
{
    /// <summary>
    /// Brushes blood, mud and soot off what a body shows and off its gloves, fresh or dried, and adds what was brushed to
    /// the list. Acid, oil, fuel and bloody soles stay. So do prints, fibers and DNA, which a stain never held.
    /// </summary>
    public void BrushOff(EntityUid body, List<EntityUid> brushed)
    {
        if (XenoAcid(body))
            return;

        BrushOff(body, Surface(body), brushed);
        if (_inventory.TryGetSlotEntity(body, "gloves", out var gloves))
            BrushOff(body, gloves.Value, brushed);
    }

    private void BrushOff(EntityUid body, EntityUid surface, List<EntityUid> brushed)
    {
        if (XenoAcid(surface) || HasComp<WGAcidFilmComponent>(surface) || !TryComp<WGCoatingComponent>(surface, out var coat)
            || coat.IgnitionHeat > 0f || coat.Own.Coverage <= 0f || coat.Own.Finish is not (WGFinish.Blood or WGFinish.Stain))
            return;

        WashStain(body, surface, 1f);
        brushed.Add(surface);
    }

    /// <summary>Whether anything at all shows on a body or on what it wears outermost.</summary>
    public bool IsStained(EntityUid body)
    {
        return TryComp<WGCoatingComponent>(body, out var coat) && coat.Visible.Coverage > 0f;
    }
}
