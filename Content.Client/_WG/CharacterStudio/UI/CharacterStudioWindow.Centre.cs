using System.Linq;
using System.Numerics;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.BodyRig;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client._WG.CharacterStudio.UI;

// The middle, which is the same in every room: the canvas with what it shows over it, and under it the four dolls that pick
// the view and a word on what the cursor does.
public sealed partial class CharacterStudioWindow
{
    /// <summary>Two lines of the hint, under the canvas.</summary>
    private const float HintHeight = 42;

    private const int HintFontSize = 10;

    private static readonly Type[] HintTags = { typeof(FontTag) };

    private CustomMarkingCanvas _canvas = default!;
    private StudioCanvasHost _canvasHost = default!;
    private Label _canvasHeading = default!;

    /// <summary>The hint beside the dolls, and the one over them for a window with no room there.</summary>
    private readonly RichTextLabel[] _hints =
    {
        new() { HorizontalExpand = true, MouseFilter = MouseFilterMode.Pass },
        new() { HorizontalExpand = true, MouseFilter = MouseFilterMode.Pass },
    };

    private string _hint = string.Empty;

    private Control _hintBeside = default!;
    private Control _hintOver = default!;
    private StudioMenu _showMenu = default!;
    private CheckBox _showBody = default!;
    private CheckBox _showHair = default!;
    private CheckBox _dressed = default!;
    private CheckBox _isolate = default!;
    private CheckBox _showBones = default!;
    private CheckBox _fadeItems = default!;

    private Control BuildCentre()
    {
        var fit = TextButton("wg-studio-fit", _canvasHost.Fit);
        fit.ToolTip = Loc.GetString("wg-studio-fit-tooltip");
        var head = Row(_canvasHeading, Mark("zoom", fit), BuildShowMenu());
        head.MinHeight = 28;

        // Wrapping text asks for all the width it could use; this leaves it what there is.
        _hintBeside = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, Children = { _hints[0] } };
        _hintOver = new ScrollContainer { HScrollEnabled = false, MinHeight = HintHeight, Children = { _hints[1] } };
        _hintBeside.OnResized += FitHints;
        _hintOver.OnResized += FitHints;
        var strip = Row(BuildDolls(), _hintBeside);
        strip.SeparationOverride = 10;
        var card = Card(Column(head, Mark("pick", _canvasHost), _hintOver, strip));
        card.HorizontalExpand = true;
        return card;
    }

    protected override void Resized()
    {
        base.Resized();
        var beside = Size.X >= HintBeside;
        _hintBeside.Visible = beside;
        _hintOver.Visible = !beside;
        _layers.SetWidth = beside ? LeftWidthWide : LeftWidth;
    }

    /// <summary>What the canvas shows besides what is worked on.</summary>
    private Control BuildShowMenu()
    {
        _showMenu = new StudioMenu(Loc.GetString("wg-studio-show")) { ToolTip = Loc.GetString("wg-studio-show-tooltip") };
        _showBody = Show("show-body", "wg-character-studio-view-body-tooltip", true, _ => UpdateBody());
        _showHair = Show("show-hair", "wg-custom-marking-editor-show-hair-tooltip", true, _ => UpdateBody());
        _showUnderwear = Show("underwear", "wg-character-studio-underwear-tooltip", true, ShowUnderwear);
        _dressed = Show("show-clothes", "wg-character-studio-view-dressed-tooltip", false, on =>
        {
            if (_room == StudioRoom.Check)
                _clothesIn.Check = on;
            else
                _clothesIn.Others = on;

            FollowRoom();
            UpdateStack();
        });
        _showBones = Show("show-joints", "wg-character-studio-view-bones-tooltip", true, on =>
        {
            if (_room == StudioRoom.Build)
                _bonesIn.Build = on;
            else
                _bonesIn.Others = on;
        });
        _isolate = Show("show-only", "wg-character-studio-view-isolate-tooltip", false, _ => UpdateStack());
        _fadeItems = Show("show-fade", "wg-character-studio-view-fade-items-tooltip", false, _ => { });
        Show("show-grid", "wg-character-studio-view-grid-tooltip", true, on => _canvas.ShowGrid = on);
        return _showMenu;

        CheckBox Show(string id, string tooltip, bool pressed, Action<bool> toggled)
        {
            var box = ToolCheck(id, pressed, toggled, _showMenu);
            box.ToolTip = Loc.GetString(tooltip);
            _showMenu.Items.AddChild(box);
            return box;
        }
    }

    /// <summary>Offers to show only what there is.</summary>
    private void FillShow()
    {
        _showBones.Visible = _doc.Body != null;
        _isolate.Visible = PickedPart != null;
        _fadeItems.Visible = _mode == StudioMode.Anchors;
    }

    /// <summary>The character from its four sides, which also pick the view worked on.</summary>
    private Control BuildDolls()
    {
        var group = new ButtonGroup();
        var row = Row();
        // The smallest window has just the room for them.
        row.SeparationOverride = 0;
        for (var i = 0; i < BodyRigRules.Facings; i++)
        {
            var facing = i;
            _views[i] = new StudioDollView(_entMan, Directions[i]);
            var name = new Label
            {
                Text = Loc.GetString(FacingNames[i]),
                Align = Label.AlignMode.Center,
                StyleClasses = { StyleNano.StyleClassLabelSmall },
            };
            _facingButtons[i] = new ContainerButton
            {
                Name = $"View{Directions[i]}",
                StyleClasses = { ContainerButton.StyleClassButton, StyleWolfgate.StyleClassCreatorIconButton },
                ToggleMode = true,
                Group = group,
                Pressed = i == 0,
                ToolTip = Loc.GetString("wg-studio-view-tooltip"),
                Children =
                {
                    new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 0, Children = { _views[i], name } },
                },
            };
            _facingButtons[i].OnPressed += _ => SetFacing(facing);
            row.AddChild(_facingButtons[i]);
        }

        return Mark("views", row);
    }

    private void SetHint(string text)
    {
        if (text == _hint)
            return;

        _hint = text;
        FitHints();
    }

    /// <summary>Shows as many sentences of the hint as there is room for, the first ones first, and all of them when pointed at.</summary>
    private void FitHints()
    {
        foreach (var hint in _hints)
        {
            var room = hint.Parent!.Size;
            var sentences = _hint.Split(". ");
            for (var shown = sentences.Length; shown > 0; shown--)
            {
                var text = shown == sentences.Length ? _hint : $"{string.Join(". ", sentences.Take(shown).ToList())}.";
                // As small as the names of the dolls, so that the longest are read whole beside them.
                hint.SetMessage(FormattedMessage.FromMarkupPermissive($"[font size={HintFontSize}]{FormattedMessage.EscapeText(text)}[/font]"), HintTags);
                hint.ToolTip = shown == sentences.Length ? null : _hint;
                if (room.X <= 0)
                    break;

                hint.Measure(new Vector2(room.X, float.PositiveInfinity));
                if (hint.DesiredSize.Y <= room.Y)
                    break;
            }
        }
    }
}