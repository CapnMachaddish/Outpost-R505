using System.Linq;
using System.Numerics;
using Content.Shared._WG.Contracts;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Contracts;

/// <summary>Wording shared by the board and the PDA app.</summary>
public static class WGContractStyle
{
    public static string Category(WGContractCategory category) =>
        Loc.GetString($"wg-contract-category-{category.ToString().ToLowerInvariant()}");

    /// <summary>"First steps, chapter 2 of 6", or null outside a story.</summary>
    public static string? StoryLine(WGContractView contract)
    {
        return contract.Story is { } story
            ? Loc.GetString("wg-contract-story-line", ("story", story), ("chapter", contract.Chapter), ("count", contract.Chapters))
            : null;
    }

    public static string Money(int amount) => Loc.GetString("wg-contract-thalers", ("amount", amount));

    /// <summary>A span as m:ss, or h:mm:ss over an hour.</summary>
    public static string Clock(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
            span = TimeSpan.Zero;

        return span.TotalHours >= 1 ? span.ToString(@"h\:mm\:ss") : span.ToString(@"m\:ss");
    }
}

/// <summary>Standing with each contractor, as cards: rank, perks, progress, run, favours and recent changes.</summary>
public sealed class WGContractStandingList : BoxContainer
{
    private readonly int _columns;

    /// <summary>The cards in <paramref name="columns"/> columns: two on the board, one in the PDA.</summary>
    public WGContractStandingList(int columns = 2, float margin = 20f)
    {
        _columns = columns;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(margin);
    }

    public void Update(List<WGContractStandingView> standing)
    {
        RemoveAllChildren();
        AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-standing-help"), WGContractTheme.Soft, 13, margin: new Thickness(0, 0, 0, 16)));
        var grid = new WGContractColumns { Columns = _columns, Gap = 12, HorizontalExpand = true };
        foreach (var entry in standing)
        {
            grid.AddChild(Card(entry));
        }

        AddChild(grid);
    }

