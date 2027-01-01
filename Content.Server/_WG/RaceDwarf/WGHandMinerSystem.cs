using Content.Server.Gatherable;
using Content.Server.Gatherable.Components;
using Content.Server.NPC.HTN;
using Content.Server.Stack;
using Content.Shared.Anomaly.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mining.Components;
using Content.Shared.Stacks;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.RaceDwarf;

/// <summary>
/// More ore for a <see cref="WGHandMinerComponent"/> body that breaks a vein with a blow of the tool in its hand. Shots,
/// ship drills, lasers, mechs, explosives, machines and NPCs never raise such a blow with a held tool, so they give nothing extra.
/// </summary>
public sealed partial class WGHandMinerSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private WGDwarfOreSystem _ore = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        // Before the rock is broken, while the vein still holds its ore.
        SubscribeLocalEvent<OreVeinComponent, AttackedEvent>(OnVeinStruck, before: new[] { typeof(GatherableSystem) });
    }

    private void OnVeinStruck(Entity<OreVeinComponent> ent, ref AttackedEvent args)
    {
        if (!TryComp<WGHandMinerComponent>(args.User, out var miner)
            || HasComp<HTNComponent>(args.User)
            || !_hands.IsHolding(args.User, args.Used)
            || !TryComp<GatherableComponent>(ent, out var rock)
            || rock.Gathered
            || !_whitelist.IsWhitelistPass(rock.ToolWhitelist, args.Used)
            || !_ore.TryGetVein(ent, out var ore, out var lump, out _))
            return;

        var coords = Transform(ent).Coordinates;
        if (_lookup.GetEntitiesInRange<AnomalyComponent>(coords, miner.AnomalyRange).Count > 0)
            return;

        var usual = _random.Next(ore.MinOreYield, ore.MaxOreYield + 1) * lump.Count;
        var extra = RollExtra(usual, miner.ExtraShare);
        if (extra <= 0 || !_proto.TryIndex<StackPrototype>(lump.StackTypeId, out var stack))
            return;

        _stack.SpawnMultiple(stack.Spawn, extra, coords.Offset(_random.NextVector2(0.2f)));
    }

    /// <summary>
    /// The share of a yield in whole lumps. What is left over is the chance of one more, so a vein of two pays the same on
    /// average as one of twenty.
    /// </summary>
    public int RollExtra(int usual, float share)
    {
        var extra = usual * share;
        var whole = (int) extra;
        return _random.Prob(Math.Clamp(extra - whole, 0f, 1f)) ? whole + 1 : whole;
    }
}
