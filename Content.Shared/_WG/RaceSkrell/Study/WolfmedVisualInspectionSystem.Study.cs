using System.Linq;
using Content.Shared._Onyx.Wounds;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Wolfmed.Examine;

public sealed partial class WolfmedVisualInspectionSystem
{
    /// <summary>
    /// The wounds a close look at a body shows, head to foot, by the same rules as the health examine: nothing under the
    /// skin, and nothing under clothing, which <paramref name="hidden"/> tells of.
    /// </summary>
    public List<(string Part, ProtoId<WoundPrototype> Wound)> GetVisibleWounds(EntityUid examined, EntityUid examiner, out bool hidden)
    {
        hidden = false;
        var found = new List<(string Part, ProtoId<WoundPrototype> Wound)>();
        if (!_prototypes.TryIndex<WolfmedLookProfilePrototype>(WolfmedLookProfilePrototype.Default, out var profile))
            return found;

        var coverage = examined == examiner ? null : GetCoverage(examined, profile);
        foreach (var (part, component) in _body.GetBodyChildren(examined).OrderBy(entry => PartOrder(entry.Component.PartType)).ToList())
        {
            var covered = coverage != null && IsCovered(coverage, part, component.PartType, component.Symmetry);
            foreach (var wound in _wounds.GetWounds(part))
            {
                if (wound.Comp.State == WoundState.Healed || HasComp<WoundScarComponent>(wound)
                    || !_looks.TryGetValue(wound.Comp.Prototype.Id, out var look)
                    || !_prototypes.TryIndex(wound.Comp.Prototype, out var prototype))
                    continue;

                var finding = look.Resolve(prototype.GetStage(wound.Comp.Severity));
                if (finding.Description == null || finding.Visibility == WolfmedLookVisibility.None)
                    continue;

                if (covered && finding.Visibility != WolfmedLookVisibility.Clothed)
                    hidden = true;
                else
                    found.Add((PartName(part, component), wound.Comp.Prototype));
            }
        }

        return found;
    }
}