    private static Control Card(WGContractStandingView entry)
    {
        var card = new WGContractCard(Color.FromHex("#14161c"), Color.FromHex("#0e1014"), WGContractTheme.Line);
        var body = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(14, 12) };
        var top = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        top.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Glow, entry.Color)
        {
            MinSize = new Vector2(8, 8), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VAlignment.Center,
        });
        var name = WGContractTheme.Text(entry.Contractor, entry.Present ? WGContractTheme.Light : WGContractTheme.Faint, WGContractTheme.Sans(13, true), clip: true);
        name.HorizontalExpand = true;
        name.VerticalAlignment = VAlignment.Center;
        top.AddChild(name);
        body.AddChild(top);
        // Under the name, so a long rank never cuts the name short in the board's two columns.
        body.AddChild(new WGContractLetters(entry.Rank.ToUpperInvariant(), WGContractTheme.Display(11), entry.Points < 0 ? WGContractTheme.Bad : WGContractTheme.White, 0.16f)
        {
            Margin = new Thickness(16, 6, 0, 0),
        });
        body.AddChild(WGContractTheme.Wrapped(entry.Present ? entry.Description : Loc.GetString("wg-contract-standing-absent", ("description", entry.Description)),
            WGContractTheme.Soft, 12, margin: new Thickness(0, 8, 0, 8)));
        if (entry.Perks.Count > 0)
        {
            body.AddChild(WGContractTheme.Wrapped(string.Join("  ·  ", entry.Perks).ToUpperInvariant(), WGContractTheme.Teal, 10, "Monospace",
                new Thickness(0, 0, 0, 10)));
        }

        if (entry.Warning is { } warning)
            body.AddChild(WGContractTheme.Wrapped(warning.ToUpperInvariant(), WGContractTheme.Bad, 10, "Monospace", new Thickness(0, 0, 0, 10)));

        var share = entry.NextRankAt is { } next && next > entry.RankFrom ? (float) (entry.Points - entry.RankFrom) / (next - entry.RankFrom) : 1f;
        body.AddChild(new WGContractProgress(share, entry.Color, entry.Color, 4));
        body.AddChild(new Label
        {
            Text = (entry.NextRankAt is { } nextAt
                ? Loc.GetString("wg-contract-standing-progress", ("points", WGContractTheme.Number(entry.Points)), ("next", WGContractTheme.Number(nextAt)))
                : Loc.GetString("wg-contract-standing-max", ("points", WGContractTheme.Number(entry.Points)))).ToUpperInvariant(),
            FontOverride = WGContractTheme.Mono(10), FontColorOverride = WGContractTheme.Muted, Margin = new Thickness(0, 6, 0, 0),
        });
        if (entry.Next is { } unlocks)
            body.AddChild(WGContractTheme.Wrapped(unlocks, WGContractTheme.Faint, 12, margin: new Thickness(0, 4, 0, 0)));

        if (entry.Streak is { } streak)
            body.AddChild(WGContractTheme.Wrapped(streak.ToUpperInvariant(), WGContractTheme.Amber, 10, "Monospace", new Thickness(0, 10, 0, 0)));

        if (entry.Favours > 0)
            body.AddChild(WGContractFavourList.Pips(entry, new Thickness(0, 12, 0, 0)));

        if (entry.Ledger.Count > 0)
        {
            var recent = WGContractTheme.Heading(Loc.GetString("wg-contract-standing-recent"), WGContractTheme.Muted, 10, 0.16f);
            recent.Margin = new Thickness(0, 12, 0, 2);
            body.AddChild(recent);
            foreach (var change in entry.Ledger)
            {
                body.AddChild(Change(change));
            }
        }

        card.AddChild(body);
        return card;
    }

    /// <summary>One change on a card: the points, green or red, and why.</summary>
    private static Control Change(WGContractStandingChange change)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var points = (change.Points > 0 ? "+" : change.Points < 0 ? "−" : string.Empty) + WGContractTheme.Number(Math.Abs(change.Points));
        row.AddChild(new Label
        {
            Text = points, FontOverride = WGContractTheme.Mono(11, true), MinWidth = 56, VerticalAlignment = VAlignment.Top,
            FontColorOverride = change.Points > 0 ? WGContractTheme.Teal : change.Points < 0 ? WGContractTheme.Bad : WGContractTheme.Muted,
        });
        var reason = WGContractTheme.Text(change.Reason, WGContractTheme.Soft, WGContractTheme.Sans(12), clip: true);
        reason.HorizontalExpand = true;
        row.AddChild(reason);
        return row;
    }
}

/// <summary>
/// The Favours tab: each contractor's call-ins, their costs and locks, and the word picker. Calling in takes a second press.
/// Cards fold to their header; contractors with something usable come first, and the rest start folded.
/// </summary>
public sealed class WGContractFavourList : BoxContainer
{
    private readonly int _columns;

    /// <summary>Cards folded or opened by hand, by contractor id; kept for the session, across the board and the PDA.</summary>
    private static readonly Dictionary<string, bool> Folded = new();

    /// <summary>Whether locked call-ins are hidden; kept for the session.</summary>
    private static bool _usableOnly;

    /// <summary>Who each card's picker names for a word, kept while the cards are rebuilt with each state.</summary>
    private readonly Dictionary<string, string> _picked = new();

    /// <summary>Contractor names by id, for the word picker.</summary>
    private readonly Dictionary<string, string> _names = new();

    /// <summary>The call-in pressed once, waiting for the second press.</summary>
    private string? _armed;

    private WGContractBoardState? _state;

    /// <summary>What the cards were last built from.</summary>
    private string? _shown;

    /// <summary>A call-in asked for, by its prototype id.</summary>
    public event Action<string>? OnCallIn;

    /// <summary>A favour spent for a word from one contractor, by id, with another.</summary>
    public event Action<string, string>? OnWord;

    /// <summary>The cards in <paramref name="columns"/> columns: two on the board, one in the PDA.</summary>
    public WGContractFavourList(int columns = 2, float margin = 20f)
    {
        _columns = columns;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(margin);
    }

