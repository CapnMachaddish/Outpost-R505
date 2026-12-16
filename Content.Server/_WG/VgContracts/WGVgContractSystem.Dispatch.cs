using Content.Server._WG.Contracts;
using Content.Server.EUI;
using Content.Shared._WG.VgContracts;
using Content.Shared.Database;
using Content.Shared.Eui;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Shared.Player;

namespace Content.Server._WG.VgContracts;

/// <summary>V.NET on Camelot's existing faction board.</summary>
public sealed partial class WGVgContractSystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    private readonly HashSet<WGVgDispatchEui> _panels = new();

    private void InitializeDispatch()
    {
        SubscribeLocalEvent<WGContractBoardComponent, GetVerbsEvent<AlternativeVerb>>(OnDispatch);
    }

    private void OnDispatch(Entity<WGContractBoardComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var user = args.User;
        if (ent.Comp.Board != "VG" || !args.CanAccess || !args.CanInteract || !IsViper(user))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-vg-contracts-dispatch"),
            Act = () =>
            {
                if (!CanDispatch(user, ent.Owner) || !TryComp<ActorComponent>(user, out var actor))
                    return;

                foreach (var old in _panels)
                {
                    if (old.Player == actor.PlayerSession)
                        return;
                }

                var panel = new WGVgDispatchEui(this, ent.Owner, user);
                _eui.OpenEui(panel, actor.PlayerSession);
                _panels.Add(panel);
            },
        });
    }

    internal bool CanDispatch(EntityUid user, EntityUid board) =>
        TryComp<WGContractBoardComponent>(board, out var terminal) && terminal.Board == "VG"
        && IsViper(user) && !_mobState.IsIncapacitated(user) && _interaction.InRangeUnobstructed(user, board);

    internal void Closed(WGVgDispatchEui panel) => _panels.Remove(panel);

    /// <summary>Reserve an offer for a crew lead without accepting it on their behalf.</summary>
    internal string? Assign(EntityUid officer, int id, string name)
    {
        if (!IsViper(officer) || ViperRank(officer) < 2 || !TryLive(id, out var contract)
            || contract.Status != WGVgContractStatus.Open || !CanSee(officer, contract)
            || contract.Client == _holders.HolderOf(officer))
            return NoContract;

        name = Clean(name, WGVgContractRules.MaxName);
        WGContractHolder? assigned = null;
        if (name.Length > 0)
        {
            if (FindCharacter(name) is not { } lead || Body(lead) is not { } body || !IsViper(body)
                || lead == contract.Client || Hidden(contract, lead))
                return Loc.GetString("wg-vg-contracts-error-lead");
            assigned = lead;
            Notify(lead, Loc.GetString("wg-vg-contracts-notify-assigned", ("id", id)));
        }

        contract.Assigned = assigned;
        contract.Revision++;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(officer):player} changed dispatch on Viper contract #{id} to {name}");
        PushAll();
        return null;
    }
}

/// <summary>Every viewer has a private page and must remain at the board.</summary>
public sealed class WGVgDispatchEui(WGVgContractSystem system, EntityUid board, EntityUid user) : BaseEui
{
    private int _open;
    private WGVgContractKind? _browse;

    internal bool InRange() => Player.AttachedEntity == user && system.CanDispatch(user, board);

    public override void Opened() => StateDirty();
    public override void Closed() => system.Closed(this);

    public override EuiStateBase GetNewState()
    {
        var book = InRange() ? system.DeliveredBook(user, _open, _browse) : new WGVgContractsBook();
        _browse = null;
        book.Dispatch = true;
        return new WGVgDispatchState(book);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not WGVgDispatchMessage request)
            return;
        if (!InRange())
        {
            Close();
            return;
        }

        system.HandleRequest(user, request.Request, ref _open, true);
        if (request.Request is WGVgBrowseMessage browse)
            _browse = browse.Kind;
        StateDirty();
    }
}
