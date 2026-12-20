using System.Linq;
using System.Numerics;
using System.Text;
using Content.Client._WG.Guidebook.Editing;
using Content.Client._WG.Guidebook.Links;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Guidebook.Editing;
using Content.Shared._WG.Guidebook.Markdown;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// Suggests an edit to one guide page: its text as stored (guide Markdown for a <c>.md</c> page) on the left with a
/// toolbar that inserts Markdown or tags, the page as the book draws it on the right, refreshed shortly after typing
/// stops, and under it what keeps the text from parsing and which page titles could be linked. Send asks the license
/// question once, then sends the whole page for review.
/// </summary>
public sealed partial class WGGuideEditorWindow : FancyWindow
{
    [Dependency] private DocumentParsingManager _parsing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>Seconds after the last keystroke before the preview is drawn again.</summary>
    public const float PreviewDelay = 0.3f;

    /// <summary>Seconds to wait for the server's answer to Send before allowing another try.</summary>
    public const float SendTimeout = 10f;

    private static readonly Color MutedColor = Color.DarkGray;

    private readonly GuideEntry _entry;
    private readonly string _original;
    private readonly bool _markdown;
    private readonly Func<string, string> _filter;
    private readonly Func<IEnumerable<(string Id, string Title)>> _titles;
    private readonly Func<IEnumerable<(string Id, string Title)>> _loreTitles;
    private readonly Action _openGuide;
    private readonly WGGuideEditClientSystem _edits;
    private readonly WGGuidebookPages _pages;

    private readonly TextEdit _text;
    private readonly BoxContainer _preview;
    private readonly BoxContainer _problems;
    private readonly BoxContainer _suggestions;
    private readonly Label _note;
    private readonly Label _size;
    private readonly LineEdit _summary;
    private readonly Button _send;

    private WGGuideEditorPicker? _picker;
    private WGGuideEditorDialog? _dialog;
    private float? _previewWait = 0;
    private float? _sendWait;
    private bool _parses;
    private string? _markupProblem;
    private bool _touched;
    private List<WGGuideLinkSuggestion> _offered = new();

    /// <summary>The entry being edited.</summary>
    public string Page => _entry.Id;

    /// <summary>The editor's text now, in the page's stored format.</summary>
    public string Text => Rope.Collapse(_text.TextRope);

    /// <summary>
    /// Opens on <paramref name="entry"/> with <paramref name="original"/>, the page text the book shows now as stored.
    /// <paramref name="filter"/> rewrites document markup before the preview parses it, as the book's text filters do;
    /// <paramref name="titles"/> and <paramref name="loreTitles"/> list the pages and lore entries links may point at;
    /// <paramref name="openGuide"/> opens the writing guide.
    /// </summary>
    public WGGuideEditorWindow(GuideEntry entry, string original, Func<string, string> filter,
        Func<IEnumerable<(string Id, string Title)>> titles, Func<IEnumerable<(string Id, string Title)>> loreTitles,
        Action openGuide)
    {
        IoCManager.InjectDependencies(this);
        _entry = entry;
        _original = WGGuideTextHash.Normalize(original);
        _markdown = WGGuideMarkdown.IsMarkdownPath(entry.Text);
        _filter = filter;
        _titles = titles;
        _loreTitles = loreTitles;
        _openGuide = openGuide;
        var entMan = IoCManager.Resolve<IEntityManager>();
        _edits = entMan.System<WGGuideEditClientSystem>();
        _pages = entMan.System<WGGuidebookPages>();

        Title = Loc.GetString("wg-guidebook-edit-title", ("page", Loc.GetString(entry.Name)));
        SetSize = new Vector2(1200, 760);
        MinSize = new Vector2(720, 420);
        Resizable = true;

        _text = new TextEdit { HorizontalExpand = true, VerticalExpand = true, MinHeight = 200 };
        _text.TextRope = new Rope.Leaf(_original);
        _text.OnTextChanged += _ => OnEdited();

        _preview = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true, Margin = new Thickness(5) };
        _problems = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        _suggestions = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        _note = new Label { Visible = false, FontColorOverride = MutedColor, ClipText = true };
        _size = new Label { VerticalAlignment = VAlignment.Center, StyleClasses = { StyleNano.StyleClassLabelSubText } };
        _summary = new LineEdit
        {
            HorizontalExpand = true,
            PlaceHolder = Loc.GetString("wg-guidebook-edit-summary-placeholder"),
        };
        _summary.OnTextChanged += _ => UpdateSend();
        _send = new Button { Text = Loc.GetString("wg-guidebook-edit-send"), MinWidth = 90 };
        _send.OnPressed += _ => Send();

