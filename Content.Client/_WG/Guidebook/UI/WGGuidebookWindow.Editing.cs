using System.Linq;
using Content.Client._WG.Guidebook.Editing;
using Content.Shared._WG.Guidebook.Editing;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    private IConfigurationManager _editingCfg => _cfg;

    /// <summary>The in-game page on writing guide pages, opened from the editor.</summary>
    private static readonly ProtoId<GuideEntryPrototype> WritingGuideId = "WGGuideWriting";

    private readonly BoxContainer _editingMeta = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        Margin = new Thickness(0, 8, 0, 4),
    };

    private WGGuideEditClientSystem _editing = default!;
    private WGGuideEditorWindow? _editingEditor;
    private WGGuideReviewWindow? _editingReview;

    /// <summary>The toolbar's Edit button: suggests an edit to the open page.</summary>
    public Button EditButton { get; private set; } = default!;

    /// <summary>The toolbar's Review edits button, shown to holders of the guidebook flag.</summary>
    public Button ReviewButton { get; private set; } = default!;

    partial void InitEditing()
    {
        _editing = _entMan.System<WGGuideEditClientSystem>();
        FooterMeta.AddChild(_editingMeta);

        EditButton = new Button { Text = Loc.GetString("wg-guidebook-edit-button"), Visible = false };
        EditButton.OnPressed += _ => OpenEditor();
        ReviewButton = new Button { Visible = false };
        ReviewButton.OnPressed += _ => OpenReview();
        ToolbarExtras.AddChild(EditButton);
        ToolbarExtras.AddChild(ReviewButton);

        PageShown += OnEditingPageShown;
        HomeShown += OnEditingHomeShown;
        WindowOpened += OnEditingWindowOpened;
        WindowDisposed += OnEditingDisposed;
        _editing.StatusChanged += UpdateEditingButtons;
        _editing.ReviewCountChanged += UpdateEditingButtons;
        _editing.ContributorsChanged += OnEditingContributors;
        _editingCfg.OnValueChanged(WGGuideEditCVars.Enabled, OnEditingEnabledChanged);

        UpdateEditingButtons();
    }

    /// <summary>Opens the editor on the open page, or brings it to the front.</summary>
    public void OpenEditor()
    {
        if (CurrentEntry is not { } entry || CurrentPage is not { } page || !CanEdit(entry))
            return;

        if (_editingEditor is { } open)
        {
            if (open.Page == entry.Id)
            {
                open.MoveToFront();
                return;
            }

            open.Close();
        }

        // A writer edits the page as stored (Markdown for a .md page), not the markup it becomes.
        var shownEntry = entry;
        var shownPage = page;
        _editingEditor = new WGGuideEditorWindow(entry, page.Stored,
            markup => FilterForPreview(shownEntry, shownPage, markup),
            EditingTitles,
            EditingLoreTitles,
            () => Navigate(WritingGuideId));
        _editingEditor.OnClose += () => _editingEditor = null;
        _editingEditor.OpenCentered();
    }

    /// <summary>Opens the review window, or brings it to the front.</summary>
    public void OpenReview()
    {
        if (!_editing.IsReviewer)
            return;

        if (_editingReview != null)
        {
            _editingReview.MoveToFront();
            _editing.RequestReviewList();
            return;
        }

        _editingReview = new WGGuideReviewWindow((entry, markup) => FilterForPreview(entry, _pages.Get(entry), markup));
        _editingReview.OnClose += () => _editingReview = null;
        _editingReview.OpenCentered();
    }

    /// <summary>Runs the book's text filters over markup that isn't a page yet, as the book would before drawing it.</summary>
    private string FilterForPreview(GuideEntry entry, WGGuidePage page, string text)
    {
        foreach (var filter in TextFilters)
        {
            text = filter(entry, page, text);
        }

        return text;
    }

    /// <summary>The lore entries a lore link may point at.</summary>
    private IEnumerable<(string Id, string Title)> EditingLoreTitles()
    {
        return _proto.EnumeratePrototypes<GuideEntryPrototype>()
            .Where(entry => IsLoreEntry(entry.ID))
            .Select(entry => (entry.ID, Loc.GetString(entry.Name)))
            .ToList();
    }

    /// <summary>The pages a link may point at: every indexed page but lore.</summary>
    private IEnumerable<(string Id, string Title)> EditingTitles()
    {
        return SearchIndex.Docs
            .Where(doc => !IsLoreEntry(doc.Id))
            .Select(doc => (doc.Id.Id, doc.Title))
            .ToList();
    }

    private bool CanEdit(GuideEntry entry)
    {
        return _editingCfg.GetCVar(WGGuideEditCVars.Enabled) && !IsLoreEntry(entry.Id) && !_editing.IsLocked(entry.Id);
    }

    private void UpdateEditingButtons()
    {
        if (IsShutDown)
            return;

        var entry = CurrentEntry;
        var status = _editing.Status;
        EditButton.Visible = entry != null && CanEdit(entry) && status is not { Block: WGGuideEditBlock.Disabled };

        string? why = null;
        if (status != null)
        {
            why = status.Block switch
            {
                WGGuideEditBlock.Playtime => Loc.GetString("wg-guidebook-edit-button-playtime", ("minutes", status.MinutesLeft)),
                WGGuideEditBlock.DailyLimit => Loc.GetString("wg-guidebook-edit-button-daily"),
                WGGuideEditBlock.Loading => Loc.GetString("wg-guidebook-edit-button-loading"),
                _ => null,
            };
        }

        EditButton.Disabled = why != null;
        EditButton.ToolTip = why ?? (status is { Remaining: >= 0 } known
            ? Loc.GetString("wg-guidebook-edit-button-tooltip-left", ("count", known.Remaining))
            : Loc.GetString("wg-guidebook-edit-button-tooltip"));

        ReviewButton.Visible = _editing.IsReviewer;
        ReviewButton.Text = Loc.GetString("wg-guidebook-review-button", ("count", _editing.ReviewPending));
        ReviewButton.ToolTip = Loc.GetString("wg-guidebook-review-button-tooltip");
    }

    private void OnEditingPageShown(GuideEntry entry, WGGuidePage page, string? anchor)
    {
        UpdateEditingButtons();
        FillEditingMeta(entry, page);
    }

    private void OnEditingHomeShown()
    {
        UpdateEditingButtons();
        _editingMeta.RemoveAllChildren();
    }

    private void OnEditingWindowOpened()
    {
        _editing.RequestStatus();
        UpdateEditingButtons();
    }

    private void OnEditingContributors(string page)
    {
        if (IsShutDown || CurrentEntry is not { } entry || entry.Id != page || CurrentPage is not { } shown)
            return;

        FillEditingMeta(entry, shown);
    }

    /// <summary>The footer's last lines: who contributed to the page, and whether it was edited since the last update.</summary>
    private void FillEditingMeta(GuideEntry entry, WGGuidePage page)
    {
        _editingMeta.RemoveAllChildren();

        if (page.Uploaded)
        {
            _editingMeta.AddChild(new Label
            {
                Text = Loc.GetString("wg-guidebook-edit-footer-edited"),
                FontColorOverride = Color.DarkGray,
            });
        }

        if (IsLoreEntry(entry.Id) || _editing.Contributors(entry.Id) is not { Names.Count: > 0 } contributors)
            return;

        var names = string.Join(", ", contributors.Names);
        _editingMeta.AddChild(new Label
        {
            Text = contributors.Others > 0
                ? Loc.GetString("wg-guidebook-edit-footer-contributors-more", ("names", names), ("count", contributors.Others))
                : Loc.GetString("wg-guidebook-edit-footer-contributors", ("names", names)),
            FontColorOverride = Color.DarkGray,
        });
    }

    private void OnEditingEnabledChanged(bool enabled)
    {
        if (IsShutDown)
            return;

        UpdateEditingButtons();
        if (!enabled)
            _editingEditor?.Close();
    }

    private void OnEditingDisposed()
    {
        _editing.StatusChanged -= UpdateEditingButtons;
        _editing.ReviewCountChanged -= UpdateEditingButtons;
        _editing.ContributorsChanged -= OnEditingContributors;
        _editingCfg.UnsubValueChanged(WGGuideEditCVars.Enabled, OnEditingEnabledChanged);
        _editingEditor?.Close();
        _editingReview?.Close();
    }
}
