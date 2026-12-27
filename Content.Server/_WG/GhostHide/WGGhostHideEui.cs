using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Shared._WG.GhostHide;
using Content.Shared.Administration;
using Content.Shared.Eui;

namespace Content.Server._WG.GhostHide;

/// <summary>Server half of the Hidden Players panel: everybody's hides with the usernames, and undoing them.</summary>
public sealed partial class WGGhostHideEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private ILogManager _logs = default!;
    [Dependency] private IServerDbManager _db = default!;

    /// <summary>What reading the panel and undoing a hide take.</summary>
    public const AdminFlags ViewFlags = AdminFlags.Moderator;
    public const AdminFlags UndoFlags = AdminFlags.Admin;

    /// <summary>The most hides listed, and the most undone at once.</summary>
    private const int MaxRows = 500;

    private readonly WGGhostHideSystem _hides;
    private readonly string _search;
    private List<WGGhostHideRow> _rows = new();
    private string? _status;
    private bool _more;
    private bool _loading;
    private bool _undoing;

    public WGGhostHideEui(string search = "")
    {
        IoCManager.InjectDependencies(this);
        _hides = _systems.GetEntitySystem<WGGhostHideSystem>();
        _search = search;
    }

    public override void Opened()
    {
        _admin.OnPermsChanged += OnPermsChanged;
        Load();
    }

    public override void Closed()
    {
        _admin.OnPermsChanged -= OnPermsChanged;
    }

    public override EuiStateBase GetNewState()
    {
        return new WGGhostHideEuiState
        {
            Rows = _rows,
            Search = _search,
            Loading = _loading,
            More = _more,
            CanUndo = _admin.HasAdminFlag(Player, UndoFlags),
            Status = _status,
        };
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown)
            return;

        if (!_admin.HasAdminFlag(Player, ViewFlags))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case WGGhostHideRefreshMessage:
                _status = null;
                Load();
                break;
            case WGGhostHideUndoMessage { Ids.Count: > 0 and <= MaxRows } undo when _admin.HasAdminFlag(Player, UndoFlags):
                Undo(undo.Ids);
                break;
        }
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player != Player || IsShutDown)
            return;

        if (_admin.HasAdminFlag(Player, ViewFlags))
            StateDirty();
        else
            Close();
    }

    private async void Load()
    {
        if (!_loading)
            await Read();
    }

    private async Task Read()
    {
        _loading = true;
        StateDirty();
        try
        {
            var rows = await _db.GetGhostHideRowsAsync(MaxRows + 1);
            _more = rows.Count > MaxRows;
            _rows = rows.Take(MaxRows).ToList();
        }
        catch (Exception e)
        {
            Fail(e);
        }

        _loading = false;
        if (!IsShutDown)
            StateDirty();
    }

    private async void Undo(List<int> ids)
    {
        if (_undoing)
            return;

        _undoing = true;
        var undone = 0;
        try
        {
            foreach (var id in ids.Distinct().ToList())
            {
                if (await _hides.UndoAsync(id, Player.Name) != null)
                    undone++;
            }

            _status = Loc.GetString("wg-ghost-hide-panel-undone", ("count", undone));
        }
        catch (Exception e)
        {
            Fail(e);
        }

        _undoing = false;
        if (!IsShutDown)
            await Read();
    }

    private void Fail(Exception e)
    {
        _logs.GetSawmill("wg.ghosthide").Error($"The hidden players panel failed: {e}");
        _status = Loc.GetString("wg-ghost-hide-panel-error");
    }
}