    public void Update(WGContractBoardState state)
    {
        _state = state;
        // Rebuilt only when the cards would change: every state push would otherwise close a word's picker under the mouse.
        var signature = string.Join("|", state.Standing.Select(s =>
                            $"{s.Id}:{s.Contractor}:{s.Rank}:{s.Points}:{s.Favours}:{s.MaxFavours}:{s.Present}:{s.Color}:{string.Join(",", s.Words)}"))
                        + "#" + string.Join("|", state.CallIns.Select(c =>
                            $"{c.Id}:{c.Contractor}:{c.Name}:{c.Description}:{c.Favours}:{c.Standing}:{c.Locked}:{c.Used}:{c.PerShift}:{c.Rank}:{c.Thalers}"))
                        + $"#{_armed}#{_usableOnly}#" + string.Join(",", Folded.Select(f => $"{f.Key}={f.Value}"));
        if (signature == _shown)
            return;

        _shown = signature;
        RemoveAllChildren();
        _names.Clear();
        foreach (var entry in state.Standing)
        {
            _names[entry.Id] = entry.Contractor;
        }

        AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-favours-help"), WGContractTheme.Soft, 13, margin: new Thickness(0, 0, 0, 12)));
        // Usable first, in the contractors' own order otherwise.
        var cards = state.Standing.Where(s => state.CallIns.Any(c => c.Contractor == s.Id) || s.Favours > 0 && s.Words.Count > 0)
            .OrderByDescending(s => Usable(s, state))
            .ToList();
        if (cards.Count == 0)
        {
            AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-favours-empty"), WGContractTheme.Faint, 13));
            return;
        }

        var controls = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8, Margin = new Thickness(0, 0, 0, 12) };
        var usable = new WGContractSwitchRow(Loc.GetString("wg-contract-favours-usable-only")) { On = _usableOnly, HorizontalExpand = true };
        usable.OnPressed += _ =>
        {
            _usableOnly = !_usableOnly;
            Rebuild();
        };
        controls.AddChild(usable);
        var allFolded = cards.All(entry => IsFolded(entry, state));
        var foldAll = new WGContractBigButton(false)
        {
            Title = Loc.GetString(allFolded ? "wg-contract-favours-open-all" : "wg-contract-favours-fold-all"),
            MinWidth = 120,
        };
        foldAll.OnPressed += _ =>
        {
            foreach (var entry in cards)
            {
                Folded[entry.Id] = !allFolded;
            }

            Rebuild();
        };
        controls.AddChild(foldAll);
        AddChild(controls);

        var grid = new WGContractColumns { Columns = _columns, Gap = 12, HorizontalExpand = true };
        foreach (var entry in cards)
        {
            grid.AddChild(Card(entry, state.CallIns.Where(c => c.Contractor == entry.Id).ToList(), IsFolded(entry, state)));
        }

