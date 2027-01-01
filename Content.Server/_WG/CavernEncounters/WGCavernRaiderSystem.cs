using Content.Server.Stack;
using Content.Shared.Mobs;
using Robust.Shared.Random;

namespace Content.Server._WG.CavernEncounters;

/// <summary>
/// Tunnel raiders drop their scrap and cash when they die. Their fight, flight and hold-ups are numob's (the
/// CavernRaiders family) and NpcIntents', on <c>WGCavernRaiderCompound</c>.
/// </summary>
public sealed partial class WGCavernRaiderSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StackSystem _stack = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGCavernRaiderComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnMobStateChanged(Entity<WGCavernRaiderComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || ent.Comp.Dropped)
            return;

        ent.Comp.Dropped = true;
        var coords = Transform(ent).Coordinates;
        foreach (var loot in ent.Comp.Loot)
        {
            SpawnAttachedTo(loot, coords);
        }

        var cash = _random.Next(ent.Comp.CashMin, ent.Comp.CashMax + 1);
        if (cash > 0)
            _stack.SpawnMultiple("SpaceCash", cash, coords);
    }
}
