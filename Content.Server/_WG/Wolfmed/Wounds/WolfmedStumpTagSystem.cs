using System.Linq;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;

namespace Content.Server._WG.Wolfmed.Wounds;

/// <summary>
/// Tags each dismemberment wound with the part it is the stump of (<see cref="WolfmedStumpComponent"/>), off the
/// amputation event, so the artery overlay can tell a neck from a shoulder on the same torso, and closes the stump
/// when that part, or a replacement for it, is attached again.
/// </summary>
public sealed partial class WolfmedStumpTagSystem : EntitySystem
{
    [Dependency] private WoundSystem _wounds = default!;
    [Dependency] private SharedBodySystem _body = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WolfmedPartAmputatedEvent>(OnAmputated);
    }

    private void OnAmputated(ref WolfmedPartAmputatedEvent args)
    {
        if (!TryComp(args.Part, out BodyPartComponent? part) || !TryComp(args.Body, out WoundHostComponent? host))
            return;

        // The stump wound is a separate instance per amputation and the newest untagged one on the parent is this one.
        EntityUid? newest = null;
        foreach (var wound in _wounds.GetWounds(args.Parent))
        {
            if (wound.Comp.Prototype == host.DismembermentWound && !HasComp<WolfmedStumpComponent>(wound))
                newest = wound;
        }

        if (newest is not { } stump)
            return;

        var tag = EnsureComp<WolfmedStumpComponent>(stump);
        tag.PartType = part.PartType;
        tag.Symmetry = part.Symmetry;
        tag.Slot = args.Slot;
    }

    /// <summary>
    /// Playtest 5: "the tissue rupture won't go away after sorting it". A stump wound never heals on its own (the
    /// bleed can be stopped, the wound stayed for ever), and nothing closed it when the limb went back on. The part
    /// now attached, or a replacement for it, takes the stump it matches off its parent. Returns how many closed.
    /// </summary>
    public int CloseStumps(EntityUid body, EntityUid part)
    {
        if (!TryComp(part, out BodyPartComponent? attached) || _body.GetParentPartAndSlotOrNull(part) is not { } at)
            return 0;

        var stumps = _wounds.GetWounds(at.Parent)
            .Select(wound => (Wound: wound.Owner, Stump: CompOrNull<WolfmedStumpComponent>(wound)))
            .Where(wound => wound.Stump?.PartType == attached.PartType && wound.Stump.Symmetry == attached.Symmetry)
            .ToList();

        // Those of the place it was put in, or else one of a place that the parent no longer has, after it was reshaped.
        var slots = CompOrNull<BodyPartComponent>(at.Parent)?.Children;
        var own = stumps.Where(wound => wound.Stump?.Slot is not { } slot || slot == at.Slot).ToList();
        if (own.Count == 0)
            own = stumps.Where(wound => slots?.ContainsKey(wound.Stump!.Slot!) != true).Take(1).ToList();

        return own.Count(wound => _wounds.RemoveWound(wound.Wound));
    }
}