        AddChild(grid);
    }

    /// <summary>Builds the cards again from the last state.</summary>
    private void Rebuild()
    {
        if (_state != null)
            Update(_state);
    }

    /// <summary>Whether a contractor offers anything that can be used now: an unlocked call-in, or a word to put in.</summary>
    private static bool Usable(WGContractStandingView entry, WGContractBoardState state)
    {
        return state.CallIns.Any(c => c.Contractor == entry.Id && c.Locked == null) || entry.Favours > 0 && entry.Words.Count > 0;
    }

    /// <summary>Folded by hand, else folded only when nothing on it can be used now.</summary>
    private static bool IsFolded(WGContractStandingView entry, WGContractBoardState state)
    {
        return Folded.TryGetValue(entry.Id, out var folded) ? folded : !Usable(entry, state);
    }

    /// <summary>A contractor's favours owed, as filled and empty pips under a heading.</summary>
    public static Control Pips(WGContractStandingView entry, Thickness margin)
    {
        var top = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = margin };
        var heading = WGContractTheme.Heading(Loc.GetString("wg-contract-standing-favours"), WGContractTheme.Teal, 10, 0.16f);
        heading.VerticalAlignment = VAlignment.Center;
        heading.HorizontalExpand = true;
        top.AddChild(heading);
        var pips = new string('●', entry.Favours) + new string('○', Math.Max(0, entry.MaxFavours - entry.Favours));
        top.AddChild(WGContractTheme.Text(pips, WGContractTheme.Teal, WGContractTheme.Sans(12)));
        return top;
    }

    private Control Card(WGContractStandingView entry, List<WGContractCallInView> callIns, bool folded)
    {
        var card = new WGContractCard(Color.FromHex("#14161c"), Color.FromHex("#0e1014"), WGContractTheme.Line);
        var body = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(14, 12) };
        // The header folds and opens the card.
        var header = new ContainerButton();
        header.OnPressed += _ =>
        {
            Folded[entry.Id] = !folded;
            Rebuild();
        };
        var headerBox = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        header.AddChild(headerBox);
        var top = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        top.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Chevron, WGContractTheme.Muted)
        {
            Ticked = !folded, MinSize = new Vector2(12, 12), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VAlignment.Center,
        });
        top.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Glow, entry.Color)
        {
            MinSize = new Vector2(8, 8), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VAlignment.Center,
        });
        var name = WGContractTheme.Text(entry.Contractor, entry.Present ? WGContractTheme.Light : WGContractTheme.Faint, WGContractTheme.Sans(13, true), clip: true);
        name.HorizontalExpand = true;
        name.VerticalAlignment = VAlignment.Center;
        top.AddChild(name);
        var open = callIns.Count(c => c.Locked == null);
        if (callIns.Count > 0)
            top.AddChild(WGContractTheme.Text(Loc.GetString("wg-contract-favours-ready", ("open", open), ("count", callIns.Count)).ToUpperInvariant(),
            open > 0 ? WGContractTheme.Teal : WGContractTheme.Faint, WGContractTheme.Mono(10)));
        headerBox.AddChild(top);
        headerBox.AddChild(new Label
        {
            Text = Loc.GetString("wg-contract-favours-standing", ("rank", entry.Rank), ("points", WGContractTheme.Number(entry.Points))).ToUpperInvariant(),
            FontOverride = WGContractTheme.Mono(10), FontColorOverride = entry.Points < 0 ? WGContractTheme.Bad : WGContractTheme.Muted,
            Margin = new Thickness(16, 4, 0, 0),
        });
        body.AddChild(header);
        body.AddChild(Pips(entry, new Thickness(0, 10, 0, 4)));
        if (folded)
        {
            card.AddChild(body);
            return card;
        }

        var hidden = 0;
        foreach (var callIn in callIns)
        {
            if (_usableOnly && callIn.Locked != null)
            {
                hidden++;
                continue;
            }

            body.AddChild(Row(callIn));
        }

        if (hidden > 0)
            body.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-favours-hidden", ("count", hidden)), WGContractTheme.Faint, 11,
                margin: new Thickness(0, 10, 0, 0)));

        var targets = entry.Words.Where(_names.ContainsKey).ToList();
        if (entry.Favours > 0 && targets.Count > 0)
            body.AddChild(Word(entry, targets));

        card.AddChild(body);
        return card;
    }

    /// <summary>One call-in: its name and cost, what it does, then the button or why it is out of reach.</summary>
    private Control Row(WGContractCallInView callIn)
    {
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(0, 12, 0, 0) };
        column.AddChild(new WGContractDivider { Margin = new Thickness(0, 0, 0, 5) });
        column.AddChild(WGContractTheme.Wrapped(callIn.Name, WGContractTheme.White, 13, "DefaultBold"));
        var terms = new List<string>();
        if (callIn.Thalers > 0)
            terms.Add(Loc.GetString("wg-contract-callin-cost-thalers", ("pay", WGContractTheme.Number(callIn.Thalers))));
        if (callIn.Favours > 0)
            terms.Add(Loc.GetString("wg-contract-callin-cost-favours", ("count", callIn.Favours)));
        if (callIn.Standing > 0)
            terms.Add(Loc.GetString("wg-contract-callin-cost-standing", ("points", WGContractTheme.Number(callIn.Standing))));
        terms.Add(Loc.GetString("wg-contract-callin-per-shift", ("count", callIn.PerShift), ("used", callIn.Used)));
        if (callIn.Rank is { } rank)
            terms.Add(Loc.GetString("wg-contract-callin-needs", ("rank", rank)));
        column.AddChild(WGContractTheme.Wrapped(string.Join("  ·  ", terms).ToUpperInvariant(),
            callIn.Standing > 0 || callIn.Thalers > 0 ? WGContractTheme.Amber : WGContractTheme.Teal, 10, "Monospace", new Thickness(0, 4, 0, 4)));
        column.AddChild(WGContractTheme.Wrapped(callIn.Description, WGContractTheme.Soft, 12));

        if (callIn.Locked is { } locked)
        {
            column.AddChild(WGContractTheme.Wrapped(locked, WGContractTheme.Faint, 11, margin: new Thickness(0, 6, 0, 0)));
            return column;
        }

        var armed = _armed == callIn.Id;
        var button = new WGContractBigButton(false)
        {
            Title = Loc.GetString(armed ? "wg-contract-callin-button-confirm" : "wg-contract-callin-button"),
            Margin = new Thickness(0, 8, 0, 0),
        };
        button.OnPressed += _ =>
        {
            if (_armed != callIn.Id)
            {
                _armed = callIn.Id;
                Rebuild();
                return;
            }

            _armed = null;
            OnCallIn?.Invoke(callIn.Id);
        };
        column.AddChild(button);
        return column;
    }

    /// <summary>The word a contractor would put in with another, as a picker and a button.</summary>
    private Control Word(WGContractStandingView entry, List<string> targets)
    {
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(0, 12, 0, 0) };
        column.AddChild(new WGContractDivider { Margin = new Thickness(0, 0, 0, 5) });
        column.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-standing-word"), WGContractTheme.White, 13, "DefaultBold"));
        column.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-standing-word-tip"), WGContractTheme.Soft, 12, margin: new Thickness(0, 4, 0, 6)));
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        var picker = new OptionButton { HorizontalExpand = true };
        for (var i = 0; i < targets.Count; i++)
        {
            picker.AddItem(_names[targets[i]], i);
        }

        if (_picked.TryGetValue(entry.Id, out var kept) && targets.IndexOf(kept) is var index and >= 0)
            picker.SelectId(index);

        picker.OnItemSelected += args =>
        {
            picker.SelectId(args.Id);
            _picked[entry.Id] = targets[args.Id];
        };
        row.AddChild(picker);
        var word = new WGContractBigButton(false) { Title = Loc.GetString("wg-contract-standing-word-button"), MinWidth = 110 };
        word.OnPressed += _ => OnWord?.Invoke(entry.Id, targets[picker.SelectedId]);
        row.AddChild(word);
        column.AddChild(row);
        return column;
    }
}