        var editorSide = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children =
            {
                Toolbar(),
                new PanelContainer
                {
                    HorizontalExpand = true,
                    VerticalExpand = true,
                    StyleClasses = { StyleNano.StyleClassChatSubPanel },
                    Children = { _text },
                },
            },
        };

        var previewSide = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children =
            {
                new Label { Text = Loc.GetString("wg-guidebook-edit-preview"), StyleClasses = { StyleNano.StyleClassLabelSubText } },
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    HorizontalExpand = true,
                    VerticalExpand = true,
                    Children = { _preview },
                },
            },
        };

        var split = new SplitContainer
        {
            Orientation = SplitContainer.SplitOrientation.Horizontal,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { editorSide, previewSide },
        };

        var bottom = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            Margin = new Thickness(0, 4, 0, 0),
            Children = { _summary, _size, _send },
        };

        ContentsContainer.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(4),
            Children =
            {
                split,
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    HorizontalExpand = true,
                    MinHeight = 60,
                    MaxHeight = 140,
                    Children =
                    {
                        new BoxContainer
                        {
                            Orientation = BoxContainer.LayoutOrientation.Vertical,
                            HorizontalExpand = true,
                            Children = { _problems, _suggestions },
                        },
                    },
                },
                _note,
                bottom,
            },
        });

        _edits.DraftReceived += OnDraft;
        _edits.SubmitResult += OnSubmitResult;
        OnClose += OnEditorClosed;

        _edits.RequestDraft(entry.Id);
        UpdateSend();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_previewWait is { } wait)
        {
            wait -= args.DeltaSeconds;
            if (wait <= 0)
            {
                _previewWait = null;
                RefreshPreview();
            }
            else
            {
                _previewWait = wait;
            }
        }

        if (_sendWait is { } sending)
        {
            sending -= args.DeltaSeconds;
            if (sending > 0)
            {
                _sendWait = sending;
                return;
            }

            _sendWait = null;
            ShowNote(Loc.GetString("wg-guidebook-edit-no-answer"));
            UpdateSend();
        }
    }

    /// <summary>
    /// Two rows of tools: text (emphasis, code, colour, headings, lists, links, keys) and blocks (callouts, pictures,
    /// item cards and layout tags). Emphasis, code, links, pictures and callouts are written as guide Markdown on a
    /// Markdown page; the rest have no Markdown form and are written as tags.
    /// </summary>
    private BoxContainer Toolbar()
    {
        var textRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true, SeparationOverride = 2 };
        var blockRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true, SeparationOverride = 2 };
        void Add(BoxContainer row, string key, Action pressed)
        {
            var button = new Button
            {
                Text = Loc.GetString($"wg-guidebook-edit-tool-{key}"),
                ToolTip = Loc.GetString($"wg-guidebook-edit-tool-{key}-tooltip"),
            };
            button.OnPressed += _ => pressed();
            row.AddChild(button);
        }

        if (_markdown)
        {
            Add(textRow, "bold", () => WrapSelection("**", "**", "wg-guidebook-edit-placeholder-text"));
            Add(textRow, "italic", () => WrapSelection("*", "*", "wg-guidebook-edit-placeholder-text"));
            Add(textRow, "code", () => WrapSelection("`", "`", "wg-guidebook-edit-placeholder-text"));
        }
        else
        {
            Add(textRow, "bold", () => WrapSelection("[bold]", "[/bold]", "wg-guidebook-edit-placeholder-text"));
            Add(textRow, "italic", () => WrapSelection("[italic]", "[/italic]", "wg-guidebook-edit-placeholder-text"));
            Add(textRow, "code", () => WrapSelection("[mono]", "[/mono]", "wg-guidebook-edit-placeholder-text"));
        }

        Add(textRow, "color", () => WrapSelection("[color=#5FBF73]", "[/color]", "wg-guidebook-edit-placeholder-text"));
        Add(textRow, "heading", () => Apply(WGGuideEditorMarkup.PrefixLine(Text, _text.CursorPosition.Index, "## ")));
        Add(textRow, "list", () => Apply(WGGuideEditorMarkup.PrefixLine(Text, _text.CursorPosition.Index, "- ")));
        Add(textRow, "link", () => OpenLinkPicker(false));
        Add(textRow, "lore", () => OpenLinkPicker(true));
        Add(textRow, "key", () => WrapSelection("[keybind=\"", "\"/]", "wg-guidebook-edit-placeholder-key"));
        Add(textRow, "guide", _openGuide);

        if (_markdown)
        {
            Add(blockRow, "tip", () => CalloutSelection("TIP"));
            Add(blockRow, "warning", () => CalloutSelection("WARNING"));
            Add(blockRow, "note", () => CalloutSelection("NOTE"));
        }
        else
        {
            Add(blockRow, "tip", () => BlockSelection("<Callout Kind=\"tip\">", "</Callout>"));
            Add(blockRow, "warning", () => BlockSelection("<Callout Kind=\"warning\">", "</Callout>"));
            Add(blockRow, "note", () => BlockSelection("<Callout Kind=\"note\">", "</Callout>"));
        }

        Add(blockRow, "picture", () => Apply(WGGuideEditorMarkup.Insert(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index,
            WGGuideEditorMarkup.Picture(Loc.GetString("wg-guidebook-edit-placeholder-caption"), "/Textures/", _markdown))));
        Add(blockRow, "item", OpenItemPicker);
        Add(blockRow, "box", () => BlockSelection("<Box>", "</Box>"));
        Add(blockRow, "collapsible", () => BlockSelection(
            string.Concat("<Collapsible Title=\"", Loc.GetString("wg-guidebook-edit-placeholder-title"), "\">"), "</Collapsible>"));
        Add(blockRow, "steps", () => Apply(WGGuideEditorMarkup.Cells(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index,
            "<Steps>", "</Steps>", Loc.GetString("wg-guidebook-edit-placeholder-step"))));
        Add(blockRow, "table", () => Apply(WGGuideEditorMarkup.Cells(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index,
            "<Table Columns=\"2\">", "</Table>", Loc.GetString("wg-guidebook-edit-placeholder-text"), 4)));

        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 2,
            Children = { textRow, blockRow },
        };
    }

    private void CalloutSelection(string kind)
    {
        Apply(WGGuideEditorMarkup.Callout(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, kind,
            Loc.GetString("wg-guidebook-edit-placeholder-text")));
    }

    private void WrapSelection(string open, string close, string placeholder)
    {
        Apply(WGGuideEditorMarkup.Wrap(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, open, close,
            Loc.GetString(placeholder)));
    }

    private void BlockSelection(string open, string close)
    {
        Apply(WGGuideEditorMarkup.Block(Text, _text.SelectionLower.Index, _text.SelectionUpper.Index, open, close,
            Loc.GetString("wg-guidebook-edit-placeholder-text")));
    }

    /// <summary>Puts an edit's text in the editor and selects what it says.</summary>
    private void Apply(WGGuideMarkupEdit edit)
    {
        _text.TextRope = new Rope.Leaf(edit.Text);
        try
        {
            _text.CursorPosition = new TextEdit.CursorPos(edit.SelectionEnd, TextEdit.LineBreakBias.Top);
            _text.SelectionStart = new TextEdit.CursorPos(edit.SelectionStart, TextEdit.LineBreakBias.Top);
        }
        catch (ArgumentException)
        {
            // Inside a surrogate pair: leave the cursor at the end.
            _text.CursorPosition = new TextEdit.CursorPos(_text.TextLength, TextEdit.LineBreakBias.Top);
        }

        _text.GrabKeyboardFocus();
        OnEdited();
    }

    /// <summary>Picks a guide page, or with <paramref name="lore"/> a lore entry, and links the selection or its title to it.</summary>
    private void OpenLinkPicker(bool lore)
    {
        var start = _text.SelectionLower.Index;
        var end = _text.SelectionUpper.Index;
        var selected = end > start ? Text.Substring(start, end - start) : null;
        var titles = lore ? _loreTitles : _titles;

        OpenPicker(Loc.GetString(lore ? "wg-guidebook-edit-picker-lore" : "wg-guidebook-edit-picker-link"),
            Loc.GetString("wg-guidebook-edit-picker-link-placeholder"),
            query =>
            {
                var lower = query.ToLowerInvariant();
                return titles()
                    .Where(t => lower.Length == 0 || t.Title.ToLowerInvariant().Contains(lower))
                    .OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
                    .Select(t => (t.Id, t.Title));
            },
            (id, title) => Apply(WGGuideEditorMarkup.Insert(Text, start, end,
                WGGuideEditorMarkup.Link(selected ?? title, id, lore, _markdown))));
    }

    private void OpenItemPicker()
    {
        var start = _text.SelectionLower.Index;
        var end = _text.SelectionUpper.Index;

        OpenPicker(Loc.GetString("wg-guidebook-edit-picker-item"), Loc.GetString("wg-guidebook-edit-picker-item-placeholder"),
            query =>
            {
                if (query.Length < 2)
                    return Enumerable.Empty<(string, string)>();

                var lower = query.ToLowerInvariant();
                return _proto.EnumeratePrototypes<EntityPrototype>()
                    .Where(p => !p.Abstract && !p.HideSpawnMenu
                        && (p.ID.ToLowerInvariant().Contains(lower) || p.Name.ToLowerInvariant().Contains(lower)))
                    .OrderBy(p => p.ID.Length)
                    .Take(WGGuideEditorPicker.MaxResults)
                    .Select(p => (p.ID, string.Concat(p.Name, " (", p.ID, ")")));
            },
            (id, _) =>
            {
                var caption = _proto.TryIndex<EntityPrototype>(id, out var proto) ? proto.Name.Replace("\"", "'") : id;
                Apply(WGGuideEditorMarkup.Insert(Text, start, end,
                    string.Concat(new[] { "<Box>\n  <GuideEntityEmbed Entity=\"", id, "\" Caption=\"", caption, "\"/>\n</Box>" })));
            });
    }

    private void OpenPicker(string title, string placeholder, Func<string, IEnumerable<(string Value, string Label)>> search,
        Action<string, string> picked)
    {
        _picker?.Close();
        _picker = new WGGuideEditorPicker(title, placeholder, search);
        _picker.Picked += picked;
        _picker.OnClose += () => _picker = null;
        _picker.OpenCentered();
    }

    private void OnEdited()
    {
        _touched = true;
        _previewWait = PreviewDelay;
        UpdateSend();
    }

    /// <summary>
    /// Draws the preview again, disposing the last one so its item cards' entities go, and lists what is wrong. The text
    /// is turned into document markup first, then filtered and parsed as the book does.
    /// </summary>
    private void RefreshPreview()
    {
        WGGuidePageControls.DeleteEmbeddedEntities(_preview, IoCManager.Resolve<IEntityManager>());
        _preview.RemoveAllChildren();

        var text = Text;
        var markup = WGGuidePageSource.ToMarkup(text, _entry.Text);

        // The check the server runs on a suggestion, with the client's tag names as well.
        _markupProblem = WGGuideMarkupCheck.ErrorId(WGGuideMarkupCheck.Check(markup, _pages.IsTag));
        var drawn = _parsing.TryAddMarkup(_preview, _filter(markup));
        _parses = drawn && !HasError(_preview) && _markupProblem == null;

        _problems.RemoveAllChildren();
        if (_markupProblem != null)
            AddProblem(Loc.GetString(_markupProblem));
        else if (!_parses)
            AddProblem(Loc.GetString("wg-guidebook-edit-problem-parse"));

        var linked = new HashSet<string>();
        var missing = new List<string>();
        foreach (var link in WGGuidePageText.Links(markup))
        {
            var id = WGGuideLinkIndex.TargetId(link.Target);
            if (id.Length == 0)
                continue;

            linked.Add(id);
            if (!_proto.HasIndex<GuideEntryPrototype>(id) && !missing.Contains(id))
                missing.Add(id);
        }

        foreach (var id in missing)
        {
            AddProblem(Loc.GetString("wg-guidebook-edit-problem-link", ("target", id)));
        }

        _offered = WGGuideEditorMarkup.LinkSuggestions(text, _titles(), _entry.Id, linked);
        _suggestions.RemoveAllChildren();
        foreach (var suggestion in _offered)
        {
            var offer = suggestion;
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true, SeparationOverride = 6 };
            row.AddChild(new Label
            {
                Text = Loc.GetString("wg-guidebook-edit-suggest-link", ("words", text.Substring(offer.Start, offer.Length)), ("page", offer.Title)),
                HorizontalExpand = true,
                ClipText = true,
                VerticalAlignment = VAlignment.Center,
            });
            var accept = new Button { Text = Loc.GetString("wg-guidebook-edit-suggest-accept") };
            accept.OnPressed += _ => Accept(offer);
            row.AddChild(accept);
            _suggestions.AddChild(row);
        }

        UpdateSend();
    }

    private void Accept(WGGuideLinkSuggestion suggestion)
    {
        var text = Text;
        if (suggestion.Start + suggestion.Length > text.Length)
            return;

        var edited = WGGuideEditorMarkup.AcceptSuggestion(text, suggestion, _markdown);
        var end = suggestion.Start + (edited.Length - text.Length) + suggestion.Length;
        Apply(new WGGuideMarkupEdit(edited, end, end));
    }

    private void AddProblem(string message)
    {
        _problems.AddChild(new Label { Text = message, FontColorOverride = StyleNano.DangerousRedFore, ClipText = true });
    }

    private static bool HasError(Control control)
    {
        foreach (var child in control.Children)
        {
            if (child is GuidebookError || HasError(child))
                return true;
        }

        return false;
    }

    private void UpdateSend()
    {
        var text = Text;
        var bytes = Encoding.UTF8.GetByteCount(text);
        _size.Text = Loc.GetString("wg-guidebook-edit-size", ("kb", Math.Round(bytes / 1024.0, 1)), ("max", WGGuideEditRules.MaxTextBytes / 1024));
        _size.FontColorOverride = bytes > WGGuideEditRules.MaxTextBytes ? StyleNano.DangerousRedFore : null;

        var problem = WGGuideEditRules.Validate(text, _original, _summary.Text);
        _send.Disabled = _sendWait != null || _previewWait != null || !_parses || problem != null;
        _send.ToolTip = _sendWait != null
            ? Loc.GetString("wg-guidebook-edit-sending")
            : !_parses && _previewWait == null
                ? Loc.GetString(_markupProblem ?? "wg-guidebook-edit-problem-parse")
                : problem != null ? Loc.GetString(problem) : null;
    }

    private void Send()
    {
        if (_send.Disabled)
            return;

        if (!_edits.NeedsAgreement)
        {
            DoSend(false);
            return;
        }

        _dialog?.Close();
        _dialog = new WGGuideEditorDialog(
            Loc.GetString("wg-guidebook-edit-license-title"),
            Loc.GetString("wg-guidebook-edit-license-text"),
            Loc.GetString("wg-guidebook-edit-license-agree"),
            Loc.GetString("wg-guidebook-edit-license-cancel"));
        _dialog.Confirmed += () =>
        {
            _edits.AgreedThisSession = true;
            DoSend(true);
        };
        _dialog.OnClose += () => _dialog = null;
        _dialog.OpenCentered();
    }

    private void DoSend(bool agreed)
    {
        if (!IsOpen)
            return;

        _sendWait = SendTimeout;
        _note.Visible = false;
        _edits.Submit(_entry.Id, Text, _summary.Text.Trim(), agreed);
        UpdateSend();
    }

    private void OnSubmitResult(WGGuideEditResultEvent ev)
    {
        if (ev.Page != _entry.Id || _sendWait == null)
            return;

        _sendWait = null;
        if (ev.Error != null)
        {
            ShowNote(Loc.GetString(ev.Error));
            UpdateSend();
            return;
        }

        var sent = new WGGuideEditorDialog(
            Loc.GetString("wg-guidebook-edit-sent-title"),
            Loc.GetString("wg-guidebook-edit-sent-text", ("page", Loc.GetString(_entry.Name))),
            Loc.GetString("wg-guidebook-edit-sent-ok"));
        sent.OpenCentered();
        Close();
    }

    private void OnDraft(WGGuideEditDraftEvent ev)
    {
        if (ev.Page != _entry.Id || ev.RevisionId == 0 || _touched)
            return;

        _text.TextRope = new Rope.Leaf(WGGuideTextHash.Normalize(ev.Text));
        _text.CursorPosition = new TextEdit.CursorPos(0, TextEdit.LineBreakBias.Top);
        _summary.Text = ev.Summary;
        _previewWait = 0;
        ShowNote(Loc.GetString("wg-guidebook-edit-draft-loaded"));
        UpdateSend();
    }

    private void ShowNote(string message)
    {
        _note.Text = message;
        _note.Visible = true;
    }

    private void OnEditorClosed()
    {
        _edits.DraftReceived -= OnDraft;
        _edits.SubmitResult -= OnSubmitResult;
        _picker?.Close();
        _dialog?.Close();

        WGGuidePageControls.DeleteEmbeddedEntities(_preview, IoCManager.Resolve<IEntityManager>());
        _preview.RemoveAllChildren();
    }
}
