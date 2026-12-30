using Content.Shared._WG.AiCockpit;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;

namespace Content.Client._WG.AiCockpit;

/// <summary>
/// Asks the server for the AI's view while the free eye key is down at the helm. Only once the server says so, by
/// <see cref="WGAiFreeEyeComponent"/>, the movement keys are a walker's again, and they are the ship's again as soon as it goes.
/// </summary>
public sealed partial class WGAiFreeEyeSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;

    /// <summary>Whether the server was asked and not told of the release yet.</summary>
    private bool _held;

    /// <summary>Whether the keys were given to the view.</summary>
    private bool _free;

    private bool Piloting => _player.LocalEntity is { } ai
        && HasComp<StationAiHeldComponent>(ai)
        && CompOrNull<PilotComponent>(ai)?.Console != null;

    public override void Initialize()
    {
        base.Initialize();
        _clyde.OnWindowFocused += OnWindowFocused;
        CommandBinds.Builder
            .Bind(WGAiCockpitKeys.WGAiFreeEye, InputCmdHandler.FromDelegate(_ => Hold(), handle: true, outsidePrediction: true))
            .Register<WGAiFreeEyeSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _clyde.OnWindowFocused -= OnWindowFocused;
        CommandBinds.Unregister<WGAiFreeEyeSystem>();
    }

    /// <summary>A key let go in another window never reports its release here.</summary>
    private void OnWindowFocused(WindowFocusedEventArgs args)
    {
        if (!args.Focused)
            Release();
    }

    /// <summary>The key's release isn't heard once the input context has changed, so the key itself is watched.</summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_held && (!KeyDown() || !Piloting))
            Release();

        SetKeys();
    }

    private void Hold()
    {
        if (_held || !Piloting || !_cfg.GetCVar(AiCockpitCVars.FreeEye))
            return;

        _held = true;
        RaiseNetworkEvent(new WGAiFreeEyeEvent(true));
    }

    private void Release()
    {
        if (!_held)
            return;

        _held = false;
        RaiseNetworkEvent(new WGAiFreeEyeEvent(false));
    }

    /// <summary>
    /// Gives the keys to the view or back to the ship. Off the helm they are left alone, as the end of piloting sees to them.
    /// </summary>
    private void SetKeys()
    {
        var free = Piloting && HasComp<WGAiFreeEyeComponent>(_player.LocalEntity);
        var human = _input.Contexts.GetContext("human");

        // A new state of the helm gives the keys to the ship each time.
        if (free ? _input.Contexts.ActiveContext != human : _free && Piloting && _input.Contexts.ActiveContext == human)
            _input.Contexts.SetActiveContext(free ? "human" : "shuttle");

        _free = free;
    }

    private bool KeyDown()
    {
        foreach (var binding in _input.GetKeyBindings(WGAiCockpitKeys.WGAiFreeEye))
        {
            if (_input.IsKeyDown(binding.BaseKey))
                return true;
        }

        return false;
    }
}
