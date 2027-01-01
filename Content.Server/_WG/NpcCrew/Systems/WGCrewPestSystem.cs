using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Picks vermin for pest hunters to chase down and hands each to numob as an attack command, so numob's combat
/// subtree runs it down. One hunter to a pest, by numob's errand claim.
/// </summary>
public sealed partial class WGCrewPestSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;

    /// <summary>The issuer of a pest hunter's attack command.</summary>
    public const string Issuer = "crew-pest";

    private float _timer;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _timer += frameTime;
        if (_timer < 1f)
            return;
        _timer = 0f;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGCrewPestHunterComponent, WGCrewComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var hunter, out var crew, out var xform))
        {
            // A real hostile, or another command, ends the hunt.
            if (hunter.Target is { } current && (!StillHunting(uid, hunter, current) || _commands.AttackTarget(uid) != current
                    || _weapons.PickTarget(uid) is { } threat && threat != current))
                EndHunt(uid, hunter, current);
            if (hunter.Target != null || now < hunter.NextLook)
                continue;
            hunter.NextLook = now + hunter.Interval;
            // A command from anyone else, a fight or a stray off its ship comes first. Asleep, it would only hold the pest
            // from janitors who are awake.
            if (!_mobs.IsAlive(uid) || HasComp<ActorComponent>(uid) || _weapons.HasLiveThreat(uid)
                || _commands.Kind(uid) != MobCommandKind.None
                || crew.Post?.EntityId is not { } home || xform.GridUid != home || !_crew.IsAwake(uid)
                || !_random.Prob(hunter.Chance))
                continue;
            if (FindPest(uid, hunter, xform) is not { } pest
                || !_errands.TryClaim(uid, pest, MobClaimPurpose.Hunt, time: hunter.HuntTime))
                continue;

            if (!_commands.Command(uid, MobCommand.Attack(pest, hunter.HuntTime, Issuer)))
            {
                _errands.Release(uid, pest);
                continue;
            }

            hunter.Target = pest;
            hunter.Until = now + hunter.HuntTime;
        }
    }

    /// <summary>Whether a hunt is still worth going on with: the pest alive, on its ship, and time left.</summary>
    private bool StillHunting(EntityUid hunter, WGCrewPestHunterComponent comp, EntityUid target)
    {
        return _timing.CurTime < comp.Until && !TerminatingOrDeleted(target) && _mobs.IsAlive(target)
            && _mobs.IsAlive(hunter) && Transform(target).GridUid == Transform(hunter).GridUid;
    }

    /// <summary>Calls the hunt off: its attack command, if it is still the hunt's, and its claim on the pest.</summary>
    private void EndHunt(EntityUid uid, WGCrewPestHunterComponent hunter, EntityUid pest)
    {
        _commands.Clear(uid, Issuer);
        _errands.Release(uid, pest);
        hunter.Target = null;
    }

    /// <summary>The nearest pest it can see within range that nobody else is already after.</summary>
    private EntityUid? FindPest(EntityUid uid, WGCrewPestHunterComponent hunter, TransformComponent xform)
    {
        EntityUid? best = null;
        var distance = hunter.Range * hunter.Range;
        var here = _transform.GetWorldPosition(xform);
        var mobs = EntityQueryEnumerator<Content.Shared.Mobs.Components.MobStateComponent, MetaDataComponent, TransformComponent>();
        while (mobs.MoveNext(out var other, out _, out var meta, out var there))
        {
            if (there.GridUid != xform.GridUid || meta.EntityPrototype is not { } proto
                || !hunter.Pests.Contains(proto.ID) || !_mobs.IsAlive(other) || HasComp<ActorComponent>(other))
                continue;
            var squared = (_transform.GetWorldPosition(there) - here).LengthSquared();
            if (squared >= distance || !_weapons.CanSee(uid, other) || !_errands.Free(uid, other))
                continue;
            best = other;
            distance = squared;
        }
        return best;
    }
}
