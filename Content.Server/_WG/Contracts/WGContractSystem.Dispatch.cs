using System.Linq;
using Content.Server._WG.Bench;
using Content.Shared._WG.Bench;
using Content.Shared._WG.Contracts;
using Content.Shared.CartridgeLoader;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._WG.Contracts;

/// <summary>Bench dispatch uses the existing response contract and its original crew exclusions.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGBenchSystem _bench = default!;

    private bool OnDuty(EntityUid mob) =>
        TryComp<ActorComponent>(mob, out var actor) && actor.PlayerSession.Status == SessionStatus.InGame
        && actor.PlayerSession.AttachedEntity == mob && _mobState.IsAlive(mob) && _bench.IsJudge(mob);

    private IEnumerable<EntityUid> Officers()
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } mob && OnDuty(mob))
                yield return mob;
        }
    }

    private bool CanObserve(EntityUid officer, WGContract job) =>
        HolderOf(officer) is { } who && (job.Prototype == WireRecovery
            ? CanRecoverWire(job, who.User)
            : Opponent(job) is { } source && !Conflicted(who.User, source));

    /// <summary>Notify eligible officers once. Only reserve work when an officer can actually take it.</summary>
    private void DispatchResponse(WGContract job)
    {
        var officers = Officers().Where(mob => CanObserve(mob, job)).ToHashSet();
        if (officers.Count == 0)
            return;

        if (officers.Any(mob => Eligibility(HolderOf(mob), job, mob) == null))
            job.JudgeUntil = _timing.CurTime + TimeSpan.FromSeconds(60);

        var header = Loc.GetString("wg-bench-dispatch-title");
        var message = Loc.GetString("wg-bench-dispatch-alert", ("title", Title(job)));
        var apps = EntityQueryEnumerator<WGBenchCartridgeComponent, CartridgeComponent>();
        while (apps.MoveNext(out _, out _, out var app))
        {
            if (app.LoaderUid is { } loader && officers.Contains(LoaderViewer(loader)))
                _cartridgeLoader.SendNotification(loader, header, message);
        }
    }

    /// <summary>Release the reservation early if no eligible officer remains on duty.</summary>
    private bool JudgePriority(WGContract job, TimeSpan now)
    {
        if (job.JudgeUntil == default || job.Status != WGContractStatus.Offered)
            return false;

        if (now < job.JudgeUntil && Officers().Any(mob => Eligibility(HolderOf(mob), job, mob) == null))
            return true;

        job.JudgeUntil = default;
        _dirty = true;
        return false;
    }

    private void ReleaseDispatches(TimeSpan now)
    {
        foreach (var job in _contracts.Values)
        {
            if (job.JudgeUntil != default)
                JudgePriority(job, now);
        }
    }

    /// <summary>Officers keep sampled Blackwire fixes even if a different crew holds the recovery contract.</summary>
    internal void FillDispatch(EntityUid officer, WGBenchUiState state)
    {
        if (!OnDuty(officer))
            return;

        foreach (var job in _contracts.Values)
        {
            if (Objective(job) is not WGContractResponse || !CanObserve(officer, job))
                continue;

            var offered = job.Status == WGContractStatus.Offered;
            var entry = new WGBenchDispatch
            {
                Id = job.Id,
                Title = Title(job),
                Taken = !offered,
                Locked = offered ? Locked(HolderOf(officer), job, officer) : null,
                PriorityUntil = offered ? job.JudgeUntil : default,
                Signal = WireFor(job)?.Ping?.Position,
            };
            state.Dispatch.Add(entry);
        }
    }

    /// <summary>Recheck the live case and use the same acceptance path as the Contracts app.</summary>
    internal string? TakeDispatch(EntityUid officer, int id)
    {
        if (!OnDuty(officer) || Get(id) is not { Status: WGContractStatus.Offered } job
            || Objective(job) is not WGContractResponse)
            return Loc.GetString("wg-contract-error-gone");

        return BoardFor(id, officer) is { } board
            ? TryAccept(officer, id, board)
            : Loc.GetString("wg-contract-error-no-board");
    }
}
