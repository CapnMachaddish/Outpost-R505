using Content.Server._WG.Fishing;
using Content.Server.Popups;
using Content.Shared._WG.Fishing;
using Content.Shared._WG.Xenonids.Stab;
using Content.Shared.Interaction;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Xenonids.Stab;

/// <summary>Missed tail stabs can spear ordinary local fish in reach.</summary>
public sealed partial class WGXenoFishingSystem : EntitySystem
{
    [Dependency] private WGFishingSystem _fish = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenoTailStabComponent, WGWaterStabEvent>(OnMiss);
    }

    private void OnMiss(Entity<XenoTailStabComponent> xeno, ref WGWaterStabEvent args)
    {
        if (!_interaction.InRangeUnobstructed(xeno.Owner, args.Target, 2f) || !_fish.IsOpenWater(args.Target) ||
            !_random.Prob(0.08f) || _fish.PickTable(xeno.Owner, false) is not { } id ||
            !_proto.TryIndex<WGFishTablePrototype>(id, out var table) || table.Fish.Count == 0)
            return;

        SpawnAttachedTo(_fish.Pick(_fish.FishFor(xeno.Owner, table, _fish.Extras(id))), Transform(xeno).Coordinates);
        _popup.PopupEntity(Loc.GetString("wg-xeno-tail-fish"), xeno, xeno);
    }
}
