using Content.Client.Lobby;
using Content.Shared._WG.LobbyManifest;
using Robust.Client.State;
using Robust.Shared.Timing;

namespace Content.Client._WG.LobbyManifest;

/// <summary>Opens the lobby crew manifest and keeps it current while it is open (#1432).</summary>
public sealed partial class WGLobbyManifestSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IStateManager _state = default!;

    /// <summary>How often an open manifest asks for a fresh list.</summary>
    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(5);

    private WGLobbyManifestWindow? _window;
    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true;
        SubscribeNetworkEvent<WGLobbyManifestEvent>(OnManifest);
        _state.OnStateChanged += OnStateChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _state.OnStateChanged -= OnStateChanged;
        _window?.Close();
    }

    /// <summary>Opens the manifest, or brings it to the front, and asks for the list.</summary>
    public void Open()
    {
        if (_window == null)
        {
            _window = new WGLobbyManifestWindow();
            _window.OnClose += () => _window = null;
            _window.OpenCentered();
        }
        else
        {
            _window.MoveToFront();
        }

        Request();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_window != null && _timing.RealTime >= _nextRefresh)
            Request();
    }

    private void Request()
    {
        _nextRefresh = _timing.RealTime + Refresh;
        RaiseNetworkEvent(new WGLobbyManifestRequestEvent());
    }

    /// <summary>Closes the manifest once the player leaves the lobby, as the server stops answering.</summary>
    private void OnStateChanged(StateChangedEventArgs args)
    {
        if (args.NewState is not LobbyState)
            _window?.Close();
    }

    private void OnManifest(WGLobbyManifestEvent ev)
    {
        _window?.Update(ev);
    }
}
