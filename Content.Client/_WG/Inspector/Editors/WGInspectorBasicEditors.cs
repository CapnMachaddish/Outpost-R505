using System.Numerics;
using Content.Client._WG.PlayerPanel;
using Content.Client._WG.ShipAdmin;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Inspector;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Inspector.Editors;

/// <summary>A text field for everything without a control of its own, and for values that can only be read.</summary>
public sealed class WGInspectorTextEditor : WGInspectorEditor
{
    public override int Priority => -100;
    public override bool Fits(WGInspectorRow row) => true;
    public override WGInspectorEditorControl Create() => new WGInspectorTextControl();
}

public sealed class WGInspectorBoolEditor : WGInspectorEditor
{
    public override bool Fits(WGInspectorRow row) => row.Kind == WGInspectorKind.Bool && !row.Nullable;
    public override WGInspectorEditorControl Create() => new WGInspectorBoolControl();
}

public sealed class WGInspectorEnumEditor : WGInspectorEditor
{
    public override bool Fits(WGInspectorRow row) => row is { Kind: WGInspectorKind.Enum, Options: not null };
    public override WGInspectorEditorControl Create() => new WGInspectorEnumControl();
}

public sealed class WGInspectorColorEditor : WGInspectorEditor
{
    public override bool Fits(WGInspectorRow row) => row.Kind == WGInspectorKind.Color;
    public override WGInspectorEditorControl Create() => new WGInspectorColorControl();
}

public sealed class WGInspectorPrototypeEditor : WGInspectorEditor
{
    public override bool Fits(WGInspectorRow row) => row is { Kind: WGInspectorKind.Prototype, ProtoKind: not null };
    public override WGInspectorEditorControl Create() => new WGInspectorPrototypeControl();
}

public sealed class WGInspectorEntityEditor : WGInspectorEditor
{
    public override bool Fits(WGInspectorRow row) => row.Kind == WGInspectorKind.Entity;
    public override WGInspectorEditorControl Create() => new WGInspectorEntityControl();
}

/// <summary>
/// A field for the text of a value. While something else is typed than the value, a refresh leaves it alone, and buttons
/// to write it or drop it are shown. Enter writes it too.
/// </summary>
[Virtual]
public class WGInspectorTextControl : WGInspectorEditorControl
{
    /// <summary>The field itself, for controls that add to it and for tests.</summary>
    public readonly LineEdit Field = new() { HorizontalExpand = true, MinWidth = 60 };

    private readonly Button _write;
    private readonly Button _drop;
    private string _shown = string.Empty;

    private bool _pending;

    public override bool Pending => _pending;

    public WGInspectorTextControl()
    {
        _write = WGInspectorUi.Icon("check", Loc.GetString("wg-inspector-write"), () => Submit(Field.Text));
        _drop = WGInspectorUi.Icon("xmark", Loc.GetString("wg-inspector-drop"), Drop);
        Field.OnTextChanged += _ => SetPending(Field.Text != _shown);
        Field.OnTextEntered += _ =>
        {
            if (Field.Editable)
                Submit(Field.Text);
        };
        WGPanelToolTip.Use(Field, false);
        AddChild(Field);
        AddChild(_write);
        AddChild(_drop);
        SetPending(false);
    }

    public override void Display(WGInspectorRow row)
    {
        _shown = row.Value.Null ? string.Empty : WGInspectorRowControl.Show(row.Value);
        Field.Editable = row.Editable;
        Field.ToolTip = _shown;
        Field.PlaceHolder = row.Value.Null ? Loc.GetString("wg-inspector-none") : null;
        if (Pending && row.Editable)
        {
            SetPending(Field.Text != _shown);
            return;
        }

        Field.Text = _shown;
        SetPending(false);
    }

    public override void Settle()
    {
        SetPending(false);
    }

    /// <summary>Puts a text in the field as if it was typed.</summary>
    protected void Fill(string text)
    {
        Field.Text = text;
        SetPending(text != _shown);
    }

    private void Drop()
    {
        Field.Text = _shown;
        SetPending(false);
    }

    private void SetPending(bool pending)
    {
        _pending = pending;
        _write.Visible = pending;
        _drop.Visible = pending;
    }
}

/// <summary>A switch.</summary>
public sealed class WGInspectorBoolControl : WGInspectorEditorControl
{
    private readonly CheckBox _box = new();

    public WGInspectorBoolControl()
    {
        _box.OnPressed += _ => Submit(_box.Pressed ? "true" : "false");
        AddChild(_box);
    }

    public override void Display(WGInspectorRow row)
    {
        _box.Pressed = row.Value.Text == "true";
        _box.Text = Loc.GetString(_box.Pressed ? "wg-inspector-on" : "wg-inspector-off");
        Lock(_box, !row.Editable);
    }
}

