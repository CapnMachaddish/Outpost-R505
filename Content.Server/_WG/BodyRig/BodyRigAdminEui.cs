using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared._WG.BodyRig;
using Content.Shared.Administration;
using Content.Shared.Eui;

namespace Content.Server._WG.BodyRig;

/// <summary>
/// Server half of the admin library: pages through the bodies and parts players save and share, sends their art, and
/// takes bad ones out.
/// </summary>
public sealed partial class BodyRigAdminEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IEntitySystemManager _systems = default!;

    public const AdminFlags Flags = AdminFlags.Admin;

    private readonly BodyRigSystem _bodyRig;

    /// <summary>What on the page the client has been sent the art of; it drops the rest.</summary>
    private readonly HashSet<string> _sent = new();

    private BodyRigAdminEuiState _state = new();
    private int _loads;
    private bool _acting;

    public BodyRigAdminEui()
    {
        IoCManager.InjectDependencies(this);
        _bodyRig = _systems.GetEntitySystem<BodyRigSystem>();
    }

    public override void Opened()
    {
        _admin.OnPermsChanged += OnPermsChanged;
        Load(_state.Filter, _state.Part, _state.Search, _state.Page);
    }

    public override void Closed()
    {
        _admin.OnPermsChanged -= OnPermsChanged;
        // Whatever is being read is nobody's any more.
        _loads++;
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !IsShutDown && !_admin.HasAdminFlag(Player, Flags))
            Close();
    }

    public override EuiStateBase GetNewState()
    {
        return _state;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown)
            return;

        if (!_admin.HasAdminFlag(Player, Flags))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case BodyRigAdminSearchMessage search when Enum.IsDefined(search.Filter):
                Load(search.Filter, search.Part, BodyRigRules.CleanSearch(search.Search), Math.Clamp(search.Page, 0, BodyRigSystem.MaxSharedPage));
                break;
            case BodyRigAdminActionMessage act when BodyRigRules.IsValidHash(act.Hash):
                Act(act);
                break;
        }
    }

    private async void Load(BodyRigAdminFilter filter, bool part, string search, int page)
    {
        var load = ++_loads;
        _state = new BodyRigAdminEuiState { Filter = filter, Part = part, Search = search, Page = page, Loading = true };
        StateDirty();

        // The client is told of the window only after it is opened here, so nothing is sent to it before the next tick.
        await Task.Yield();
        if (load != _loads)
            return;

        var rows = await _bodyRig.GetAdminRows(filter, part, search, page);
        if (load != _loads)
            return;

        var more = rows?.Count > BodyRigSystem.SharedPage;
        if (more)
            rows!.RemoveAt(BodyRigSystem.SharedPage);

        _state = new BodyRigAdminEuiState
        {
            Filter = filter,
            Part = part,
            Search = search,
            Page = page,
            Rows = rows ?? new List<BodyRigAdminRow>(),
            More = more,
            Error = rows == null ? "wg-body-rig-admin-error" : null,
        };
        StateDirty();

        _sent.IntersectWith(_state.Rows.ConvertAll(row => row.Hash));
        foreach (var row in _state.Rows.ToArray())
        {
            if (_sent.Contains(row.Hash))
                continue;

            var data = await _bodyRig.GetAnyData(row.Hash);
            if (load != _loads)
                return;

            _sent.Add(row.Hash);
            SendMessage(new BodyRigAdminArtMessage(row.Hash, data));
        }
    }

    private async void Act(BodyRigAdminActionMessage msg)
    {
        if (_acting)
            return;

        _acting = true;
        var done = await Apply(msg);
        _acting = false;
        if (IsShutDown)
            return;

        if (done)
        {
            Load(_state.Filter, _state.Part, _state.Search, _state.Page);
            return;
        }

        _state.Error = "wg-body-rig-admin-error";
        StateDirty();
    }

    private async Task<bool> Apply(BodyRigAdminActionMessage msg)
    {
        try
        {
            return msg.Action switch
            {
                BodyRigAdminAction.Unlist => await _bodyRig.SetUnlisted(msg.Hash, true, Player.Name),
                BodyRigAdminAction.List => await _bodyRig.SetUnlisted(msg.Hash, false, Player.Name),
                BodyRigAdminAction.Block => await _bodyRig.SetBlocked(msg.Hash, true, Player.Name),
                BodyRigAdminAction.Unblock => await _bodyRig.SetBlocked(msg.Hash, false, Player.Name),
                BodyRigAdminAction.Ban => await _bodyRig.SetSharingBan(msg.Player, true, Player.Name),
                BodyRigAdminAction.Unban => await _bodyRig.SetSharingBan(msg.Player, false, Player.Name),
                _ => false,
            };
        }
        catch (Exception e)
        {
            _bodyRig.LogAdminError(e);
            return false;
        }
    }
}