/// <summary>The stories as a grid of cards with banner, chapters and reward.</summary>
public sealed class WGContractStoryList : BoxContainer
{
    private readonly int _columns;

    /// <summary>A card pressed, by its story's name: only one whose current chapter is posted or taken can be.</summary>
    public event Action<string>? OnOpen;

    /// <summary>The cards in <paramref name="columns"/> columns: three on the board, two in the PDA.</summary>
    public WGContractStoryList(int columns = 3, float margin = 20f)
    {
        _columns = columns;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(margin);
    }

    /// <summary>Shows the stories; those named in <paramref name="state"/>'s offers or the viewer's contracts open their chapter when pressed.</summary>
    public void Update(WGContractBoardState state)
    {
        var posted = state.Offers.Concat(state.Active.Where(c => c.Mine)).Select(c => c.Story).OfType<string>().ToHashSet();
        Update(state.Stories, posted);
    }

    public void Update(List<WGContractStoryView> stories, IReadOnlySet<string>? posted = null)
    {
        RemoveAllChildren();
        if (stories.Count == 0)
        {
            AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-stories-none"), WGContractTheme.Soft, 13));
            return;
        }

        AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-stories-help"), WGContractTheme.Soft, 13, margin: new Thickness(0, 0, 0, 16)));
        if (stories.Any(s => s.Sector))
            AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-stories-sector-help"), WGContractTheme.Amber, 13, margin: new Thickness(0, 0, 0, 16)));

        var grid = new WGContractColumns { Columns = _columns, Gap = 16, HorizontalExpand = true };
        foreach (var story in stories)
        {
            var finished = story.Done >= story.Chapters.Count;
            if (finished || posted == null || !posted.Contains(story.Name))
            {
                grid.AddChild(Card(story, false));
                continue;
            }

            var button = new ContainerButton { HorizontalExpand = true };
            button.AddChild(Card(story, true));
            var name = story.Name;
            button.OnPressed += _ => OnOpen?.Invoke(name);
            grid.AddChild(button);
        }

        AddChild(grid);
    }

