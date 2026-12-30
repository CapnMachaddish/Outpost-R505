using Content.Server._Mono.Traits;
using Content.Server._WG.Cloning;
using Content.Server.Jobs;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Cloning;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.Server._Mono.Cloning;

// Making a record and growing a body from it, apart from the scanner and the pod, for anything else that brings a
// character back.
public sealed partial class GeneticCloningSystem
{
    [Dependency] private MobStateSystem _wgMobState = default!;

    /// <summary>Records a humanoid body as it is now, with none of the scanner's checks.</summary>
    public GeneticRecord Snapshot(EntityUid body, EntityUid mindId, float failChance = 0f)
    {
        var humanoid = Comp<HumanoidAppearanceComponent>(body);
        var record = new GeneticRecord
        {
            Mind = mindId,
            Name = MetaData(body).EntityName,
            Species = humanoid.Species,
            Appearance = _serialization.CreateCopy(humanoid, notNullableOverride: true),
            Mass = CompOrNull<PhysicsComponent>(body)?.FixturesMass ?? 0f,
            HasBankAccount = HasComp<BankAccountComponent>(body),
            ScannedAt = _timing.CurTime,
            FailChance = failChance,
            WgTemplate = _wgCloneTemplate.Capture(body),
        };

        foreach (var comp in AllComps(body))
        {
            if (comp is ITransferredByCloning)
                record.TransferredComponents.Add(_serialization.CreateCopy(comp, notNullableOverride: true));
        }

        return record;
    }

    /// <summary>Grows the recorded character's body at a place. Nobody is in it yet.</summary>
    public EntityUid Grow(GeneticRecord record, SpeciesPrototype species, MapCoordinates where)
    {
        var mob = Spawn(species.Prototype, where);
        ApplyAppearance(mob, record.Appearance);
        // The traits below replace limbs of the body the clone ends up with.
        _wgCloneTemplate.ApplyBody(mob, record.WgTemplate);

        if (record.HasBankAccount)
            EnsureComp<BankAccountComponent>(mob);

        foreach (var comp in record.TransferredComponents)
        {
            var copy = _serialization.CreateCopy(comp, notNullableOverride: true);
            AddComp(mob, copy, overwrite: true);
        }

        // A trait's components come from the profile at spawn, so they are added again here.
        if (TryComp<AppliedTraitsComponent>(mob, out var traits))
        {
            foreach (var traitId in traits.Traits)
            {
                if (!_prototype.TryIndex(traitId, out var trait))
                    continue;

                EntityManager.AddComponents(mob, trait.Components, removeExisting: false);
                // A second damage buff joins the first, as at spawn.
                _wgDamageBuffs.Merge(mob, trait.Components);
            }
        }

        // Stands in for CloningEvent, which needs the source body.
        _wgCloneTemplate.Apply(mob, record.WgTemplate);
        _metaSystem.SetEntityName(mob, record.Name);
        EnsureComp<WGGrownBodyComponent>(mob).Mind = record.Mind;
        return mob;
    }

    /// <summary>
    /// Whether a body grown for a mind is alive somewhere, with anyone in it or not, in a pod or out of it.
    /// <paramref name="gathered"/> counts only one its owner came back in by themselves.
    /// </summary>
    public bool HasLivingBody(EntityUid mindId, bool gathered = false)
    {
        var query = AllEntityQuery<WGGrownBodyComponent>();
        while (query.MoveNext(out var uid, out var grown))
        {
            if (grown.Mind == mindId && (grown.Gathered || !gathered) && !TerminatingOrDeleted(uid) && !_wgMobState.IsDead(uid))
                return true;
        }

        return false;
    }

    /// <summary>Gives a new body the components its owner's job adds at spawn.</summary>
    public void AddJobComponents(EntityUid mob, EntityUid mindId)
    {
        if (!_jobs.MindTryGetJob(mindId, out var job))
            return;

        foreach (var special in job.Special)
        {
            if (special is AddComponentSpecial)
                special.AfterEquip(mob);
        }
    }
}
