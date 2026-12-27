using Content.Client._WG.FontAwesome;
using Content.Client._WG.Inspector.Editors;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.Inspector;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Inspector;

/// <summary>What a row asks its window to do.</summary>
public interface IWGInspectorRowOwner
{
    void Change(WGInspectorRowControl control, WGInspectorOp op, string? text, string key = "");
    void Toggle(WGInspectorRow row);
    void Pin(WGInspectorRow row);
    void AskMany(WGInspectorRow row);
    void OpenEntity(NetEntity entity);
}

/// <summary>
/// One value: a pin, its name, the server's value in a fitting control, the client's beside it, and what else can be
/// done with it. It stays the same control over refreshes, so what is half typed in it stays.
/// </summary>
public sealed class WGInspectorRowControl : BoxContainer
{
    public const float NameWidth = 210;
    public const float ClientWidth = 170;
    private const float Indent = 14;

    private readonly IWGInspectorRowOwner _owner;
    private readonly WGInspectorEditors _editors;
    private readonly Button _pin;
    private readonly Button _open;
    private readonly Control _indent = new();
    private readonly Label _name;
    private readonly BoxContainer _value = WGInspectorUi.Row();
    private readonly Button _back;
    private readonly Button _none;
    private readonly Button _many;
    private readonly Button _remove;
    private readonly Label _client;
    private readonly WGInspectorNote _error = new() { Margin = new Thickness(NameWidth + 40, 0, 0, 2) };
    private readonly BoxContainer _add;
    private readonly LineEdit _addKey;
    private readonly LineEdit _addText;

    private WGInspectorEditor? _editor;
    private WGInspectorEditorControl? _control;
    private bool _adding;

    /// <summary>The value as it was sent last.</summary>
    public WGInspectorRow Row { get; private set; } = new();

    /// <summary>What the value was when the player began to type, so that a list entry that moved isn't overwritten.</summary>
    public string Expected { get; private set; } = string.Empty;

    /// <summary>The control the value is shown in, for tests.</summary>
    public WGInspectorEditorControl? Editor => _control;

    /// <summary>The value's name and the client's own value, for tests.</summary>
    public Label NameLabel => _name;
    public Label ClientLabel => _client;

    /// <summary>Why the last change of this value was refused.</summary>
    public string Error => _error.Shown;

    public WGInspectorRowControl(IWGInspectorRowOwner owner, WGInspectorEditors editors)
    {
        _owner = owner;
        _editors = editors;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;

        _pin = WGInspectorUi.Icon("thumbtack", Loc.GetString("wg-inspector-pin"), () => _owner.Pin(Row));
        _pin.ToggleMode = true;
        _open = WGInspectorUi.Icon("caret-right", Loc.GetString("wg-inspector-open"), () => _owner.Toggle(Row));
        _name = WGInspectorUi.Line(string.Empty);
        _name.HorizontalExpand = false;
        _back = WGInspectorUi.Icon("rotate-left", string.Empty, () => _owner.Change(this, WGInspectorOp.Set, Row.Original.Null ? null : Row.Original.Text));
        _none = WGInspectorUi.Icon("ban", Loc.GetString("wg-inspector-set-none"), () => _owner.Change(this, WGInspectorOp.Set, null));
        _many = WGInspectorUi.Icon("layer-group", Loc.GetString("wg-inspector-many-tooltip"), () => _owner.AskMany(Row));
        _remove = WGInspectorUi.Icon("xmark", Loc.GetString("wg-inspector-entry-remove"), () => _owner.Change(this, WGInspectorOp.Remove, string.Empty));
        _client = WGInspectorUi.Line(string.Empty);
        _client.HorizontalExpand = false;
        _client.SetWidth = ClientWidth;

        _addKey = new LineEdit { PlaceHolder = Loc.GetString("wg-inspector-entry-key"), SetWidth = 140 };
        _addText = new LineEdit { PlaceHolder = Loc.GetString("wg-inspector-entry-text"), HorizontalExpand = true };
        _addText.OnTextEntered += _ => Add();
        _add = WGInspectorUi.Row(_addKey, _addText, WGInspectorUi.Text(Loc.GetString("wg-inspector-entry-add"), Add));
        _add.Margin = new Thickness(NameWidth + 40, 0, ClientWidth, 2);

        AddChild(WGInspectorUi.Row(_pin, _indent, _open, _name, _value, _back, _none, _many, _remove, _client));
        AddChild(_error);
        AddChild(_add);
    }

