using Content.Server.Cargo.Components;
using Content.Server.Body.Systems; // WOLFGATE(Species)
using Content.Server.Mind;
using Content.Shared._NF.Bank.Components; // Frontier
using Content.Shared._WG.RaceDiona; // WOLFGATE(RaceDiona)
using Content.Shared.Species.Components;
using Content.Shared.Body.Events;
using Content.Shared.Zombies;
using Content.Server.Zombies;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Species.Systems;

public sealed partial class NymphSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _protoManager= default!;
    [Dependency] private MindSystem _mindSystem = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ZombieSystem _zombie = default!;

    public override void Initialize()
    {
        base.Initialize();

        // WOLFGATE(Species): before the brain takes the mind along, as this organ is deleted
        SubscribeLocalEvent<NymphComponent, OrganRemovedFromBodyEvent>(OnRemovedFromPart, before: [typeof(BrainSystem)]);
    }

    private void OnRemovedFromPart(EntityUid uid, NymphComponent comp, ref OrganRemovedFromBodyEvent args)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        if (TerminatingOrDeleted(uid) || TerminatingOrDeleted(args.OldBody))
            return;

        if (!_protoManager.TryIndex<EntityPrototype>(comp.EntityPrototype, out var entityProto))
            return;

        // Get the organs' position & spawn a nymph there
        var coords = Transform(uid).Coordinates;
        var nymph = EntityManager.SpawnAtPosition(entityProto.ID, coords);

        if (HasComp<ZombieComponent>(args.OldBody)) // Zombify the new nymph if old one is a zombie
            _zombie.ZombifyEntity(nymph);

        if (comp.TransferMind == true && _mindSystem.TryGetMind(args.OldBody, out var mindId, out var mind))
        {
            // Move the mind if there is one and it's supposed to be transferred
            _mindSystem.TransferTo(mindId, nymph, mind: mind);


            // Frontier: bank account transfer, mob setup
            EnsureComp<CargoSellBlacklistComponent>(nymph);

            if (HasComp<BankAccountComponent>(args.OldBody))
                EnsureComp<BankAccountComponent>(nymph);
            // End Frontier
        }

        // WOLFGATE(RaceDiona) START: the nymph remembers which body it came from
        var split = new WGNymphSplitEvent(args.OldBody);
        RaiseLocalEvent(nymph, ref split);
        // WOLFGATE END

        // Delete the old organ
        QueueDel(uid);
    }
}
