using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.CharacterStudio.UI;

// The tools of StudioTools as rows of this window: their names and tooltips, and Find a Tool, which opens the room a tool is
// in and points at it.
public sealed partial class CharacterStudioWindow
{
    private const float FindWidth = 220;

    /// <summary>How many times the screen is drawn before a tool is pointed at, as what was opened for it has to be laid out.</summary>
    private const int RevealFrames = 3;

    /// <summary>How far under the top of the panel a tool is scrolled to.</summary>
    private const float RevealRoom = 40;

    private readonly Dictionary<string, Control> _toolRows = new();

    /// <summary>The menus, for the tools that are in one.</summary>
    private readonly Dictionary<string, StudioMenu> _toolMenus = new();

    private LineEdit _find = default!;
    private readonly Popup _finds = new() { CloseOnClick = true };
    private readonly BoxContainer _findRows = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };

    /// <summary>The tools listed now, best first.</summary>
    private List<StudioTool> _found = new();

    private Control? _revealed;
    private int _revealIn;
    private StudioHighlight? _highlight;

    /// <summary>The rows of the tools, by id.</summary>
    public IReadOnlyDictionary<string, Control> ToolRows => _toolRows;

    /// <summary>What Find a Tool points at now, if anything.</summary>
    public Control? Highlighted => _highlight is { Parent: not null } ? _highlight.Around : null;

    #region Rows

    /// <summary>Makes a control a tool's row, for Find a Tool to point at.</summary>
    private T Mark<T>(string id, T row, StudioMenu? menu = null) where T : Control
    {
        _toolRows[StudioTools.Get(id).Id] = row;
        if (menu != null)
            _toolMenus[id] = menu;

        return row;
    }

    /// <summary>Makes a control a tool's row, with its old name and what it does in the tooltips.</summary>
    private T ToolRow<T>(string id, T row, StudioMenu? menu = null) where T : Control
    {
        Explain(StudioTools.Get(id), row, row);
        return Mark(id, row, menu);
    }

    /// <summary>
    /// Has a row and all in it explain themselves. The tooltips are put together when they are shown, as many change with
    /// what is picked.
    /// </summary>
    private static void Explain(StudioTool tool, Control row, Control control)
    {
        // A menu of names says the one picked over what its setting is for.
        if (control.TooltipSupplier == null || control is StudioNames)
            control.TooltipSupplier = sender => TipOf(tool, row, sender);

        foreach (var child in control.Children)
        {
            Explain(tool, row, child);
        }
    }

    private static Tooltip TipOf(StudioTool tool, Control row, Control sender)
    {
        return new Tooltip { Text = TipText(tool, row, sender) };
    }

    /// <summary>What is said about a control of a tool: its own tooltip or that of what it is in, else what the tool does; then its old name.</summary>
    public static string TipText(StudioTool tool, Control row, Control sender)
    {
        string? text = null;
        for (var at = sender; at != null; at = at.Parent)
        {
            text = at.ToolTip;
            if (!string.IsNullOrWhiteSpace(text) || at == row)
                break;
        }

        if (string.IsNullOrWhiteSpace(text))
            text = tool.About;

        if (sender is StudioNames names)
            text = names.TipFor(text)!;

        return tool.Was is { } was && was != tool.Name ? $"{text}\n{Loc.GetString("wg-studio-tool-was", ("name", was))}" : text;
    }

    /// <summary>A setting with the tool's name in front.</summary>
    private BoxContainer ToolField(string id, Control control)
    {
        return ToolRow(id, Row(ToolLabel(id), Wide(control)));
    }

    /// <summary>Settings with the tool's name over them.</summary>
    private BoxContainer ToolBlock(string id, params Control[] controls)
    {
        var column = Column(ToolLabel(id));
        column.SeparationOverride = 2;
        foreach (var control in controls)
        {
            column.AddChild(control);
        }

        return ToolRow(id, column);
    }

    private static Label ToolLabel(string id)
    {
        return new Label
        {
            Text = StudioTools.Get(id).Label,
            MinWidth = FieldWidth,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Pass,
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
        };
    }

    private Button ToolButton(string id, Action pressed, StudioMenu? menu = null)
    {
        var button = new Button { Text = StudioTools.Get(id).Label };
        button.OnPressed += _ => pressed();
        menu?.ClosedBy(button);
        return ToolRow(id, button, menu);
    }

    private CheckBox ToolCheck(string id, bool pressed, Action<bool> toggled, StudioMenu? menu = null)
    {
        var box = new CheckBox { Text = StudioTools.Get(id).Label, Pressed = pressed };
        box.OnToggled += args => toggled(args.Pressed);
        return ToolRow(id, box, menu);
    }

    private static T Wide<T>(T control) where T : Control
    {
        control.HorizontalExpand = true;
        return control;
    }

    /// <summary>A square button showing a Font Awesome icon.</summary>
    private static ContainerButton GlyphButton(string icon, Action pressed)
    {
        var glyph = WGFontAwesome.Label(icon);
        glyph.HorizontalAlignment = HAlignment.Center;
        var button = new ContainerButton
        {
            StyleClasses = { ContainerButton.StyleClassButton, StyleWolfgate.StyleClassCreatorIconButton },
            Children = { glyph },
        };
        button.OnPressed += _ => pressed();
        return button;
    }

    #endregion

    #region Find a Tool

    private Control BuildFind()
    {
        _find = new LineEdit
        {
            Name = "FindTool",
            PlaceHolder = Loc.GetString("wg-studio-find"),
            TooltipSupplier = _ => FindTip(),
            MinWidth = FindWidth,
            VerticalAlignment = VAlignment.Center,
        };
        _find.OnTextChanged += _ => ListFinds();
        _find.OnFocusEnter += _ => ListFinds();
        _find.OnTextEntered += _ =>
        {
            if (_found.Count > 0)
                GoToTool(_found[0]);
        };
        _finds.AddChild(new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorBackdrop } });
        _finds.AddChild(new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorGroup }, Children = { _findRows } });
        _finds.OnPopupHide += _finds.Orphan;
        return _find;
    }

    /// <summary>Whether a tool is there for this character. The rest aren't told of.</summary>
    private bool Offers(StudioTool tool)
    {
        return tool.Id switch
        {
            "item-draw" or "item-own" => _anchorChoices.Exists(anchor => BodyRigRules.IsAnatomy(anchor.Slot)),
            "make-custom" => _doc.Body == null && BodiesEnabled,
            "visor" or "visor-edit" => SpeciesVisor != null,
            _ => _toolRows.ContainsKey(tool.Id),
        };
    }

    /// <summary>The tools that a search finds, best first.</summary>
    public List<StudioTool> FindTools(string text)
    {
        return StudioTools.Find(text, Offers);
    }

    /// <summary>What the box is for, until there is something in it to be hidden.</summary>
    private Control? FindTip()
    {
        return _find.Text.Length > 0 || _finds.Visible ? null : new Tooltip { Text = Loc.GetString("wg-studio-find-tooltip") };
    }

    private void ListFinds()
    {
        if (_find.Text.Length > 0)
            _find.HideTooltip();

        _found = FindTools(_find.Text);
        if (_find.Text.Trim().Length == 0 || _find.Root is not { } root)
        {
            CloseFinds();
            return;
        }

        _findRows.RemoveAllChildren();
        foreach (var tool in _found)
        {
            var place = StudioTools.RoomName(tool.Room);
            var notes = tool.Was is { } was && was != tool.Name
                ? Loc.GetString("wg-studio-find-place-was", ("room", place), ("name", was))
                : place;
            var button = new Button { Name = $"Found{tool.Id}", HorizontalExpand = true, ToolTip = tool.About };
            button.AddChild(new BoxContainer
            {
                SeparationOverride = 10,
                Children =
                {
                    new Label { Text = tool.Name, HorizontalExpand = true },
                    new Label { Text = notes, StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel } },
                },
            });
            button.OnPressed += _ => GoToTool(tool);
            _findRows.AddChild(button);
        }

        if (_found.Count == 0)
            _findRows.AddChild(new Label { Text = Loc.GetString("wg-studio-find-none") });

        // It leaves the tree each time it closes, which opening it again does first.
        CloseFinds();
        root.ModalRoot.AddChild(_finds);
        var below = _find.GlobalPosition.Y + _find.Size.Y + 2;
        _finds.Open(
            UIBox2.FromDimensions(new Vector2(_find.GlobalPosition.X, below), new Vector2(_find.Size.X, 0)),
            new Vector2(_find.GlobalPosition.X + _find.Size.X, below));
    }

    private void CloseFinds()
    {
        _finds.Close();
    }

    /// <summary>
    /// Opens the room, the tab and the fold or menu that a tool is in, picks something for it to work on if nothing fitting
    /// is picked, and points at it. While it has nothing to work on, points at what gives it that.
    /// </summary>
    public void GoToTool(StudioTool tool)
    {
        _find.Text = string.Empty;
        _find.ReleaseKeyboardFocus();
        CloseFinds();
        // Two tools can each be near the other.
        var tried = new HashSet<string>();
        for (var at = tool; at != null && tried.Add(at.Id); at = at.Near is { } near ? StudioTools.Get(near) : null)
        {
            if (OpenAt(at))
                return;
        }

        if (_doc.Body == null && BodiesEnabled)
            OpenAt(StudioTools.Get("make-custom"));
    }

    /// <summary>Goes to where a tool is, with something for it to work on, and points at it. False if it still isn't there.</summary>
    private bool OpenAt(StudioTool tool)
    {
        PickFor(tool);
        if (tool.Room is { } room)
            SetRoom(room, tool.Tab);

        // The view of the body moving has the place of the panel on a small screen.
        if (tool.Id.StartsWith("try-", StringComparison.Ordinal))
            ShowMovement(true);
        else if (!_movementBeside)
            ShowMovement(false);

        return Reveal(tool);
    }

    /// <summary>Picks a layer or a frame that a tool works on, unless one is picked. Changes nothing of the character.</summary>
    private void PickFor(StudioTool tool)
    {
        var body = _doc.Body;
        switch (tool.For)
        {
            case StudioFor.Body when _pick.Kind != StudioPickKind.Body:
                Pick(StudioPick.Body);
                break;
            case StudioFor.Part when body != null && (PickedPart == null || !Suits(tool, body, _pick.Id)):
                var part = Enumerable.Range(0, body.Parts.Count).FirstOrDefault(other => Suits(tool, body, other), -1);
                if (part >= 0)
                    Pick(StudioPick.Part(part));
                else if (PickedPart == null && body.Parts.Count > 0)
                    Pick(StudioPick.Part(0));

                break;
            case StudioFor.Marking when PickedMarking == null && _doc.Markings.Count > 0:
                Pick(StudioPick.Marking(_doc.Markings[0].Key));
                break;
            case StudioFor.Any when tool.Room == StudioRoom.Animate && PickedMarking != null:
            case StudioFor.Walk or StudioFor.Pose or StudioFor.Loop or StudioFor.Frame when PickedMarking != null:
                Pick(StudioPick.Body);
                break;
        }

        switch (tool.For)
        {
            case StudioFor.Walk when _motion.Trigger != BodyRigTrigger.Walk:
                PickMotion(BodyRigTrigger.Walk, 0);
                break;
            case StudioFor.Pose when _motion.Trigger != BodyRigTrigger.Pose && body?.Count(BodyRigTrigger.Pose) > 0:
                PickMotion(BodyRigTrigger.Pose, 0);
                break;
            case StudioFor.Loop when _motion.Trigger != BodyRigTrigger.Loop && body?.Count(BodyRigTrigger.Loop) > 0:
                PickMotion(BodyRigTrigger.Loop, 0);
                break;
            case StudioFor.Frame when PoseFrame == null && MotionFrames is { Count: > 0 }:
                PickPose(0);
                break;
        }

        // Frames of a loop are about its part only.
        if (tool.Id is "turn-items" or "reset-part" && PoseFrame != null && (PickedPart == null || OffLoop))
            Pick(StudioPick.Part(PickedLoop?.Part ?? 0));
    }

    /// <summary>Whether a tool has a use on a part, beyond being about parts.</summary>
    private bool Suits(StudioTool tool, BodyRigData body, int index)
    {
        var part = body.Parts[index];
        return tool.Id switch
        {
            "place-held" => BodyRigRules.Can(part, BodyRigAbility.Holds),
            "place-gear" => part.Mount.Length > 0,
            "visor-edit" => part.Visor,
            "visor" => part.Kind == BodyRigKind.None,
            "to-underwear" => _doc.CanDetachGarment(index),
            "holds" or "moves" or "wing" => BodyRigRules.TakesAbilities(part.Kind),
            _ => true,
        };
    }

    /// <summary>Opens the fold or the menu a tool is in and points at it. False while it isn't there to be seen.</summary>
    private bool Reveal(StudioTool tool)
    {
        if (!_toolRows.TryGetValue(tool.Id, out var row))
            return false;

        if (_toolMenus.TryGetValue(tool.Id, out var menu))
        {
            if (!menu.VisibleInTree || !row.Visible)
                return false;

            menu.Open();
        }

        if (_folds.Find(fold => fold.Holds(row)) is { Open: false } closed)
        {
            closed.Open = true;
            if (!row.VisibleInTree)
            {
                closed.Open = false;
                return false;
            }

            RememberFold(closed);
        }

        if (!row.VisibleInTree)
            return false;

        _highlight?.Orphan();
        _revealed = row;
        _revealIn = RevealFrames;
        return true;
    }

    /// <summary>Scrolls to what is to be pointed at, once it is laid out.</summary>
    private void FinishReveal()
    {
        if (_revealed is not { } row || --_revealIn > 0)
            return;

        _revealed = null;
        if (!row.VisibleInTree || row.Root is not { } root)
            return;

        for (var at = row.Parent; at != null; at = at.Parent)
        {
            if (at is not ScrollContainer scroll)
                continue;

            // One already in sight stays where it is.
            var top = row.GlobalPosition.Y - scroll.GlobalPosition.Y;
            if (top < 0 || top + row.Height > scroll.Height)
                scroll.VScrollTarget = MathF.Max(0, scroll.VScroll + top - RevealRoom);

            break;
        }

        _highlight = new StudioHighlight(row);
        root.PopupRoot.AddChild(_highlight);
    }

    #endregion
}