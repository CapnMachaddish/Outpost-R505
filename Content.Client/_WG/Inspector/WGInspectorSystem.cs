using System.Linq;
using Content.Client.Administration.Managers;
using Content.Shared._WG.Inspector;
using Content.Shared.Popups;
using Robust.Client.Console;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;

namespace Content.Client._WG.Inspector;

/// <summary>
/// Opens the Inspector's windows, one for each entity, and carries their requests to the server and the answers back.
/// Other code opens one with <see cref="Open"/> or the console command <c>inspect</c>.
/// </summary>
public sealed partial class WGInspectorSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private IViewVariablesManager _vvm = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private readonly Dictionary<NetEntity, WGInspectorWindow> _windows = new();
    private WGInspectorWindow? _last;

    /// <summary>Reads what the client itself has of an entity.</summary>
    public WGInspectorClientValues ClientValues { get; private set; } = default!;

    public override void Initialize()
    {
        base.Initialize();
        ClientValues = new WGInspectorClientValues(EntityManager, _vvm, new WGInspectorFormat(EntityManager, _serialization));
        SubscribeNetworkEvent<WGInspectorView>(OnView);
        SubscribeNetworkEvent<WGInspectorResult>(OnResult);
        SubscribeNetworkEvent<WGInspectorAddable>(OnAddable);
        SubscribeNetworkEvent<WGInspectorMany>(OnMany);
        _admin.AdminStatusUpdated += OnAdminStatus;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admin.AdminStatusUpdated -= OnAdminStatus;
        CloseAll();
    }

    /// <summary>Whether the player may use the Inspector. The server checks again on every request.</summary>
    public bool CanLook()
    {
        return _admin.GetAdminData() is { } data && WGInspectorPermissions.CanLook(data.Flags);
    }

    /// <summary>
    /// Opens the Inspector on an entity, or brings its window to the front. A new window shows itself once the server has
    /// answered; if the entity is gone by then, that is said instead.
    /// </summary>
    public void Open(NetEntity entity)
    {
        if (!CanLook())
            return;

        if (!entity.IsValid())
        {
            SayGone(entity);
            return;
        }

        // The server knows nothing of an entity that only this client has; the engine's window shows it.
        if (entity.IsClientSide())
        {
            OpenEngineWindow(entity);
            return;
        }

        if (_windows.TryGetValue(entity, out var open))
        {
            if (open.IsOpen)
                open.MoveToFront();
            else
                open.Refresh();

            return;
        }

        var window = new WGInspectorWindow(entity, this);
        window.OnClose += () => _windows.Remove(entity);
        _windows[entity] = window;
        window.Refresh();
    }

    /// <summary>Puts a window that has its first answer on the screen, beside the one opened before it.</summary>
    private void Show(WGInspectorWindow window)
    {
        window.OpenCentered();
        if (_last is { IsOpen: true } last && last.Parent == window.Parent && window.Parent is { } screen)
        {
            var beside = UIBox2.FromDimensions(last.Position, last.Size);
            LayoutContainer.SetPosition(window, WGInspectorWindow.PlaceBeside(beside, window.DesiredSize, screen.Size));
        }

        _last = window;
    }

    /// <summary>What was said last about an entity that is gone, for tests.</summary>
    public string? Said { get; private set; }

    private void SayGone(NetEntity entity)
    {
        Said = Loc.GetString("wg-inspector-gone", ("entity", entity.ToString()));
        _console.LocalShell.WriteLine(Said);
        _popup.PopupCursor(Said, PopupType.Medium);
    }

    /// <summary>The window open on an entity, or null.</summary>
    public WGInspectorWindow? Window(NetEntity entity)
    {
        return _windows.GetValueOrDefault(entity);
    }

    /// <summary>Opens the engine's own View Variables window.</summary>
    public void OpenEngineWindow(NetEntity entity)
    {
        _console.ExecuteCommand($"vv {entity}");
    }

    /// <summary>Opens the Player Panel of a player.</summary>
    public void OpenPlayerPanel(string player)
    {
        _console.ExecuteCommand($"playerpanel \"{player}\"");
    }

    /// <summary>Sends a request of a window.</summary>
    public void Send(EntityEventArgs request)
    {
        RaiseNetworkEvent(request);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_windows.Count == 0)
            return;

        foreach (var window in _windows.Values)
        {
            if (window.IsOpen)
                window.Tick(_timing.RealTime);
        }
    }

    private void OnView(WGInspectorView view)
    {
        if (!_windows.TryGetValue(view.Entity, out var window))
            return;

        if (window.IsOpen)
        {
            window.Apply(view);
            return;
        }

        if (view.Gone)
        {
            _windows.Remove(view.Entity);
            SayGone(view.Entity);
            return;
        }

        window.Apply(view);
        Show(window);
    }

    private void OnResult(WGInspectorResult result)
    {
        if (_windows.TryGetValue(result.Entity, out var window))
            window.ShowResult(result);
    }

    private void OnAddable(WGInspectorAddable addable)
    {
        if (_windows.TryGetValue(addable.Entity, out var window))
            window.PickComponent(addable.Components);
    }

    private void OnMany(WGInspectorMany many)
    {
        if (_windows.TryGetValue(many.Entity, out var window))
            window.ShowMany(many);
    }

    private void OnAdminStatus()
    {
        if (!CanLook())
            CloseAll();
    }

    private void CloseAll()
    {
        foreach (var window in _windows.Values.ToList())
        {
            window.Close();
        }

        _windows.Clear();
        _last = null;
    }
}
