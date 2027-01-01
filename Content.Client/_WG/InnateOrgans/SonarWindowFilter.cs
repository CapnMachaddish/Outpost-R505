using System.Linq;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.InnateOrgans;

/// <summary>
/// Sits over every window and draws the ones that belong to something in the world again, as raised lines without colour.
/// The game's own windows, such as the options, stay as they are.
/// </summary>
public sealed partial class SonarWindowFilter : Control
{
    private static readonly ProtoId<ShaderPrototype> Shader = "WGSonarScreen";

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly HashSet<Control> _devices = new();
    private readonly ShaderInstance _shader;
    private IRenderTexture? _target;

    public SonarWindowFilter()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototypes.Index(Shader).InstanceUnique();
        MouseFilter = MouseFilterMode.Ignore;
        LayoutContainer.SetAnchorPreset(this, LayoutContainer.LayoutPreset.Wide);
    }

    /// <summary>Whether a window is drawn as raised lines.</summary>
    public bool Covers(Control window) => _devices.Contains(window);

    public void Attach()
    {
        var root = _ui.WindowRoot;
        foreach (var window in root.Children)
        {
            OnOpened(window);
        }

        root.OnChildAdded += OnOpened;
        root.OnChildRemoved += OnClosed;
        root.AddChild(this);
    }

    public void Detach()
    {
        var root = _ui.WindowRoot;
        root.OnChildAdded -= OnOpened;
        root.OnChildRemoved -= OnClosed;
        Orphan();
        _devices.Clear();
        _target?.Dispose();
        _target = null;
        _shader.Dispose();
    }

    /// <summary>Goes back over any window opened or raised since the last frame.</summary>
    public void KeepOnTop()
    {
        if (Parent is { } root && GetPositionInParent() != root.ChildCount - 1)
            SetPositionLast();
    }

    /// <summary>A window opened while the player uses something is taken for that thing's own.</summary>
    private void OnOpened(Control window)
    {
        if (window != this && _player.LocalEntity is { } player && _entities.System<UserInterfaceSystem>().GetActorUis(player).Any())
            _devices.Add(window);
    }

    private void OnClosed(Control window) => _devices.Remove(window);

    protected override void Draw(IRenderHandle renderHandle)
    {
        if (Parent is not { } root || _devices.Count == 0 || PixelWidth <= 0 || PixelHeight <= 0)
            return;

        var handle = renderHandle.DrawingHandleScreen;
        var covered = false;
        for (var i = 0; i < root.ChildCount; i++)
        {
            var window = root.GetChild(i);
            if (window == this || !window.Visible)
                continue;

            if (!_devices.Contains(window))
            {
                // It was over the ones just drawn, so it has to be again.
                if (covered)
                    _ui.RenderControl(renderHandle, window, window.PixelPosition);
                continue;
            }

            covered = true;
            DrawRaised(renderHandle, handle, window);
        }
    }

    private void DrawRaised(IRenderHandle renderHandle, DrawingHandleScreen handle, Control window)
    {
        if (_target?.Size != PixelSize)
        {
            _target?.Dispose();
            _target = _clyde.CreateRenderTarget(PixelSize, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "wg-sonar-window");
        }

        renderHandle.RenderInRenderTarget(_target, () =>
        {
            handle.SetTransform(System.Numerics.Matrix3x2.Identity);
            renderHandle.SetScissor(null);
            _ui.RenderControl(renderHandle, window, window.PixelPosition);
        }, Color.Transparent);

        var box = UIBox2.FromDimensions(window.PixelPosition, window.PixelSize);
        handle.UseShader(_shader);
        handle.DrawTextureRectRegion(_target.Texture, box, box);
        handle.UseShader(null);
    }
}
