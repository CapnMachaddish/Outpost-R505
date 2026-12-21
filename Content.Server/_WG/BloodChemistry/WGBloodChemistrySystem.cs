using Content.Server._WG.BioAugments;
using Content.Server._WG.BloodColour;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodChemistry;

/// <summary>
/// Resolves a body's blood chemistry from its blood reagent, applies the chemistry picked in a profile and runs the
/// chemistry's natural routes on each bloodstream regeneration step.
/// </summary>
public sealed partial class WGBloodChemistrySystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private WolfmedLifeSystem _wolfmedLife = default!;

    private readonly Dictionary<string, WGBloodChemistryPrototype> _byReagent = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HyposprayComponent, WGHyposprayInjectedEvent>(OnHyposprayInjected);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<SolutionContainerManagerComponent, ProfileLoadFinishedEvent>(OnProfileLoadFinished,
            before: new[] { typeof(WGBloodColourSystem) });
        LoadChemistries();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGBloodChemistryPrototype>())
            LoadChemistries();
    }

    /// <summary>Runs before the blood colour system, which records the reagent its colour was set for.</summary>
    private void OnProfileLoadFinished(Entity<SolutionContainerManagerComponent> ent, ref ProfileLoadFinishedEvent args)
    {
        if (args.Profile != null)
            Apply(ent.Owner, args.Profile.BloodChemistry);
    }

    /// <summary>Indexes the chemistries by blood reagent and logs every rule the set breaks.</summary>
    private void LoadChemistries()
    {
        _byReagent.Clear();
        var restorers = new Dictionary<string, string>();
        var species = new Dictionary<ProtoId<SpeciesPrototype>, string>();
        var fallbacks = 0;

        foreach (var chemistry in ProtoMan.EnumeratePrototypes<WGBloodChemistryPrototype>())
        {
            IndexReagent(chemistry, chemistry.Reagent.Id);
            foreach (var other in chemistry.OtherReagents)
                IndexReagent(chemistry, other.Id);

            foreach (var reagent in chemistry.Restoration)
            {
                if (!restorers.TryAdd(reagent.Id, chemistry.ID))
                    Log.Error($"wgBloodChemistry {chemistry.ID}: restoration chemical {reagent.Id} already restores {restorers[reagent.Id]}");
            }

            foreach (var native in chemistry.Species)
            {
                if (!species.TryAdd(native, chemistry.ID))
                    Log.Error($"wgBloodChemistry {chemistry.ID}: species {native.Id} is already native to {species[native]}");
            }

            if (chemistry.Fallback)
                fallbacks++;
        }

        if (fallbacks != 1)
            Log.Error($"wgBloodChemistry: {fallbacks} chemistries set fallback; exactly one must");
    }

    /// <summary>Maps a blood reagent to its chemistry; a reagent two chemistries name is an error.</summary>
    private void IndexReagent(WGBloodChemistryPrototype chemistry, string reagent)
    {
        if (!_byReagent.TryAdd(reagent, chemistry))
            Log.Error($"wgBloodChemistry {chemistry.ID}: reagent {reagent} is already the blood of {_byReagent[reagent].ID}");
    }

    /// <summary>The chemistry of a body's blood, or null for blood no chemistry names (zombie blood, hydraulic fluid).</summary>
    public WGBloodChemistryPrototype? GetChemistry(EntityUid uid, BloodstreamComponent? bloodstream = null)
    {
        if (!Resolve(uid, ref bloodstream, false))
            return null;

        return _byReagent.GetValueOrDefault(bloodstream.BloodReagent.Id);
    }

    /// <summary>Whether a reagent is one of the restoration chemicals of the body's chemistry.</summary>
    public bool Restores(EntityUid body, string reagent)
    {
        return GetChemistry(body) is { } chemistry && chemistry.Restoration.Contains(reagent);
    }

    /// <summary>
    /// Gives a mob the blood of a picked chemistry, or with null restores its native blood. A pick is ignored for a
    /// body whose blood no chemistry names or whose own chemistry is locked.
    /// </summary>
    public void Apply(Entity<BloodstreamComponent?> ent, ProtoId<WGBloodChemistryPrototype>? pick)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        var picked = CompOrNull<WGBloodChemistryComponent>(ent);
        if (pick == null)
        {
            Restore((ent, ent.Comp), picked);
            return;
        }

        if (!ProtoMan.TryIndex(pick.Value, out var chosen)
            || !_byReagent.TryGetValue(ent.Comp.BloodReagent.Id, out var current)
            || current.Locked)
            return;

        var nativeReagent = picked?.NativeReagent ?? ent.Comp.BloodReagent;
        if (!_byReagent.TryGetValue(nativeReagent.Id, out var native) || native.Locked)
            return;

        // The mob's own chemistry is no pick, whichever of its reagents the mob has: an Avali keeps AvaliBlood.
        if (chosen.ID == native.ID)
        {
            Restore((ent, ent.Comp), picked);
            return;
        }

        if (chosen.ID == current.ID)
            return;

        picked = EnsureComp<WGBloodChemistryComponent>(ent);
        picked.Chemistry = pick.Value;
        picked.NativeReagent = nativeReagent;
        _bloodstream.ChangeBloodReagent(ent, chosen.Reagent.Id, ent.Comp);
    }

    /// <summary>Forgets a mob's pick and, if it still has the picked blood, changes it back to its native blood.</summary>
    private void Restore(Entity<BloodstreamComponent> ent, WGBloodChemistryComponent? picked)
    {
        if (picked == null)
            return;

        var native = picked.NativeReagent;
        var chosen = picked.Chemistry;
        RemComp<WGBloodChemistryComponent>(ent);

        // Blood that changed again since the pick, such as a zombie's, is not the pick's to undo.
        if (GetChemistry(ent, ent.Comp)?.ID == chosen.Id)
            _bloodstream.ChangeBloodReagent(ent, native.Id, ent.Comp);
    }

    /// <summary>
    /// Adds the blood of every natural route of the body's chemistry whose condition holds. Called from the bloodstream's
    /// regeneration step, which has already checked the body is due, no dormant NPC, alive, short of blood and no hemophage.
    /// Nothing runs while a requirement on the body's species fails.
    /// </summary>
    public void NaturalRegen(EntityUid uid, BloodstreamComponent bloodstream)
    {
        if (GetChemistry(uid, bloodstream) is not { Routes.Count: > 0 } chemistry
            || !MeetsSpeciesRequirements(uid, bloodstream, chemistry))
            return;

        float? factor = null;
        foreach (var route in chemistry.Routes)
        {
            if (!Holds(uid, bloodstream, route))
                continue;

            factor ??= _wolfmedLife.BloodRegenFactor(uid);
            AddAndSpend(uid, bloodstream, route, factor.Value);
        }
    }

    /// <summary>Whether the body meets every requirement listing its species; a body without a species meets them all.</summary>
    private bool MeetsSpeciesRequirements(EntityUid uid, BloodstreamComponent bloodstream, WGBloodChemistryPrototype chemistry)
    {
        if (chemistry.SpeciesRequirements.Count == 0 || !TryComp(uid, out HumanoidAppearanceComponent? appearance))
            return true;

        foreach (var requirement in chemistry.SpeciesRequirements)
        {
            if (requirement.Species.Contains(appearance.Species) && !Holds(uid, bloodstream, requirement.Condition))
                return false;
        }

        return true;
    }
}