    /// <summary>Shows a value, with the client's own if it has one.</summary>
    public void Display(WGInspectorRow row, WGInspectorValue? client, bool pinned, bool inPins)
    {
        Row = row;
        var skin = WGInspectorUi.Skin;
        var indent = inPins ? 0 : row.Depth * Indent;
        _indent.SetWidth = indent;
        _pin.Pressed = pinned;
        _open.Visible = row.CanOpen;
        WGFontAwesome.SetIcon(_open.Label, row.Opened ? "caret-down" : "caret-right", 10);

        var name = row.Path.Steps.Length > 0 && row.Path.Steps[^1].StartsWith('#') ? row.Name : WGInspectorFormat.Words(row.Name);
        name = inPins ? $"{WGInspectorFormat.Words(row.Path.Component)}: {name}" : name;
        _name.SetWidth = Math.Max(60, NameWidth - indent - (row.CanOpen ? 30 : 0));
        var details = row.Differs
            ? Loc.GetString("wg-inspector-name-differs", ("path", row.Path.ToString()), ("type", row.Type), ("original", Show(row.Original)))
            : Loc.GetString("wg-inspector-name", ("path", row.Path.ToString()), ("type", row.Type));
        WGInspectorUi.Say(_name, name, $"{name}\n{details}");

        // The colour isn't the only sign: the button that puts it back is only there while it differs.
        _name.FontColorOverride = row.Differs ? skin.Accent : null;

        var editor = _editors.For(row);
        if (_control == null || editor != _editor)
        {
            _value.RemoveAllChildren();
            _editor = editor;
            _control = editor.Create();
            _control.OnSubmit += text => _owner.Change(this, WGInspectorOp.Set, text);
            _control.OnOpenEntity += _owner.OpenEntity;
            _value.AddChild(_control);
        }

        _control.Display(row);
        if (!_control.Pending)
            Expected = row.Value.Text ?? string.Empty;

        _back.Visible = row.Editable && row.Differs && !row.Original.Cut && row.Original.Count == null;
        _back.ToolTip = Loc.GetString("wg-inspector-back", ("original", Show(row.Original)));
        _none.Visible = row.Editable && row.Nullable && !row.Value.Null;
        _many.Visible = row.Editable && !inPins && !InList(row.Path);
        _remove.Visible = row.CanRemove && !inPins;

        _adding = row is { CanAdd: true, Opened: true } && !inPins;
        _add.Visible = _adding;
        _addKey.Visible = row.HasKeys;

        ShowClient(row, client, skin);
    }

    private void ShowClient(WGInspectorRow row, WGInspectorValue? client, WolfgateSkin skin)
    {
        if (client is not { } value)
        {
            _client.Text = "-";
            _client.ToolTip = Loc.GetString("wg-inspector-client-none");
            _client.FontColorOverride = skin.TextMuted;
            return;
        }

        // An object is only named here, and a cut text can differ past its end.
        var differs = row.Kind == WGInspectorKind.Object
            ? value.Null != row.Value.Null
            : !row.Value.Cut && !WGInspectorValue.Same(value, row.Value);
        var text = Show(value);
        _client.Text = differs ? Loc.GetString("wg-inspector-client-differs", ("value", text)) : text;
        _client.ToolTip = text;
        _client.FontColorOverride = differs ? skin.Caution : skin.TextMuted;
    }

    /// <summary>Shows how a change of this value went.</summary>
    public void ShowResult(bool ok, string text)
    {
        _error.Say(ok ? string.Empty : text, WGInspectorUi.Skin.Danger);
        if (!ok)
            return;

        _control?.Settle();
        if (!_adding)
            return;

        _addKey.Text = string.Empty;
        _addText.Text = string.Empty;
    }

    private void Add()
    {
        if (_adding)
            _owner.Change(this, WGInspectorOp.Add, _addText.Text, _addKey.Text);
    }

    private static bool InList(WGInspectorPath path)
    {
        foreach (var step in path.Steps)
        {
            if (step.Length > 0 && step[0] is '#' or '@' or '=')
                return true;
        }

        return false;
    }

    /// <summary>A value as one line of text.</summary>
    public static string Show(WGInspectorValue value)
    {
        if (value.Null)
            return Loc.GetString("wg-inspector-none");

        var text = value.Text ?? string.Empty;
        if (value.Count is not { } count)
            return text;

        return text.Length == 0
            ? Loc.GetString("wg-inspector-entries-only", ("count", count))
            : Loc.GetString("wg-inspector-entries", ("count", count), ("entries", text));
    }
}