    private static Control Card(WGContractStoryView story, bool opens)
    {
        var card = new PanelContainer
        {
            PanelOverride = WGContractTheme.Plate(WGContractTheme.Panel, opens ? WGContractTheme.LineStrong : WGContractTheme.Line), HorizontalExpand = true,
        };
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        column.AddChild(new WGContractStoryBanner(story.Name, story.Color, story.Art));
        var body = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(16, 14, 16, 16) };
        body.AddChild(WGContractTheme.Wrapped(story.Sector
            ? Loc.GetString("wg-contract-stories-sector-by", ("contractor", story.Contractor))
            : story.Contractor, story.Sector ? WGContractTheme.Amber : WGContractTheme.Muted, 12));
        body.AddChild(WGContractTheme.Wrapped(story.Description, WGContractTheme.Soft, 13, margin: new Thickness(0, 12, 0, 12)));
        var finished = story.Done >= story.Chapters.Count;
        body.AddChild(WGContractTheme.Heading(finished
            ? Loc.GetString("wg-contract-stories-finished")
            : Loc.GetString("wg-contract-card-chapter-of", ("chapter", story.Done + 1), ("count", story.Chapters.Count)), WGContractTheme.Amber, 11, 0.16f));
        if (story.Progress is { } progress && !finished)
            body.AddChild(WGContractTheme.Wrapped(progress, WGContractTheme.Soft, 12, margin: new Thickness(0, 4, 0, 0)));
        for (var i = 0; i < story.Chapters.Count; i++)
        {
            var chapter = story.Chapters[i];
            var done = i < story.Done;
            var current = i == story.Done;
            var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            row.AddChild(new WGContractKeyIcon(WGContractKeyIcon.Kind.Step, done ? story.Color : current ? WGContractTheme.Amber : Color.FromHex("#454d5c"))
            {
                MinSize = new Vector2(20, 20), Ticked = done, Number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VAlignment.Center,
            });
            var title = WGContractTheme.Wrapped(chapter.Title, done ? WGContractTheme.Faint : current ? WGContractTheme.White : WGContractTheme.Soft, 13,
                current ? "DefaultBold" : "Default");
            // The title keeps clear of DONE or NEXT on its right, so a long one wraps rather than running under it.
            var line = new Control { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
            title.Margin = new Thickness(0, 0, done || current ? 44 : 0, 0);
            line.AddChild(title);
            if (done || current)
            {
                var state = WGContractTheme.Text(Loc.GetString(done ? "wg-contract-card-done" : "wg-contract-card-next"), WGContractTheme.Amber,
                    WGContractTheme.Mono(10));
                state.HorizontalAlignment = HAlignment.Right;
                state.VerticalAlignment = VAlignment.Center;
                line.AddChild(state);
            }

            row.AddChild(line);

            body.AddChild(row);
            if (done && chapter.Debrief is { } debrief)
                body.AddChild(WGContractTheme.Wrapped(debrief, WGContractTheme.Faint, 11, margin: new Thickness(30, 2, 0, 0)));
        }

        if (opens)
        {
            body.AddChild(WGContractTheme.Wrapped(Loc.GetString("wg-contract-stories-open", ("chapter", story.Done + 1)), WGContractTheme.Amber, 12,
                "DefaultBold", new Thickness(30, 8, 0, 0)));
        }

        body.AddChild(new WGContractDivider { Margin = new Thickness(0, 8, 0, 6) });
        body.AddChild(WGContractTheme.Heading(Loc.GetString("wg-contract-card-at-the-end")));
        body.AddChild(WGContractTheme.Wrapped(story.Ending, WGContractTheme.Soft, 12));
        column.AddChild(body);
        card.AddChild(column);
        return card;
    }
}

