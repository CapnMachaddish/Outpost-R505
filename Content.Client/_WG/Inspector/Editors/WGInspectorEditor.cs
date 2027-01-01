using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Inspector;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Reflection;

namespace Content.Client._WG.Inspector.Editors;

/// <summary>
/// Offers a control for values of some type. A class that extends this is found by itself: a module adds an editor for
/// its own type in its own folder. The server reads and checks the text the control submits, so an editor decides
/// nothing about what is allowed.
/// </summary>
public abstract class WGInspectorEditor
{
    /// <summary>The editor with the highest priority that fits is used. The Inspector's own ones are at 0 and below.</summary>
    public virtual int Priority => 0;

    /// <summary>Whether it can show this value. Kind and type of a row stay the same while it is shown.</summary>
    public abstract bool Fits(WGInspectorRow row);

    public abstract WGInspectorEditorControl Create();
}

/// <summary>The control for one value. It is shown again on every refresh and must keep what is half typed.</summary>
public abstract class WGInspectorEditorControl : BoxContainer
{
    /// <summary>Raised with the text of the new value, or null for no value.</summary>
    public event Action<string?>? OnSubmit;

    /// <summary>Raised to look at an entity.</summary>
    public event Action<NetEntity>? OnOpenEntity;

    protected WGInspectorEditorControl()
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 4;
        HorizontalExpand = true;
        VerticalAlignment = VAlignment.Center;
    }

    /// <summary>Whether something is typed that wasn't submitted or taken yet.</summary>
    public virtual bool Pending => false;

    /// <summary>Shows the value the server sent.</summary>
    public abstract void Display(WGInspectorRow row);

    /// <summary>The server took the value that was submitted: what was typed is no longer pending.</summary>
    public virtual void Settle()
    {
    }

    private WGPanelIcon? _lock;

    /// <summary>Whether it shows that its value can't be changed.</summary>
    public bool Locked { get; private set; }

    /// <summary>Switches a control off or on, and makes it look so: the skins draw a switch the same either way.</summary>
    protected void Lock(BaseButton control, bool locked)
    {
        Locked = locked;
        control.Disabled = locked;
        control.Modulate = locked ? Color.White.WithAlpha(0.5f) : Color.White;
        control.ToolTip = locked ? Loc.GetString("wg-inspector-refuse-readonly") : null;
        if (_lock == null)
        {
            WGPanelToolTip.Use(control, false);
            _lock = new WGPanelIcon("lock", WGPanelStyle.Muted);
            AddChild(_lock);
            _lock.SetPositionInParent(0);
        }

        _lock.Visible = locked;
    }

    protected void Submit(string? text)
    {
        OnSubmit?.Invoke(text);
    }

    protected void OpenEntity(NetEntity entity)
    {
        OnOpenEntity?.Invoke(entity);
    }
}

/// <summary>Finds every editor once and picks the one for a value.</summary>
public sealed class WGInspectorEditors
{
    private readonly List<WGInspectorEditor> _editors;

    public WGInspectorEditors(IReflectionManager reflection, IDynamicTypeFactory factory)
    {
        _editors = reflection.GetAllChildren<WGInspectorEditor>()
            .Select(type => factory.CreateInstance<WGInspectorEditor>(type))
            .OrderByDescending(editor => editor.Priority)
            .ToList();
    }

    public WGInspectorEditor For(WGInspectorRow row)
    {
        return _editors.First(editor => editor.Fits(row));
    }
}
