using System.Linq;
using Content.Server._WG.Contracts;
using Content.Server._WG.PlanetComms;
using Content.Server._WG.PlanetSignals;
using Content.Server._WG.Planets;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.PlanetWarrants;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlanetWarrants;

/// <summary>
/// Repairing a world's wrecked comms mast pays the crew that did it, once a cooldown, and gives away where every open
/// warrant on the world is: marked on its radars and radioed to that crew.
/// </summary>
public sealed partial class WGPlanetWarrantSystem
{
    private static readonly ProtoId<WGContractorPrototype> RestorationContractor = "WGContractorColonialDevelopment";

    private void InitializeRestoration()
    {
        SubscribeLocalEvent<WGPlanetCommsRestoredEvent>(OnCommsRestored);
    }

    private void OnCommsRestored(WGPlanetCommsRestoredEvent args)
    {
        if (WorldOf(args.Ground) is not { } world)
            return;

        var targets = Reveal(args.Ground);
        var crew = args.Actor is { } actor && TryComp<ActorComponent>(actor, out var who)
            ? RestorationCrew(who.PlayerSession.UserId)
            : new List<ICommonSession>();
        foreach (var session in crew)
        {
            _chat.DispatchServerMessage(session, Loc.GetString("wg-planet-warrant-restored-targets",
                ("world", MetaData(args.Ground).EntityName), ("count", targets.Count)));
            foreach (var (name, uid) in targets)
            {
                var at = _transform.GetMapCoordinates(uid).Position.Floored();
                _chat.DispatchServerMessage(session, Loc.GetString("wg-planet-warrant-restored-target",
                    ("name", name), ("x", at.X), ("y", at.Y)));
            }
        }

        var state = EnsureWorld(args.Ground, world);
        var now = _timing.CurTime;
        crew.RemoveAll(session => !_bounties.Payable(session));
        if (crew.Count == 0 || now < state.NextRestorationPay)
            return;

        state.NextRestorationPay = now + world.RestorationCooldown;
        var bounty = _random.Next(world.RestorationBounty.X, Math.Max(world.RestorationBounty.X, world.RestorationBounty.Y) + 1)
                     / BountyStep * BountyStep;
        PayRestoration(args.Ground, crew, bounty, world.RestorationStanding);
    }

    /// <summary>Marks every open warrant on a world on its radars.</summary>
    public List<(string Name, int X, int Y)> RevealOn(EntityUid ground)
    {
        return Reveal(ground).Select(target =>
        {
            var at = _transform.GetMapCoordinates(target.Target).Position.Floored();
            return (target.Name, at.X, at.Y);
        }).ToList();
    }

    /// <summary>Marks every open warrant on a world on its radars; their names and targets, by name.</summary>
    private List<(string Name, EntityUid Target)> Reveal(EntityUid ground)
    {
        var found = new List<(string, EntityUid)>();
        var query = AllEntityQuery<WGPlanetWarrantTargetComponent>();
        while (query.MoveNext(out var uid, out var warrant))
        {
            if (warrant.Closed || warrant.Ground != ground)
                continue;

            EnsureComp<WGPlanetSignalRevealedComponent>(uid).Name = warrant.Name;
            found.Add((warrant.Name, uid));
        }

        found.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
        return found;
    }

    /// <summary>The repairer and the members of their crew in the round.</summary>
    private List<ICommonSession> RestorationCrew(NetUserId user)
    {
        var found = new Dictionary<NetUserId, ICommonSession>();
        if (_players.TryGetSessionById(user, out var session))
            found[user] = session;

        foreach (var (mate, _) in _crews.CrewInRound(user))
        {
            if (_players.TryGetSessionById(mate, out var mateSession))
                found[mate] = mateSession;
        }

        return found.Values.ToList();
    }

    /// <summary>Shares the repair's bounty evenly; a remainder, or a share that will not go in, rides on the next.</summary>
    private void PayRestoration(EntityUid ground, List<ICommonSession> paid, int bounty, int standing)
    {
        var world = MetaData(ground).EntityName;
        var share = bounty / paid.Count;
        var carry = bounty - share * paid.Count;
        foreach (var session in paid)
        {
            var amount = share + carry;
            if (amount <= 0)
                continue;

            if (!_bounties.Deposit(session, amount, world))
            {
                carry = amount;
                continue;
            }

            carry = 0;
            if (standing != 0 && _mind.TryGetMind(session.UserId, out var mind) && mind.Value.Comp.CharacterName is { } name)
                _contracts.GrantStanding(new WGContractHolder(session.UserId, name), RestorationContractor.Id, standing,
                    Loc.GetString("wg-planet-warrant-standing-restored", ("world", world)));

            _chat.DispatchServerMessage(session, Loc.GetString("wg-planet-warrant-restored-paid", ("world", world), ("amount", amount)));
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{session.Name} was paid {amount} thalers for repairing the comms of {world}");
        }

        if (carry > 0)
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{carry} thalers for repairing the comms of {world} could not be paid to anyone");
    }
}