/// <summary>A story card's banner: its world or Kyphrus over the starfield or the Coda's static, with the story's name.</summary>
public sealed class WGContractStoryBanner : Control
{
    private const string MapArt = "/Textures/_WG/Contracts/Map/";

    private readonly string _name;
    private readonly Color _color;
    private readonly WGContractStoryArt? _art;
    private readonly Texture? _sky;
    private readonly Texture? _picture;

    public WGContractStoryBanner(string name, Color color, WGContractStoryArt? art = null)
    {
        _name = name;
        _color = color;
        _art = art;
        MinHeight = 112;
        HorizontalExpand = true;
        RectClipContent = true;
        var cache = IoCManager.Resolve<IResourceCache>();
        var backdrop = art is { Coda: true } ? "coda_static.png" : "starfield.png";
        _sky = cache.TryGetResource<TextureResource>(MapArt + backdrop, out var sky) ? sky.Texture : null;
        if (art != null && cache.TryGetResource<TextureResource>(art.Texture, out var picture))
            _picture = picture.Texture;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var box = new UIBox2(Vector2.Zero, PixelSize);
        if (_art is { Coda: true })
        {
            // The static repeats at its own size over a dark red, as the chart's Coda does.
            handle.DrawRect(box, Color.FromHex("#120a10"));
            if (_sky != null)
                handle.DrawTextureRectRegion(_sky, box, new UIBox2(0, 0, box.Width / UIScale, box.Height / UIScale));
        }
        else if (_sky != null)
        {
            handle.DrawTextureRectRegion(_sky, box, WGContractTheme.SkyRegion(_sky, box.Size, new Vector2(200, 200)));
        }

        if (_art != null && _picture != null)
        {
            var size = new Vector2(_art.Width, _art.Width * _picture.Height / _picture.Width) * UIScale;
            var corner = ((Vector2) PixelSize - size) * _art.At;
            var light = Math.Clamp(_art.Brightness, 0f, 1f);
            handle.DrawTextureRect(_picture, new UIBox2(corner, corner + size), new Color(light, light, light));
        }

        WGContractTheme.Gradient(handle, new UIBox2(0, box.Height * 0.3f, box.Width, box.Height), WGContractTheme.Panel.WithAlpha(0f), WGContractTheme.Panel.WithAlpha(0.95f));
        WGContractTheme.Glow(handle, new UIBox2(0, 0, box.Width, 3f * UIScale), _color.WithAlpha(0.5f), 10f * UIScale);
        handle.DrawRect(new UIBox2(0, 0, box.Width, 3f * UIScale), _color);
        var font = WGContractTheme.Display(19);
        var at = new Vector2(16f * UIScale, box.Height - 12f * UIScale - font.GetLineHeight(UIScale));
        WGContractTheme.DrawSpaced(handle, font, at + new Vector2(0f, 2f) * UIScale, _name, Color.Black.WithAlpha(0.85f), UIScale, 0.06f, split: false);
        WGContractTheme.DrawSpaced(handle, font, at, _name, WGContractTheme.White, UIScale, 0.06f);
    }
}
