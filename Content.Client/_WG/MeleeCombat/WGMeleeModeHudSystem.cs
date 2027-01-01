using System.Linq;
using System.Numerics;
using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.CombatMode;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.MeleeCombat;

/// <summary>
/// Shows the local fighter's attack mode beside the targeting doll while in combat mode, and cycles it when clicked.
/// </summary>
public sealed partial class WGMeleeModeHudSystem : EntitySystem
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private WGMeleeCombatSystem _combat = default!;

    private const float RefreshInterval = 0.1f;
    private const float Gap = 6f;

    private WGMeleeModeHud _hud = default!;
    private float _untilRefresh;

    public bool HudVisible => _hud.Visible;
    public string HudMode => _hud.ModeText;

    public override void Initialize()
    {
        UpdatesOutsidePrediction = true;
        base.Initialize();

        _hud = new WGMeleeModeHud(_resources) { Visible = false };
        _hud.OnPressed += () => RaisePredictiveEvent(new WGCycleMeleeModeEvent());
        _ui.PopupRoot.AddChild(_hud);
        LayoutContainer.SetAnchorPreset(_hud, LayoutContainer.LayoutPreset.TopLeft);
    }

    public override void Shutdown()
    {
        _hud.Orphan();
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _untilRefresh -= frameTime;
        if (_untilRefresh > 0f)
            return;

        _untilRefresh = RefreshInterval;
        if (_player.LocalEntity is not { } uid || !HasComp<WGMeleeCombatantComponent>(uid) ||
            !_combatMode.IsInCombatMode(uid))
        {
            _hud.Visible = false;
            return;
        }

        var weapon = _combat.HeldWeapon(uid);
        var modes = _combat.GetModes(uid, weapon);
        if (modes.Count == 0)
        {
            _hud.Visible = false;
            return;
        }

        var current = _combat.CurrentMode(uid, weapon);
        var index = 0;
        for (var i = 0; i < modes.Count; i++)
        {
            if (modes[i] == current.ID)
                index = i;
        }

        var names = modes.Select(id => _proto.TryIndex(id, out var mode) ? Loc.GetString(mode.Name) : id.Id);
        var key = _input.TryGetKeyBinding(WGMeleeKeys.WGMeleeCycleMode, out var binding)
            ? binding.GetKeyString()
            : Loc.GetString("wg-melee-mode-hud-unbound");
        var name = Loc.GetString(current.Name);

        _hud.Set(
            Loc.GetString("wg-melee-mode-hud-caption", ("index", index + 1), ("count", modes.Count)),
            name,
            current.Color,
            Loc.GetString("wg-melee-mode-hud-tooltip",
                ("mode", name),
                ("description", Loc.GetString(current.Description)),
                ("modes", string.Join(", ", names)),
                ("count", modes.Count),
                ("key", key)));
        _hud.Visible = true;
        Position();
    }

    /// <summary>Just left of the targeting doll, level with its bottom; the bottom right of the game view without one.</summary>
    private void Position()
    {
        var root = _ui.PopupRoot;
        var size = new Vector2(MathF.Max(_hud.Width, WGMeleeModeHud.PanelWidth),
            MathF.Max(_hud.Height, WGMeleeModeHud.PanelHeight));

        // The game view, not the whole window: the separated layout puts chat beside it.
        var area = UIBox2.FromDimensions(Vector2.Zero, root.Size);
        if (_ui.ActiveScreen?.GetWidget<MainViewport>() is { Visible: true, Width: > 0, Height: > 0 } viewport)
            area = UIBox2.FromDimensions(viewport.GlobalPosition - root.GlobalPosition, viewport.Size);

        var right = area.Right - Gap;
        var bottom = area.Bottom - Gap;
        if (_ui.GetActiveUIWidgetOrNull<TargetingControl>() is { Visible: true, Width: > 0 } target)
        {
            var position = target.GlobalPosition - root.GlobalPosition;
            right = position.X - Gap;
            bottom = position.Y + target.Height;
        }

        var left = MathF.Max(area.Left, right - size.X);
        var top = MathF.Max(area.Top, MathF.Min(bottom, area.Bottom) - size.Y);
        LayoutContainer.SetPosition(_hud, new Vector2(left, top));
    }
}
