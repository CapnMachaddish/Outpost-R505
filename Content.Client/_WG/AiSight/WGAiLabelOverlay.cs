using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Shuttles.UI;
using Content.Client._WG.Stylesheets;
using Content.Client.Silicons.StationAi;
using Content.Client.Stylesheets;
using Content.Shared._Rat.Overwatch;
using Content.Shared._WG.AiCoreCell;
using Content.Shared._WG.AiSight;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Shuttles;
using Content.Shared.Pinpointer;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;

namespace Content.Client._WG.AiSight;

/// <summary>
/// Writes on the plans what lines can't say: the names of rooms, a sign for each machine no camera shows with how it is
/// doing, and in words what the one under the cursor is.
/// </summary>
public sealed partial class WGAiLabelOverlay : Overlay
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>Below this many pixels a tile, signs would only cover each other.</summary>
    private const float SmallestTile = 14f;

    /// <summary>How near the cursor has to be to a machine for its words, in tiles.</summary>
    private const float HoverReach = 0.6f;

    private readonly WGAiSightSystem _sight;
    private readonly SharedTransformSystem _transform;
    private readonly Font _text;
    private readonly Font _icons;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGAiLabelOverlay(WGAiSightSystem sight)
    {
        IoCManager.InjectDependencies(this);
        _sight = sight;
        _transform = _entities.System<SharedTransformSystem>();
        _text = _resources.NotoStack(variation: "Bold", size: 10);
        _icons = WGFontAwesome.Font(WGFontAwesomeStyle.Solid, 12);
        ZIndex = 5;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        // An AI that looks out of a loose core has no plans to write on, and one that sleeps sees nothing.
        return _player.LocalEntity is { } viewer
            && _entities.HasComponent<StationAiOverlayComponent>(viewer)
            && !_entities.HasComponent<WGAiAsleepComponent>(viewer)
            && !_entities.System<SharedStationAiSystem>().WGLooksFromCore(viewer)
            && _cfg.GetCVar(AiSightCVars.Plans)
            && (!_entities.TryGetComponent(_player.LocalEntity, out RatOverwatchWatchingComponent? watching) || watching.Watching == null)
            && (!_entities.TryGetComponent(_player.LocalEntity, out ShuttleCameraComponent? camera) || camera.View != ShuttleCameraView.External)
            && ShuttleHullRoofOverlay.IsPilotPass(args.Viewport.Eye, _eye.CurrentEye, primaryOnly: true);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entities.TryGetComponent(_player.LocalEntity, out TransformComponent? xform)
            || xform.GridUid is not { } ship
            || xform.MapID != args.MapId
            || !OverlayManager.TryGetOverlay<StationAiOverlay>(out var seen))
            return;

        var handle = args.ScreenHandle;
        var toWorld = _transform.GetWorldMatrix(ship);
        var screen = _transform.GetInvWorldMatrix(ship).TransformBox(args.WorldBounds);
        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var scale = _ui.RootControl.UIScale;
        var zero = _eye.WorldToScreen(Vector2.Transform(Vector2.Zero, toWorld));
        var tile = (_eye.WorldToScreen(Vector2.Transform(Vector2.UnitX, toWorld)) - zero).Length();

        if (_entities.TryGetComponent(ship, out NavMapComponent? plan))
        {
            foreach (var beacon in plan.Beacons.Values)
            {
                if (screen.Contains(beacon.Position) && !seen.WgShows(beacon.Position.Floored()))
                    Write(handle, _text, _eye.WorldToScreen(Vector2.Transform(beacon.Position, toWorld)), beacon.Text, scale, skin.TextMuted);
            }
        }

        // Written so that a size that isn't a number stops here too, as no font can be made in it.
        if (!(tile >= SmallestTile && tile < float.PositiveInfinity)
            || !_entities.HasComponent<StationAiHeldComponent>(_player.LocalEntity)
            || !_entities.TryGetNetEntity(ship, out var net)
            || net != _sight.Ship)
            return;

        // The icon font is made anew for each size, so there are only a few.
        var size = Math.Clamp(MathF.Round(tile / 32f * 2f) / 2f, 0.5f, 3f);
        var cursor = Cursor(ship);
        WGAiMachine? under = null;
        var least = HoverReach * HoverReach;
        foreach (var machine in _sight.Machines.Values)
        {
            var at = new Vector2(WGAiSightUnits.Unpack(machine.X), WGAiSightUnits.Unpack(machine.Y));
            if (!screen.Contains(at) || seen.WgShows(at.Floored()))
                continue;

            var middle = _eye.WorldToScreen(Vector2.Transform(at, toWorld));
            DrawSign(handle, machine, middle, tile, size, skin);
            if (cursor is not { } mouse || (mouse - at).LengthSquared() > least)
                continue;

            least = (mouse - at).LengthSquared();
            under = machine;
        }

        if (under is { } told)
            Write(handle, _text, _input.MouseScreenPosition.Position + new Vector2(0f, 28f * scale), Describe(told), scale, skin.Text);
    }

    private void DrawSign(DrawingHandleScreen handle, WGAiMachine machine, Vector2 middle, float tile, float size, WolfgateSkin skin)
    {
        var answers = (machine.State & WGAiMachineState.Answers) != 0;
        var color = !answers ? skin.TextDisabled
            : (machine.State & (WGAiMachineState.Danger | WGAiMachineState.Shocked)) != 0 ? skin.Danger
            : (machine.State & (WGAiMachineState.Warning | WGAiMachineState.Bolted)) != 0 ? skin.Caution
            : skin.Accent;

        // A door is drawn on the plan itself.
        if (machine.Kind != WGAiMachineKind.Door)
            Write(handle, _icons, middle, Icon(machine.Kind), size, color);

        if (Mark(machine) is { } mark)
            Write(handle, _icons, middle + new Vector2(tile, -tile) * 0.3f, mark, size * 0.6f, color);

        if ((machine.State & WGAiMachineState.Counted) == 0)
            return;

        if (machine.Kind == WGAiMachineKind.Gun)
        {
            Write(handle, _text, middle + new Vector2(0f, tile * 0.45f), machine.Value.ToString(), size, color);
            return;
        }

        var bar = UIBox2.FromDimensions(middle + new Vector2(-0.3f, 0.32f) * tile, new Vector2(0.6f, 0.1f) * tile);
        handle.DrawRect(bar, skin.Ink);
        handle.DrawRect(UIBox2.FromDimensions(bar.TopLeft, new Vector2(bar.Width * machine.Value / 100f, bar.Height)), color);
    }

    /// <summary>The cursor's place on the ship, or null over a window.</summary>
    private Vector2? Cursor(EntityUid ship)
    {
        var mouse = _input.MouseScreenPosition;
        if (!mouse.IsValid || _ui.MouseGetControl(mouse) is not IViewportControl viewport)
            return null;

        return Vector2.Transform(viewport.PixelToMap(mouse.Position).Position, _transform.GetInvWorldMatrix(ship));
    }

    private static void Write(DrawingHandleScreen handle, Font font, Vector2 middle, string text, float scale, Color color)
    {
        var at = (middle - handle.GetDimensions(font, text, scale) / 2f).Rounded();
        handle.DrawString(font, at + Vector2.One, text, scale, Color.Black);
        handle.DrawString(font, at, text, scale, color);
    }

    private static string Icon(WGAiMachineKind kind)
    {
        return Glyph(kind switch
        {
            WGAiMachineKind.Breaker => "plug",
            WGAiMachineKind.AirAlarm => "wind",
            WGAiMachineKind.Console => "display",
            WGAiMachineKind.Battery => "car-battery",
            WGAiMachineKind.Generator => "gears",
            WGAiMachineKind.Shield => "shield-halved",
            WGAiMachineKind.Gravity => "weight-hanging",
            WGAiMachineKind.Drive => "rocket",
            WGAiMachineKind.Gun => "crosshairs",
            WGAiMachineKind.Turret => "gun",
            WGAiMachineKind.Engine => "fan",
            _ => "circle-dot",
        });
    }

    /// <summary>A second, small sign for a state, so that color never carries it alone.</summary>
    private static string? Mark(WGAiMachine machine)
    {
        var name = machine.State switch
        {
            var state when (state & WGAiMachineState.Answers) == 0 => "power-off",
            var state when (state & WGAiMachineState.Shocked) != 0 => "bolt",
            var state when (state & WGAiMachineState.Bolted) != 0 => "lock",
            var state when (state & (WGAiMachineState.Danger | WGAiMachineState.Warning)) != 0 => "triangle-exclamation",
            var state when machine.Kind == WGAiMachineKind.Console && (state & WGAiMachineState.Active) != 0 => "user",
            _ => null,
        };
        return name == null ? null : Glyph(name);
    }

    private static string Glyph(string name) => WGFontAwesome.TryGetGlyph(name, out var glyph) ? glyph : string.Empty;

    /// <summary>What a machine is and how it is doing, in words.</summary>
    public static string Describe(WGAiMachine machine)
    {
        var parts = new List<string> { Loc.GetString($"wg-ai-machine-{machine.Kind.ToString().ToLowerInvariant()}") };
        if ((machine.State & WGAiMachineState.Answers) == 0)
        {
            parts.Add(Loc.GetString("wg-ai-machine-state-silent"));
            return string.Join(", ", parts);
        }

        var active = (machine.State & WGAiMachineState.Active) != 0;
        switch (machine.Kind)
        {
            case WGAiMachineKind.Door:
                parts.Add(Loc.GetString(active ? "wg-ai-machine-state-open" : "wg-ai-machine-state-shut"));
                break;
            case WGAiMachineKind.Breaker or WGAiMachineKind.Generator when !active:
                parts.Add(Loc.GetString("wg-ai-machine-state-off"));
                break;
            case WGAiMachineKind.Console when active:
                parts.Add(Loc.GetString("wg-ai-machine-state-used"));
                break;
        }

        if ((machine.State & WGAiMachineState.Bolted) != 0)
            parts.Add(Loc.GetString("wg-ai-machine-state-bolted"));
        if ((machine.State & WGAiMachineState.Shocked) != 0)
            parts.Add(Loc.GetString("wg-ai-machine-state-shocked"));
        if ((machine.State & WGAiMachineState.Warning) != 0)
            parts.Add(Loc.GetString("wg-ai-machine-state-warning"));
        if ((machine.State & WGAiMachineState.Danger) != 0)
            parts.Add(Loc.GetString("wg-ai-machine-state-danger"));
        if ((machine.State & WGAiMachineState.Counted) != 0)
            parts.Add(Loc.GetString(machine.Kind == WGAiMachineKind.Gun ? "wg-ai-machine-state-rounds" : "wg-ai-machine-state-charge", ("value", (int) machine.Value)));

        return string.Join(", ", parts);
    }
}
