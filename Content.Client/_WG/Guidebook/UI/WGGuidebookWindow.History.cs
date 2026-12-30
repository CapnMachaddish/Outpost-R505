using System.Linq;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>How many pages the recent list keeps.</summary>
    public const int RecentLimit = 20;

    /// <summary>How many steps back the history keeps.</summary>
    public const int HistoryLimit = 100;

    private static readonly Color CrumbColor = Color.CornflowerBlue;
    private static readonly Color CrumbHoverColor = Color.LightSkyBlue;

    // A step with no page is the home page. The anchor is the one the page was opened at.
    private readonly List<(ProtoId<GuideEntryPrototype>? Page, string? Anchor)> _back = new();
    private readonly List<(ProtoId<GuideEntryPrototype>? Page, string? Anchor)> _forward = new();
    private readonly List<ProtoId<GuideEntryPrototype>> _recent = new();
    private bool _hasShown;

    /// <summary>Pages opened most recently, newest first, at most <see cref="RecentLimit"/>.</summary>
    public IReadOnlyList<ProtoId<GuideEntryPrototype>> Recent => _recent;

    /// <summary>Raised when <see cref="Recent"/> changes.</summary>
    public event Action? RecentChanged;

    /// <summary>Raised when the back or forward history changes.</summary>
    public event Action? HistoryChanged;

    public bool CanGoBack => _back.Count > 0;

    public bool CanGoForward => _forward.Count > 0;

    /// <summary>Goes back one step: a page or the home page.</summary>
    public void GoBack()
    {
        if (_back.Count == 0)
            return;

        var target = _back[_back.Count - 1];
        _back.RemoveAt(_back.Count - 1);
        _forward.Add((Current, CurrentAnchor));
        Go(target);
    }

    /// <summary>Goes forward one step after going back.</summary>
    public void GoForward()
    {
        if (_forward.Count == 0)
            return;

        var target = _forward[_forward.Count - 1];
        _forward.RemoveAt(_forward.Count - 1);
        _back.Add((Current, CurrentAnchor));
        Go(target);
    }

    /// <summary>Opens the home page as a step in history.</summary>
    public void GoHome()
    {
        if (Current != null)
            PushHistory();

        ShowHome();
    }

    /// <summary>Replaces the recent list, such as with one saved from an earlier session. Unknown IDs are dropped.</summary>
    public void SetRecent(IEnumerable<ProtoId<GuideEntryPrototype>> recent)
    {
        _recent.Clear();
        foreach (var id in recent)
        {
            if (_recent.Count >= RecentLimit)
                break;

            if (!_recent.Contains(id) && _proto.HasIndex(id))
                _recent.Add(id);
        }

        RecentChanged?.Invoke();
    }

    private void Go((ProtoId<GuideEntryPrototype>? Page, string? Anchor) target)
    {
        if (target.Page is { } id)
            Navigate(id, target.Anchor, addHistory: false);
        else
            ShowHome();

        HistoryChanged?.Invoke();
    }

    private void PushHistory()
    {
        if (!_hasShown)
            return;

        _back.Add((Current, CurrentAnchor));
        if (_back.Count > HistoryLimit)
            _back.RemoveAt(0);

        _forward.Clear();
        HistoryChanged?.Invoke();
    }

    private void AddRecent(ProtoId<GuideEntryPrototype> id)
    {
        if (_recent.Count > 0 && _recent[0] == id)
            return;

        _recent.Remove(id);
        _recent.Insert(0, id);
        if (_recent.Count > RecentLimit)
            _recent.RemoveAt(_recent.Count - 1);

        RecentChanged?.Invoke();
    }

    private void UpdateHistoryButtons()
    {
        BackButton.Disabled = _back.Count == 0;
        ForwardButton.Disabled = _forward.Count == 0;
    }

    /// <summary>Fills <c>BreadcrumbBar</c> with the path to the open page; every step but the last opens its page.</summary>
    private void UpdateBreadcrumbs()
    {
        BreadcrumbBar.RemoveAllChildren();

        if (Current is not { } current)
        {
            BreadcrumbBar.AddChild(new Label { Text = Loc.GetString("wg-guidebook-home"), FontColorOverride = Color.DarkGray });
            return;
        }

        var path = TreeBuilder.PathTo(current);
        for (var i = 0; i < path.Count; i++)
        {
            if (i > 0)
            {
                BreadcrumbBar.AddChild(new Label
                {
                    Text = Loc.GetString("wg-guidebook-breadcrumb-separator"),
                    FontColorOverride = Color.DarkGray,
                    Margin = new Thickness(4, 0),
                });
            }

            var id = path[i];
            var name = TryGetEntry(id, out var entry) ? Loc.GetString(entry.Name) : id.Id;
            BreadcrumbBar.AddChild(i == path.Count - 1 ? new Label { Text = name, ClipText = true } : Crumb(name, id));
        }
    }

    private Label Crumb(string name, ProtoId<GuideEntryPrototype> id)
    {
        var crumb = new Label
        {
            Text = name,
            FontColorOverride = CrumbColor,
            MouseFilter = MouseFilterMode.Stop,
            DefaultCursorShape = CursorShape.Hand,
        };
        crumb.OnMouseEntered += _ => crumb.FontColorOverride = CrumbHoverColor;
        crumb.OnMouseExited += _ => crumb.FontColorOverride = CrumbColor;
        crumb.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            Navigate(id);
        };
        return crumb;
    }
}