/// <summary>A list of the names an enum has, with a search in it.</summary>
public sealed class WGInspectorEnumControl : WGInspectorEditorControl
{
    private const int None = 0;

    private readonly WGShipAdminDropdown _names = new() { HorizontalExpand = true };
    private string[] _options = Array.Empty<string>();
    private bool _filled;

    public WGInspectorEnumControl()
    {
        _names.OnItemSelected += args => Submit(args.Id == None ? null : _options[args.Id - 1]);
        AddChild(_names);
    }

    public override void Display(WGInspectorRow row)
    {
        if (!_filled)
        {
            _filled = true;
            _options = row.Options ?? _options;
            _names.AddItem(Loc.GetString("wg-inspector-none"), None);
            for (var i = 0; i < _options.Length; i++)
            {
                _names.AddItem(WGInspectorFormat.Words(_options[i]), i + 1);
            }

            _names.SetItemDisabled(_names.GetIdx(None), !row.Nullable);
        }

        _names.SelectId(Array.IndexOf(_options, row.Value.Text ?? string.Empty) + 1);
        Lock(_names, !row.Editable);
    }
}

/// <summary>A colour as text, with the colour picker beside it.</summary>
public sealed class WGInspectorColorControl : WGInspectorTextControl
{
    private readonly WolfgateColorPicker _picker = new(false);

    public WGInspectorColorControl()
    {
        _picker.OnColorChanged += color => Fill(color.ToHex());
        AddChild(_picker);
        _picker.SetPositionInParent(0);
    }

    public override void Display(WGInspectorRow row)
    {
        base.Display(row);
        if (!Pending && Color.TryFromHex(row.Value.Text ?? string.Empty, out var color))
            _picker.Color = color;

        // The picker has no disabled state, so it is left out where nothing can be changed.
        _picker.Visible = row.Editable;
    }
}

/// <summary>A prototype's id, with its picture if it is an entity and a list to pick from.</summary>
public sealed partial class WGInspectorPrototypeControl : WGInspectorTextControl
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly TextureRect _picture = new()
    {
        SetSize = new Vector2(24, 24),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        VerticalAlignment = VAlignment.Center,
    };

    private readonly Button _pick;
    private string _kind = string.Empty;
    private string? _pictured;

    public WGInspectorPrototypeControl()
    {
        IoCManager.InjectDependencies(this);
        _pick = WGInspectorUi.Icon("magnifying-glass", Loc.GetString("wg-inspector-pick"), Pick);
        AddChild(_picture);
        _picture.SetPositionInParent(0);
        AddChild(_pick);
    }

    public override void Display(WGInspectorRow row)
    {
        base.Display(row);
        _kind = row.ProtoKind ?? string.Empty;
        _pick.Visible = row.Editable && _prototypes.HasKind(_kind);
        var id = row.Value.Text ?? string.Empty;
        if (id == _pictured)
            return;

        _pictured = id;
        _picture.Texture = _kind == "entity" && _prototypes.TryIndex<EntityPrototype>(id, out var prototype)
            ? _entities.System<SpriteSystem>().Frame0(prototype)
            : null;
        _picture.Visible = _picture.Texture != null;
    }

    private void Pick()
    {
        new WGInspectorPicker(Loc.GetString("wg-inspector-pick-title"), WGInspectorPicker.Prototypes(_prototypes, _kind), Submit).OpenCentered();
    }
}

/// <summary>An entity by its number, with a button that goes to it.</summary>
public sealed class WGInspectorEntityControl : WGInspectorTextControl
{
    private readonly Button _open;
    private readonly WGPanelFace _face = new(null, string.Empty, true);
    private NetEntity? _entity;

    public WGInspectorEntityControl()
    {
        _open = WGPlayerPanelParts.Bare(null, _ =>
        {
            if (_entity is { } entity)
                OpenEntity(entity);
        });
        _open.AddStyleClass(WGPanelStyle.Button);
        _open.AddChild(_face);
        _open.HorizontalExpand = true;
        WGPanelToolTip.Use(_open, false);
        AddChild(_open);
        _open.SetPositionInParent(0);
        Field.HorizontalExpand = false;
        Field.SetWidth = 90;
    }

    public override void Display(WGInspectorRow row)
    {
        base.Display(row);
        _entity = row.Link;
        _open.Visible = row.Link != null;
        _face.Text.Text = row.LinkName ?? string.Empty;
        _open.ToolTip = $"{row.LinkName}\n{Loc.GetString("wg-inspector-open-entity")}";
    }
}
