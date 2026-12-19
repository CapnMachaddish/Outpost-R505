using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server._WG.Underground;
using Content.Shared._WG.Contracts;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Preferences;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Server._WG.Contracts;

/// <summary>Bench recovery and cash-out compete for the same original token.</summary>
public sealed partial class WGContractSystem
{
    private Wire? WireFor(WGContract job) => job.Prototype == WireRecovery
        ? _wires.Values.FirstOrDefault(w => w.Job == job)
        : null;

    private bool CanRecoverWire(WGContract job, NetUserId user) =>
        WireFor(job) is { } wire && Live(wire) && !_crews.CrewMembers(user).Any(wire.Excluded.Contains);

    /// <summary>Only a sampled fix goes to the responding crew, even when the token is in a container.</summary>
    private void TrackWire(Wire wire, TimeSpan now)
    {
        if (now >= wire.NextPing)
        {
            var at = _transform.GetMapCoordinates(wire.Token);
            var position = new Vector2(MathF.Round(at.X / 100f), MathF.Round(at.Y / 100f)) * 100f;
            wire.Ping = new MapCoordinates(position, at.MapId);
            wire.NextPing = now + TimeSpan.FromSeconds(wire.Amount switch
            {
                >= 1_000_000 => 15,
                >= 250_000 => 30,
                _ => 45,
            });
            _dirty = true;
        }

        if (wire.Job is { } previous && Get(previous.Id) == previous)
            return;

        var template = _proto.Index<WGContractPrototype>(WireRecovery);
        if (!ContractorHomes().TryGetValue(template.Contractor, out var home))
            return;

        var firstOffer = wire.Job == null;
        wire.Job = new WGContract
        {
            Id = _nextId++,
            Prototype = WireRecovery,
            Home = home,
            Reward = wire.Fee,
            Duration = wire.Expires - now,
            Deadline = wire.Expires,
        };
        wire.Job.CustomTitle = Loc.GetString("wg-wire-case", ("id", wire.Job.Id));
        _meta.SetEntityName(wire.Token, Loc.GetString("wg-wire-token-number", ("id", wire.Job.Id)));
        _contracts.Add(wire.Job.Id, wire.Job);
        // Reposting an abandoned case must not restart the exclusive minute.
        if (firstOffer)
            DispatchResponse(wire.Job);
        _dirty = true;
    }

    private void UpdateWires(TimeSpan now)
    {
        if (_wires.Count == 0)
            return;

        foreach (var wire in _wires.Values.ToList())
        {
            if (wire.Saving)
                continue;

            if (!Live(wire))
                CloseWire(wire);
            else
                TrackWire(wire, now);
        }
    }

    private void CheckWireRecovery(WGContract job)
    {
        if (WireFor(job) is { Saving: true })
            return;

        if (job.User is not { } user || !CanRecoverWire(job, user) || WireFor(job) is not { } wire)
        {
            Void(job, "wg-wire-closed");
            return;
        }

        if (!CrewBodies(job).Any(b => OnStation(b, job.Home) && _hands.IsHolding(b, wire.Token)))
            return;

        CloseWire(wire, recovered: true);
        Complete(job);
    }

    private bool AtRook(EntityUid rook, EntityUid mob, EntityUid token) =>
        HasComp<WGHollowContactComponent>(rook) && StationOf("Underground") is { } home && OnStation(rook, home)
        && OnStation(mob, home) && _interaction.InRangeUnobstructed(mob, rook, 2.5f, popup: false)
        && _hands.GetActiveItem(mob) == token && IsIndependent(mob);

    private void StartLaundering(EntityUid rook, EntityUid mob, WGContractHolder who)
    {
        if (_hands.GetActiveItem(mob) is not { } token || !_wires.TryGetValue(token, out var wire)
            || !Live(wire) || who.User == wire.Owner.User || !AtRook(rook, mob, token))
        {
            Tell(who, Loc.GetString("wg-wire-invalid"));
            return;
        }

        if (_timing.CurTime < wire.Ready)
        {
            Tell(who, Loc.GetString("wg-wire-wait", ("seconds", (int) Math.Ceiling((wire.Ready - _timing.CurTime).TotalSeconds))));
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, mob, 15f, new WGLaunderDoAfterEvent(), token, rook, token)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 2.5f,
        });
    }

    private void OnLaunder(Entity<WGBlackwireTokenComponent> ent, ref WGLaunderDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } rook || !AtRook(rook, args.User, ent.Owner)
            || !_wires.TryGetValue(ent.Owner, out var wire) || !Live(wire) || _timing.CurTime < wire.Ready
            || HolderOf(args.User) is not { } receiver || receiver.User == wire.Owner.User)
            return;

        args.Handled = true;
        var net = wire.Amount - wire.Fee;
        if (!Account(args.User, receiver, out var slot, out var balance, out var persistent)
            || persistent != wire.Persistent || balance > int.MaxValue - net
            || _bank.ViperPaymentPending(wire.Owner.User))
        {
            Tell(receiver, Loc.GetString("wg-wire-bank"));
            return;
        }

        int? expected = null;
        if (_prefs.TryGetCachedPreferences(wire.Owner.User, out var prefs)
            && prefs.Characters.GetValueOrDefault(wire.Slot) is HumanoidCharacterProfile profile)
        {
            expected = profile.BankBalance;
            if (expected < _bank.ViperHold(wire.Owner.User, wire.Slot))
            {
                Tell(receiver, Loc.GetString("wg-wire-bank"));
                return;
            }
        }
        else if (!persistent)
        {
            Tell(receiver, Loc.GetString("wg-wire-bank"));
            return;
        }

        wire.Saving = true;
        var debit = new WGVgPayment(wire.Owner.User, wire.Slot, -wire.Amount, expected) { Fee = wire.Fee };
        var credit = new WGVgPayment(receiver.User, slot, net, balance);
        _ = SettleWire(wire, receiver, debit, credit);
    }

    /// <summary>Keep the hold and reject repeat presentations until both balance changes commit together.</summary>
    private async Task SettleWire(Wire wire, WGContractHolder receiver, WGVgPayment debit, WGVgPayment credit)
    {
        var paid = await _bank.PayVipers(new[] { debit, credit }, wire.Persistent);
        if (!_wires.TryGetValue(wire.Token, out var active) || active != wire)
            return;

        wire.Saving = false;
        if (!paid)
        {
            Tell(receiver, Loc.GetString("wg-wire-bank"));
            return;
        }

        CloseWire(wire, paid: true);
        Tell(receiver, Loc.GetString("wg-wire-paid", ("amount", credit.Delta)));
        _adminLog.Add(LogType.Action, LogImpact.High,
            $"Blackwire {wire.Token} paid {receiver.User} {credit.Delta} from {wire.Owner.User}, fee {wire.Fee}");
    }

    private void CloseWire(Wire wire, bool paid = false, bool recovered = false)
    {
        if (!_wires.Remove(wire.Token))
            return;

        _bank.ChangeViperHold(wire.Owner.User, wire.Slot, -wire.Amount);
        if (!TerminatingOrDeleted(wire.Token))
            QueueDel(wire.Token);
        if (!recovered && wire.Job is { } job && Get(job.Id) == job)
        {
            if (job.Status == WGContractStatus.Active)
                Void(job, "wg-wire-closed");
            else
                _contracts.Remove(job.Id);
        }

        _dirty = true;
        Tell(Current(wire.Owner), Loc.GetString(paid ? "wg-wire-debited" : "wg-wire-released", ("amount", wire.Amount)));
    }
}
