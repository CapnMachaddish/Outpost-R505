using Content.Server.DoAfter;
using Content.Server.Popups;
using Content.Shared._WG.Performance; // WOLFGATE(Performance)
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Audio;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing; // WOLFGATE(Performance)
using Robust.Shared.Utility;

namespace Content.Server.Fluids.EntitySystems;

public sealed partial class DrainSystem : SharedDrainSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private SharedAmbientSoundSystem _ambientSoundSystem = default!;
    [Dependency] private SharedAudioSystem _audioSystem = default!;
    [Dependency] private PopupSystem _popupSystem = default!;
    [Dependency] private TagSystem _tagSystem = default!;
    [Dependency] private DoAfterSystem _doAfterSystem = default!;
    [Dependency] private PuddleSystem _puddleSystem = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    [Dependency] private Content.Server._WG.Liquids.WGBasinSystem _wgBasins = default!; // WOLFGATE(Liquids)

    private readonly HashSet<Entity<PuddleComponent>> _puddles = new();

    // Mono
    private float _updateInterval = 1f;
    // private float _updateAccumulator = 0f; // WOLFGATE(Performance): each drain takes its own tick
    [Dependency] private IGameTiming _wgTiming = default!; // WOLFGATE(Performance)
    private readonly WGTickBuckets _wgDue = new(); // WOLFGATE(Performance)

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DrainComponent, GetVerbsEvent<Verb>>(AddEmptyVerb);
        SubscribeLocalEvent<DrainComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<DrainComponent, AfterInteractUsingEvent>(OnInteract);
        SubscribeLocalEvent<DrainComponent, DrainDoAfterEvent>(OnDoAfter);
    }

    private void AddEmptyVerb(Entity<DrainComponent> entity, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Using == null)
            return;

        if (!TryComp(args.Using, out SpillableComponent? spillable) ||
            !TryComp(args.Target, out DrainComponent? drain))
            return;

        var used = args.Using.Value;
        var target = args.Target;
        Verb verb = new()
        {
            Text = Loc.GetString("drain-component-empty-verb-inhand", ("object", Name(used))),
            Act = () =>
            {
                Empty(used, spillable, target, drain);
            },
            Impact = LogImpact.Low,
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png"))

        };
        args.Verbs.Add(verb);
    }

    private void Empty(EntityUid container, SpillableComponent spillable, EntityUid target, DrainComponent drain)
    {
        // Find the solution in the container that is emptied
        if (!_solutionContainerSystem.TryGetDrainableSolution(container, out var containerSoln, out var containerSolution) || containerSolution.Volume == FixedPoint2.Zero)
        {
            _popupSystem.PopupEntity(
                Loc.GetString("drain-component-empty-verb-using-is-empty-message", ("object", container)),
                container);
            return;
        }

        // try to find the drain's solution
        if (!_solutionContainerSystem.ResolveSolution(target, drain.SolutionName, ref drain.Solution, out var drainSolution)) // Monolith
        {
            return;
        }

        // Try to transfer as much solution as possible to the drain

        var amountToPutInDrain = drainSolution.AvailableVolume;
        var amountToSpillOnGround = containerSolution.Volume - drainSolution.AvailableVolume;

        if (amountToPutInDrain > 0)
        {
            var solutionToPutInDrain = _solutionContainerSystem.SplitSolution(containerSoln.Value, amountToPutInDrain);
            _solutionContainerSystem.TryAddSolution(drain.Solution.Value, solutionToPutInDrain);

            _audioSystem.PlayPvs(drain.ManualDrainSound, target);
            _ambientSoundSystem.SetAmbience(target, true);
        }


        // Spill the remainder.

        if (amountToSpillOnGround > 0)
        {
            var solutionToSpill = _solutionContainerSystem.SplitSolution(containerSoln.Value, amountToSpillOnGround);
            _puddleSystem.TrySpillAt(Transform(target).Coordinates, solutionToSpill, out _);
            _popupSystem.PopupEntity(
                Loc.GetString("drain-component-empty-verb-target-is-full-message", ("object", target)),
                container);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Mono
        // WOLFGATE(Performance) START: each drain takes its own tick of the second, not all on one
        // _updateAccumulator += frameTime;
        // if (_updateAccumulator < _updateInterval)
        //     return;
        // _updateAccumulator -= _updateInterval;
        if (_wgDue.Begin(_wgTiming.CurTick, WGTickSpread.Period(_wgTiming, _updateInterval)))
        {
            var query = EntityQueryEnumerator<DrainComponent, SolutionContainerManagerComponent>();
            while (query.MoveNext(out var drainUid, out _, out _))
            {
                _wgDue.Add(drainUid);
            }
        }

        var managerQuery = GetEntityQuery<SolutionContainerManagerComponent>();

        // var query = EntityQueryEnumerator<DrainComponent>();
        // while (query.MoveNext(out var uid, out var drain))
        foreach (var uid in _wgDue.Due)
        {
            if (!TryComp(uid, out DrainComponent? drain) || Paused(uid) || _wgTiming.CurTime < drain.WGIdleUntil)
                continue;
            // WOLFGATE END

            if (!managerQuery.TryGetComponent(uid, out var manager))
                continue;

            // Best to do this one every second rather than once every tick...
            if (!_solutionContainerSystem.ResolveSolution((uid, manager), drain.SolutionName, ref drain.Solution, out var drainSolution)) // Monolith
                continue;

            var initialVolume = drainSolution.Volume; // Mono

            if (drainSolution.Volume <= 0 && !drain.AutoDrain)
            {
                _ambientSoundSystem.SetAmbience(uid, false);
                continue;
            }

            // Remove a bit from the buffer
            if (drain.UnitsDestroyedPerSecond > 0 && drainSolution.Volume > 0) // Mono // WOLFGATE(Performance): an empty buffer has nothing to lose
                _solutionContainerSystem.SplitSolution(drain.Solution.Value, (drain.UnitsDestroyedPerSecond * _updateInterval));

            // This will ensure that UnitsPerSecond is per second...
            var amount = drain.UnitsPerSecond * _updateInterval;

            if (drain.AutoDrain)
            {
                // WOLFGATE(Liquids) START: a floor drain fitted in a basin draws from its shared volume first
                if (_wgBasins.DrawUnder(uid, FixedPoint2.Min(FixedPoint2.New(amount), drainSolution.AvailableVolume)) is { } sample)
                {
                    _solutionContainerSystem.ForceAddSolution(drain.Solution.Value, sample);
                    _ambientSoundSystem.SetAmbience(uid, true);
                    continue;
                }
                // WOLFGATE END

                _puddles.Clear();
                if (drainSolution.Volume > 0 || WGPuddleNear(uid, drain.Range)) // WOLFGATE(Performance): most empty drains have no puddle anywhere near
                _lookup.GetEntitiesInRange(Transform(uid).Coordinates, drain.Range, _puddles, LookupFlags.Uncontained); // WOLFGATE(Performance): puddles are never in containers

                if (_puddles.Count == 0 && drainSolution.Volume <= 0)
                {
                    drain.WGIdleUntil = _wgTiming.CurTime + TimeSpan.FromSeconds(5); // WOLFGATE(Performance): a dry drain searches less often
                    _ambientSoundSystem.SetAmbience(uid, false);
                    continue;
                }

                _ambientSoundSystem.SetAmbience(uid, true);

                amount /= _puddles.Count;

                foreach (var puddle in _puddles)
                {
                    // Queue the solution deletion if it's empty. EvaporationSystem might also do this
                    // but queuedelete should be pretty safe.
                    if (!_solutionContainerSystem.ResolveSolution(puddle.Owner, puddle.Comp.SolutionName, ref puddle.Comp.Solution, out var puddleSolution))
                    {
                        EntityManager.QueueDeleteEntity(puddle);
                        continue;
                    }

                    // Removes the lowest of:
                    // the drain component's units per second adjusted for # of puddles
                    // the puddle's remaining volume (making it cleanly zero)
                    // the drain's remaining volume in its buffer.
                    var transferSolution = _solutionContainerSystem.SplitSolution(puddle.Comp.Solution.Value,
                        FixedPoint2.Min(FixedPoint2.New(amount), puddleSolution.Volume, drainSolution.AvailableVolume));

                    drainSolution.AddSolution(transferSolution, _prototypeManager);

                    if (puddleSolution.Volume <= 0)
                    {
                        QueueDel(puddle);
                    }
                }
            }

            if (initialVolume != drain.Solution.Value.Comp.Solution.Volume) // Mono
                _solutionContainerSystem.UpdateChemicals(drain.Solution.Value);
        }
    }

    private void OnExamined(Entity<DrainComponent> entity, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange ||
            !HasComp<SolutionContainerManagerComponent>(entity) ||
            !_solutionContainerSystem.ResolveSolution(entity.Owner, entity.Comp.SolutionName, ref entity.Comp.Solution, out var drainSolution)) // Monolith
        {
            return;
        }

        var text = drainSolution.AvailableVolume != 0
            ? Loc.GetString("drain-component-examine-volume", ("volume", drainSolution.AvailableVolume))
            : Loc.GetString("drain-component-examine-hint-full");
        args.PushMarkup(text);
    }

    private void OnInteract(Entity<DrainComponent> entity, ref AfterInteractUsingEvent args)
    {
        if (!args.CanReach || args.Target == null ||
            !_tagSystem.HasTag(args.Used, DrainComponent.PlungerTag) ||
            !_solutionContainerSystem.ResolveSolution(args.Target.Value, entity.Comp.SolutionName, ref entity.Comp.Solution, out var drainSolution)) // Monolith
        {
            return;
        }

        if (drainSolution.AvailableVolume > 0)
        {
            _popupSystem.PopupEntity(Loc.GetString("drain-component-unclog-notapplicable", ("object", args.Target.Value)), args.Target.Value);
            return;
        }

        _audioSystem.PlayPvs(entity.Comp.PlungerSound, entity);


        var doAfterArgs = new DoAfterArgs(EntityManager, args.User, entity.Comp.UnclogDuration, new DrainDoAfterEvent(), entity, args.Target, args.Used)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            BreakOnHandChange = true
        };

        _doAfterSystem.TryStartDoAfter(doAfterArgs);
    }

    private void OnDoAfter(Entity<DrainComponent> entity, ref DrainDoAfterEvent args)
    {
        if (args.Target == null)
            return;

        if (!_random.Prob(entity.Comp.UnclogProbability))
        {
            _popupSystem.PopupEntity(Loc.GetString("drain-component-unclog-fail", ("object", args.Target.Value)), args.Target.Value);
            return;
        }


        if (!_solutionContainerSystem.ResolveSolution(args.Target.Value, entity.Comp.SolutionName, ref entity.Comp.Solution)) // Monolith
        {
            return;
        }


        _solutionContainerSystem.RemoveAllSolution(entity.Comp.Solution.Value);
        _audioSystem.PlayPvs(entity.Comp.UnclogSound, args.Target.Value);
        _popupSystem.PopupEntity(Loc.GetString("drain-component-unclog-success", ("object", args.Target.Value)), args.Target.Value);
    }
}
