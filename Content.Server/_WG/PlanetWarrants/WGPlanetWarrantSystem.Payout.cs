using System.Linq;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.RoundSetup;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.PlanetWarrants;

/// <summary>
/// Who takes a planetary warrant: the players who hurt the target in person, and the members of their crews in the
/// round, never bystanders. They share the bounty evenly and each gains standing with the warrant's contractor.
/// </summary>
public sealed partial class WGPlanetWarrantSystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private WGCrewSystem _npcCrew = default!;
    [Dependency] private WGRoundSetupSystem _crews = default!;
    [Dependency] private WGEncounterBountySystem _bounties = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private SharedMindSystem _mind = default!;

    private void InitializePayout()
    {
        // Before the damage lands, while it still names who dealt it: body-part routing re-applies it without.
        SubscribeLocalEvent<WGPlanetWarrantTargetComponent, BeforeDamageChangedEvent>(OnTargetDamaged,
            before: [typeof(WoundDamageRoutingSystem)]);
        SubscribeLocalEvent<WGPlanetWarrantCrewmanComponent, BeforeDamageChangedEvent>(OnCrewmanDamaged,
            before: [typeof(WoundDamageRoutingSystem)]);
        SubscribeLocalEvent<WGPlanetWarrantTargetComponent, MobStateChangedEvent>(OnTargetMobState);
        SubscribeLocalEvent<WGPlanetWarrantCrewmanComponent, MobStateChangedEvent>(OnCrewmanMobState);
    }

    /// <summary>
    /// Who a warrant would pay now: every player who hurt the target, and every member of their crews in the round.
    /// </summary>
    public List<ICommonSession> Recipients(WGPlanetWarrantTargetComponent warrant)
    {
        var found = new Dictionary<NetUserId, ICommonSession>();
        foreach (var user in warrant.Damagers)
        {
            if (_players.TryGetSessionById(user, out var session))
                found[user] = session;

            foreach (var (mate, _) in _crews.CrewInRound(user))
            {
                if (_players.TryGetSessionById(mate, out var mateSession))
                    found[mate] = mateSession;
            }
        }

        return found.Values.ToList();
    }

    private void OnTargetDamaged(Entity<WGPlanetWarrantTargetComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!args.Cancelled)
            NoteDamage(ent.Comp, ent.Owner, args.Damage, args.Origin);
    }

    private void OnCrewmanDamaged(Entity<WGPlanetWarrantCrewmanComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!args.Cancelled && TryComp<WGPlanetWarrantTargetComponent>(ent.Comp.Target, out var warrant))
            NoteDamage(warrant, ent.Owner, args.Damage, args.Origin);
    }

    /// <summary>A player who hurts the target in person has a hand in taking it.</summary>
    private void NoteDamage(WGPlanetWarrantTargetComponent warrant, EntityUid hurt, DamageSpecifier damage, EntityUid? origin)
    {
        if (warrant.Closed || origin is not { } source || !damage.AnyPositive())
            return;

        // A beam names the gun as its origin; the attacker is whoever holds it.
        var attacker = _npcCrew.Wielder(source);
        if (attacker == hurt || !TryComp<ActorComponent>(attacker, out var actor))
            return;

        warrant.Damagers.Add(actor.PlayerSession.UserId);
    }

    private void OnTargetMobState(Entity<WGPlanetWarrantTargetComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            Claim(ent.Owner, ent.Comp);
    }

    /// <summary>A wanted vehicle whose whole crew is dead is taken.</summary>
    private void OnCrewmanMobState(Entity<WGPlanetWarrantCrewmanComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || !TryComp<WGPlanetWarrantTargetComponent>(ent.Comp.Target, out var warrant)
            || warrant.Closed || !warrant.Crew.All(member => TerminatingOrDeleted(member) || _mobs.IsDead(member)))
            return;

        Claim(ent.Comp.Target, warrant);
    }

    /// <summary>Pays the warrant to those who took the target, takes it off the board and lets the world post another.</summary>
    private void Claim(EntityUid target, WGPlanetWarrantTargetComponent warrant)
    {
        if (warrant.Closed)
            return;

        warrant.Closed = true;
        var contract = warrant.Contract;
        RemoveContract(warrant);
        Pay(target, warrant, contract);
        ReleaseCrew(warrant);
        if (!TerminatingOrDeleted(target))
            RemCompDeferred<WGPlanetWarrantTargetComponent>(target);

        Reopen(warrant.Ground);
    }

    /// <summary>
    /// Shares the bounty evenly among the recipients with an account. What an even split leaves over, and any share
    /// that will not go in, rides on the next share paid.
    /// </summary>
    private void Pay(EntityUid target, WGPlanetWarrantTargetComponent warrant, uint? contract)
    {
        var paid = Recipients(warrant);
        paid.RemoveAll(session => !_bounties.Payable(session));
        if (paid.Count == 0 || warrant.Bounty <= 0)
        {
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"Planetary warrant {contract} ({warrant.Name}) on {ToPrettyString(target):entity} was taken with nobody to pay");
            return;
        }

        var share = warrant.Bounty / paid.Count;
        var carry = warrant.Bounty - share * paid.Count;
        foreach (var session in paid)
        {
            var amount = share + carry;
            if (amount <= 0)
                continue;

            if (!_bounties.Deposit(session, amount, warrant.Name))
            {
                carry = amount;
                continue;
            }

            carry = 0;
            GrantStanding(session, warrant);
            _chat.DispatchServerMessage(session, Loc.GetString("wg-planet-warrant-paid",
                ("name", warrant.Name), ("world", warrant.World), ("amount", amount)));
            _adminLog.Add(LogType.Action, LogImpact.Medium,
                $"{session.Name} was paid {amount} thalers for planetary warrant {contract} ({warrant.Name}) on {ToPrettyString(target):entity}");
        }

        if (carry > 0)
        {
            _adminLog.Add(LogType.Action, LogImpact.Medium,
                $"{carry} thalers of planetary warrant {contract} ({warrant.Name}) on {ToPrettyString(target):entity} could not be paid to anyone");
        }
    }

    /// <summary>Standing with the warrant's contractor for the character a paid player plays, ghost or not.</summary>
    private void GrantStanding(ICommonSession session, WGPlanetWarrantTargetComponent warrant)
    {
        if (warrant.Standing == 0 || !_mind.TryGetMind(session.UserId, out var mind) || mind.Value.Comp.CharacterName is not { } name)
            return;

        _contracts.GrantStanding(new WGContractHolder(session.UserId, name), warrant.Contractor.Id, warrant.Standing,
            Loc.GetString("wg-planet-warrant-standing-served", ("name", warrant.Name)));
    }
}
