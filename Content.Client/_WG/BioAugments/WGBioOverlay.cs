using System.Numerics;
using Content.Client._WG.Wolfmed.Overlays;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Shared._WG.BioAugments;
using Robust.Shared.Timing;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.BioAugments;

/// <summary>Register the local patient's reserve display.</summary>
public sealed partial class WGBioOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    internal WGBioDeploymentEvent Deployment { get; private set; } = new(null, null);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGBioDeploymentEvent>(ev => Deployment = ev);
        _overlays.AddOverlay(new WGBioOverlay());
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<WGBioOverlay>();
        base.Shutdown();
    }
}

/// <summary>Draw the local host's serum level in a graduated glass cylinder.</summary>
public sealed partial class WGBioOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IGameTiming _time = default!;

    private static readonly Color Pulse = Color.FromHex("#FF6D96");
    private static readonly Color Critical = Color.FromHex("#FFBF46");
    private const int Bottom = 54;
    private const int Height = 44;
    private static readonly Color Panel = Color.FromHex("#10131EE0");
    private static readonly Color Text = Color.FromHex("#E8EBF5");
    private static readonly Color Detail = Color.FromHex("#BBC5D8");
    private readonly Font _font;
    private readonly Texture _chamber;
    private readonly Texture _liquid;
    private readonly Texture _surface;
    private readonly Texture _glass;
    private string _last = "";
    private string _level = "";
    private string _remaining = "";
    private string _condition = "";
    private int _height;
    private int _rate;
    private Color _color;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGBioOverlay()
    {
        IoCManager.InjectDependencies(this);
        _font = new VectorFont(_resources.GetResource<FontResource>("/Fonts/RobotoMono/RobotoMono-Bold.ttf"), 10);
        var rsi = _resources.GetResource<RSIResource>("/Textures/_WG/BioAugments/gauge.rsi").RSI;
        _chamber = rsi["chamber"].Frame0;
        _liquid = rsi["liquid"].Frame0;
        _surface = rsi["surface"].Frame0;
        _glass = rsi["glass"].Frame0;
    }

    /// <summary>Reserve one visible row for any remaining fuel and the last row for a full cylinder.</summary>
    public static int FilledRows(int fuel) => fuel <= 0 ? 0 : fuel >= WGBioReserve.Capacity ? Height :
        Math.Clamp((int) MathF.Round(Height * fuel / (float) WGBioReserve.Capacity), 1, Height - 1);

    private void UpdateReading(WGBioStatusComponent status)
    {
        if (_last == status.State && _rate == status.Rate)
            return;

        _last = status.State;
        _rate = status.Rate;
        var state = WGBioReserve.Read(_last, _proto);
        _height = FilledRows(state.Fuel);
        _level = Loc.GetString("wg-bio-gauge-level", ("amount", state.DisplayUnits), ("capacity", WGBioReserve.MaxDoses));
        _condition = state.Condition();
        _remaining = state.DormantTicks > 0 || _rate <= 0 ? Loc.GetString("wg-bio-gauge-paused") :
            Loc.GetString("wg-bio-gauge-time", ("rate", _rate), ("minutes", state.Fuel / (2 * _rate * WGBioReserve.TickUnits)));
        _color = state.DormantTicks > 0 ? Color.LightBlue :
            state.Fuel < WGBioReserve.Capacity / 5 ? Color.OrangeRed : Color.Aquamarine;
    }

    /// <summary>Clear the actual hotbar, including wrapped rows and vertical layouts.</summary>
    public static Vector2 GaugePosition(UIBox2 screen, UIBox2? actions, float scale)
    {
        var gap = 10 * scale;
        var pos = screen.TopLeft + new Vector2(gap);
        if (actions is not { } bar || bar.Right <= screen.Left || bar.Left >= screen.Right ||
            bar.Bottom <= screen.Top || bar.Top >= screen.Bottom || bar.Width <= 0 || bar.Height <= 0)
            return pos;

        if (bar.Height > bar.Width)
        {
            pos.X = bar.Right + gap;
            pos.Y = MathF.Max(pos.Y, bar.Top);
        }
        else
            pos.Y = bar.Bottom + gap;
        return pos;
    }

    /// <summary>Show the last sample through walls and keep distant beats at the edge of the view.</summary>
    private void DrawPulses(in OverlayDrawArgs args, WGBioStatusComponent status, UIBox2 screen, float scale)
    {
        if (status.Pulses.Length == 0 || args.ViewportControl is not { } viewport)
            return;

        var handle = args.ScreenHandle;
        var phase = (float) (_time.CurTime.TotalSeconds % 1);
        var extent = Vector2.Max(Vector2.Zero, screen.Size / 2 - new Vector2(18 * scale));
        foreach (var pulse in status.Pulses)
        {
            if (pulse.Location.MapId != args.MapId)
                continue;

            var delta = viewport.WorldToScreen(pulse.Location.Position) - screen.Center;
            var factor = MathF.Min(1, MathF.Min(extent.X / MathF.Max(1, MathF.Abs(delta.X)),
                extent.Y / MathF.Max(1, MathF.Abs(delta.Y))));
            var point = screen.Center + delta * factor;
            var color = pulse.Critical ? Critical : Pulse;
            handle.DrawCircle(point, 8 * scale, Panel);
            handle.DrawCircle(point, (8 + 9 * phase) * scale, color.WithAlpha(1 - phase), false);
            if (pulse.Critical)
            {
                handle.DrawRect(UIBox2.FromDimensions(point - new Vector2(6, 2) * scale, new Vector2(12, 4) * scale), color);
                handle.DrawRect(UIBox2.FromDimensions(point - new Vector2(2, 6) * scale, new Vector2(4, 12) * scale), color);
            }
            else
                handle.DrawCircle(point, (5 - 2 * phase) * scale, color);
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entities.TryGetComponent<WGBioStatusComponent>(_player.LocalEntity, out var status) || status.State == "")
            return;

        UpdateReading(status);
        var scale = (args.ViewportControl as Control)?.UIScale ?? 1f;
        var screen = WolfmedSyntheticHudLayout.Screen(in args);
        DrawPulses(in args, status, screen, scale);
        var actions = _ui.GetActiveUIWidgetOrNull<ActionsBar>()?.ActionsContainer;
        var pos = GaugePosition(screen, actions is { VisibleInTree: true } ? actions.GlobalPixelRect : null, scale);
        var votes = _ui.ActiveScreen switch
        {
            DefaultGameScreen game => game.VoteMenu,
            SeparatedChatGameScreen separated => separated.VoteMenu,
            _ => null,
        };
        if (votes is { VisibleInTree: true, Height: > 0 } && votes.GlobalPixelRect.Bottom > pos.Y)
            pos.Y = votes.GlobalPixelRect.Bottom + 10 * scale;

        var handle = args.ScreenHandle;
        var pixel = scale * 1.5f;
        UIBox2 Region(int x, int y, int width, int height) =>
            UIBox2.FromDimensions(pos + new Vector2(x, y) * pixel, new Vector2(width, height) * pixel);

        var textPos = pos + new Vector2(47, 19) * scale;
        var width = MathF.Max(handle.GetDimensions(_font, _level, scale).X,
            MathF.Max(handle.GetDimensions(_font, _condition, scale).X, handle.GetDimensions(_font, _remaining, scale).X));
        handle.DrawRect(UIBox2.FromDimensions(textPos - new Vector2(15, 5) * scale,
            new Vector2(width + 23 * scale, 67 * scale)), Panel);
        handle.DrawString(_font, textPos, _level, scale, Text);
        handle.DrawString(_font, textPos + new Vector2(0, 20) * scale, _remaining, scale, Detail);
        handle.DrawString(_font, textPos + new Vector2(0, 40) * scale, _condition, scale, _color);

        var cylinder = Region(0, 0, 32, 64);
        handle.DrawTextureRect(_chamber, cylinder);
        if (_height > 0)
        {
            var top = Bottom - _height;
            handle.DrawTextureRectRegion(_liquid, Region(8, top, 16, _height), new UIBox2(8, top, 24, Bottom));
            handle.DrawTextureRectRegion(_surface, Region(8, top - 2, 16, 5), new UIBox2(8, 0, 24, 5));
        }
        handle.DrawTextureRect(_glass, cylinder);
        handle.DrawRect(Region(13, 58, 6, 2), _color);
    }
}
