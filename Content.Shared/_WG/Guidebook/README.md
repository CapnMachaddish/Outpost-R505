# Guidebook

Wolfgate's guidebook window. It replaces the stock window for every way of opening the guidebook (keybind, top bar,
game menu, lobby, a new player's first lobby, help buttons, `GuideHelp` verbs, `[wgguide]` links in tickets, the
newbie welcome's rule button) and keeps the stock parser and page files. It adds back and forward history, a Home
page, clickable breadcrumbs, a recent-pages list and cached page data that search, the outline, backlinks and badges
read from. Lore pages still open in the Lore Book.

Players who want the old window set `wg.guidebook.classic` (client, saved) to true; it takes effect at the next lobby
or round. An uploaded file at `/Uploaded/guidebook/<EntryId>.md` (`.xml` while the entry's own page is still `.xml`)
replaces that entry's text for every client.

Pages are guide Markdown (`.md`), described in `Docs/_WG/Guidebook/page-format.md`. Where a page file is read,
`WGGuidePageSource` turns a `.md` page into the old document markup through `WGGuideMarkdown.ToDocument`, and the stock
parser takes it from there; the path's extension decides, never the content. `python Tools/_WG/Guidebook/pages_md.py`
converts old `.xml` pages (`--verify`, `--convert`, `--all`, `--check`) and writes the test vectors (`--vectors`).

Entry points: `WGGuidebookWindow` (`Content.Client/_WG/Guidebook/UI`), `WGGuidebookTree`, `WGGuidebookPages` (the page
data service), the controller partial `GuidebookUIController.Guidebook.cs`, `GuideEntry.Guidebook.cs` (`icon`,
`related` and `keywords` on guide entries), `WGGuidebookCVars`, and `WGGuideMarkdown` and `WGGuidePageSource`
(`Content.Shared/_WG/Guidebook/Markdown`).

## Design notes

### Extension contract

Add features as new files: controls, systems, and partials of `WGGuidebookWindow` named
`WGGuidebookWindow.<Feature>.cs` in `Content.Client/_WG/Guidebook/UI` (namespace `Content.Client._WG.Guidebook.UI`).
Don't edit `WGGuidebookWindow.xaml`, the window's constructor or the core files below; if a feature needs a new hook,
ask for it.

**Init partials.** The constructor ends by calling these, in this order, after the XAML is loaded and the core
handlers are wired but before any tree is built or page shown. Implement the one for your feature in your partial;
unimplemented ones compile away.

`InitSearch`, `InitOutline`, `InitLayout`, `InitHome`, `InitLinks`, `InitSettings`, `InitContextHelp`, `InitAccount`,
`InitSignals`, `InitEditing`

```csharp
public sealed partial class WGGuidebookWindow
{
    partial void InitSearch()
    {
        SearchBox.OnTextChanged += _ => ...;
    }
}
```

Code outside the window (a system, a UI controller) gets each new window from
`GuidebookUIController.WGWindowCreated` (`event Action<WGGuidebookWindow>`), raised once per lobby or round right after
the window is made, before it opens. `GuidebookUIController.WGWindow` is the current one, or null in classic mode.

**Named controls** (all public; empty unless noted):

| Name | Type | For |
|---|---|---|
| `Toolbar` | `BoxContainer` | the top row |
| `BackButton`, `ForwardButton`, `HomeButton` | `Button` | history and home; core drives them |
| `SearchBox` | `LineEdit` | guidebook search; inert until search wires it |
| `ToolbarExtras` | `BoxContainer` | right end of the toolbar, for buttons and toggles |
| `Split` | `SplitContainer` | sidebar against the rest |
| `Sidebar` | `BoxContainer` | the left pane; hidden when only one entry is listed |
| `SidebarTop`, `SidebarBottom` | `BoxContainer` | above and below the tree (favourites, filters, recent) |
| `Tree` | `FancyTree` | the contents tree; build it through `TreeBuilder`, never directly |
| `CentrePane` | `BoxContainer` | breadcrumbs, page filter, page and home |
| `BreadcrumbBar` | `BoxContainer` | core fills it on every page change |
| `PageScroll` | `ScrollContainer` | scrolls the page; anchors scroll this |
| `PageBody` | `BoxContainer` | the parsed page; core owns its children |
| `PageFooter` | `BoxContainer` | after the page, inside the scroll (rating, related pages, backlinks, edit link) |
| `HomeScroll` | `ScrollContainer` | shown instead of `PageScroll` on the home page |
| `HomeHost` | `BoxContainer` | the home page; holds `HomeDefault` |
| `HomeDefault` | `BoxContainer` | stock placeholder text; hide it when you fill `HomeHost` |
| `SearchHost` | `BoxContainer` | search results; `ShowSearch(true)` swaps it in for `CentrePane` |
| `OutlineHost` | `BoxContainer` | right pane, hidden by default; set `Visible` yourself |

The page filter for `filterEnabled` pages is core's own private `FilterBox`.

**Window members.**

- `void Navigate(ProtoId<GuideEntryPrototype> id, string? anchor = null, bool addHistory = true)`: the one way to open a
  page. Selects and expands its row (or clears the selection if it has none), draws it unless the same text is already
  drawn, resets the page filter, scrolls to the top, updates breadcrumbs, history and recent, then raises `PageShown`
  with the anchor. Lore pages go to the Lore Book. Any guide entry prototype opens, listed or not.
- `void HandleClick(string link)`: `ILinkClickHandler`. Takes `EntryId`, `EntryId#anchor` or `#anchor`.
- `void GoBack()`, `void GoForward()`, `void GoHome()`: history steps; `GoHome` records one.
- `void ShowHome()`: home page without a history step. `void ShowSearch(bool show)`: swap `SearchHost` in or out.
- `List<Func<GuideEntry, WGGuidePage, string, string>> TextFilters`: each rewrites a page's markup just before it is
  parsed (entry, page data, markup in, markup out), in the order added. Use it to mark glossary terms or search hits.
  The page's hash, plain text and headings still come from the unfiltered text.
- `void Redraw()`: parse and draw the open page again, such as after a text filter or display setting changed.
- `void UpdateGuides(entries, rootEntries, forceRoot, selected)`: what the controller calls on every open; rebuilds the
  tree only when the entry set, roots or forced root changed.
- `void RebuildTree()`: rebuild from the current entries (after a layout or visibility change).
- `bool TryGetEntry(ProtoId<GuideEntryPrototype> id, out GuideEntry? entry)`: listed entry or any prototype.
- State: `Current` (`ProtoId<GuideEntryPrototype>?`, null on home), `CurrentAnchor`, `CurrentEntry`, `CurrentPage`
  (`WGGuidePage?`), `Entries`, `Recent` (`IReadOnlyList<ProtoId<GuideEntryPrototype>>`, newest first, at most
  `RecentLimit` = 20), `CanGoBack`, `CanGoForward`, `TreeBuilder`.
- `void SetRecent(IEnumerable<ProtoId<GuideEntryPrototype>> recent)`: load a saved recent list; unknown IDs are dropped.

**Events** (plain C# events on the window):

| Event | Type | Raised |
|---|---|---|
| `PageShown` | `Action<GuideEntry, WGGuidePage, string?>` | after a page is drawn: entry, page data, anchor |
| `HomeShown` | `Action` | after the home page shows |
| `TreeRebuilt` | `Action` | after the tree is built again and the open page reselected |
| `WindowOpened` | `Action` | when the window opens from closed |
| `WindowClosed` | `Action` | when it closes |
| `WindowDisposed` | `Action` | once, when the window is disposed; drop outside subscriptions here |
| `RecentChanged` | `Action` | when `Recent` changes |
| `HistoryChanged` | `Action` | when the back or forward stacks change |

`PageShown` also fires again for the same page when it is navigated to with a new anchor, and after its text is
invalidated.

**Tree hooks.** `TreeBuilder` (`WGGuidebookTree`) builds the rows. Set its hooks in an `Init*` partial, or from
`WGWindowCreated`; call `RebuildTree()` if you change them after the first build.

- `AddShaper(Action<WGGuideTreeShape> shaper)` / `RemoveShaper`: edit the shape before rows are built. Shapers run in
  the order added. `WGGuideTreeShape` holds `Entries`, `Roots` and `Children` (ID lists in display order) and has
  `Move(id, parent, index = -1)` (parent null for a root; refuses unknown IDs and loops), `ChildList(id)`,
  `TryGetParent(id, out parent)` and `IsBelow(id, ancestor)`. The default shape is the stock one: upstream `children`,
  roots sorted by priority then localized name, a forced root holding the others.
- `IconFor` (`Func<GuideEntry, SpriteSpecifier?>?`): icon drawn before a row's name. Unset, rows have none.
- `Visibility` (`Func<GuideEntry, bool>?`): which entries get a row; a hidden entry hides its children. Null uses
  `StockVisible(entry)`, the stock rule that hides `ruleEntry` pages other than the core ruleset. Wrap it to extend it.
- `RowBuilt` (`event Action<TreeItem, GuideEntry>`): each row after its label and icon, for badges.
- Queries after a build: `Shape`, `Items` (ID to `TreeItem`), `TryGetItem`, `TryGetParent` (hidden entries included),
  `PathTo(id)` (root first, itself last).

**Page data.** `WGGuidebookPages` is a client `EntitySystem`: `IoCManager.Resolve<IEntityManager>().System<WGGuidebookPages>()`,
or `[Dependency]` in another system, or `client.System<WGGuidebookPages>()` in a test.

- `WGGuidePage Get(GuideEntry entry)`: the entry's page, read once and kept. An uploaded file at `UploadPath(entry)`
  (`/Uploaded/guidebook/<EntryId>.md`, or `.xml` for an `.xml` page) wins over `entry.Text`; a newly uploaded file is
  picked up on the next `Get`.
- `bool TryGet(ProtoId<GuideEntryPrototype> id, out WGGuidePage? page)`: the same by ID.
- `void Invalidate()` / `void Invalidate(ProtoId<GuideEntryPrototype> id)`: drop kept pages, such as after an upload
  changes a file (the engine raises no event for that). A guide entry prototype reload invalidates everything.
- `event Action<ProtoId<GuideEntryPrototype>?> Invalidated`: after a drop; null means all. The window redraws the open
  page on it.

`WGGuidePage` members, each worked out on first use:

| Member | Type | Holds |
|---|---|---|
| `Id` | `ProtoId<GuideEntryPrototype>` | the entry |
| `Text` | `string` | document markup: the stored text, transpiled first for a `.md` page |
| `Stored` | `string` | the text as stored in the file |
| `Source`, `Uploaded`, `Missing` | `ResPath`, `bool`, `bool` | where it came from; `Missing` means unreadable and empty |
| `Hash`, `HashHex` | `ulong`, `string` | FNV-1a 64 of `Stored`, stable across sessions; 16 hex digits |
| `PlainText` | `string` | words only: comments, XML and markup tags, heading and list marks stripped, link text kept |
| `Headings` | `IReadOnlyList<WGGuideHeading>` | `Level` (1 to 3), `Text`, `Slug` (unique on the page: `core-rules`, `core-rules-2`) |
| `Links` | `IReadOnlyList<WGGuideLink>` | every `textlink` and `lorelink`: `Target`, `Text`, `Lore` |
| `LinkTargets` | `IReadOnlyList<string>` | distinct link targets in page order |
| `EmbeddedEntities` | `IReadOnlyList<string>` | distinct `GuideEntityEmbed Entity` IDs |

`WGGuidePageText` has the same readers as static methods (`Headings`, `Links`, `Embeds`, `Plain`, `Slug`, `Hash`,
`StripComments`) for text that isn't a page yet, such as an edit preview.

### Caching

Page text and everything derived from it is cached in `WGGuidebookPages`. Built controls are not: embeds such as
`GuideEntityEmbed` spawn an entity each and delete it on dispose, so a kept control tree would keep every visited
page's entities alive. The window re-parses the cached text when a page is opened, skips that when the same page with
the same hash is already drawn, and disposes the old page's controls so their entities go too.

### Controller hook

`GuidebookUIController.cs` has five one-line marked hooks (`WGStateEntered`, `WGStateExited`, `WGToggle`, `WGOpen`,
`WGClose`) that hand over to the partial when the Wolfgate window is in use. Which window is in use is decided when a
lobby or round starts, from `wg.guidebook.classic`. `OpenGuidebookLink(page, link)` opens a page and follows a link from
it in whichever window is active; the newbie welcome uses it to open one rule.

### Contents tree

The tree's sections and their order come from the guide entries themselves, so the classic window shows them too.
The four Wolfgate sections in `Resources/Prototypes/_WG/Guidebook/sections.yml` list their pages as `children`; each
page's old parent upstream has that line commented out in a `WOLFGATE(Guidebook)` block, and an entry gained from
elsewhere is added there with a marker. Top-level order is the stock `priority` sort: New Player (-3), the rules (-2),
the sections (1 to 4), Jobs (10), Homestead (11), References (30), Mapping server (40). To move a page, list it under
its new parent and comment it out of the old one; an entry nothing lists becomes a top-level row.

`layout.yml` keeps the two things an entry can't say about itself: `hide` (entries with no row: Miscellaneous, whose
pages went to the sections, and the station Command jobs) and `icons` for entries other modules own.
`WGGuideLayoutSystem` applies `hide` as a tree shaper, adds the single rules under the core ruleset and finds each
row's icon: the entry's own or a layout's, then each entity its page shows, then the entities whose guidebook help
opens it, then the nearest ancestor's. A candidate that draws as the engine's error sprite (`IsUsable` is false) is
skipped for the next one.

Every section starts collapsed; opening a page expands the path to it. The `wg.guidebook.tree_depth` setting opens
that many levels below the top sections instead. A click on a row's arrow opens or closes it without selecting the
row (`WGGuidebookTree` handles the arrow itself; `FancyTree` is unchanged).

### Home page legend

The home page ends with `HomeLegend`, which explains the marks pages use: glossary terms, page and lore links, item
guide links and the callout kinds. A feature that adds a mark adds its own row from its `Init*` partial:

- `AddLegendRow(string sample, Color color, string description)`: a word in the mark's colour.
- `AddLegendRow(Control sample, string description)`: any control drawn the way pages draw the mark, such as an icon.

Pass localized text. Rows show in the order added, after the built-in ones.

### Automatic title links

`WGGuideAutoLinkFilter` is a text filter that turns the first mention of another page's title into a link to it. It
matches whole words in the title's exact case, longest title first, and only in plain text: `WGGuideMarkupScan` (shared
with the glossary filter) skips headings, tags and their attributes, comments and existing links. It skips the page's
own title, pages the writer already linked by hand, titles under 4 characters and titles two pages share. It runs
before the glossary filter, because a term marked first would split a title that contains it.

An entry with `autoLink: false` is never a link target; entries titled with one everyday word (Power, Medical, Jobs)
set it. Players turn the links off with `wg.guidebook.auto_links`. "Linked from" and "See also" read the page as
written, so they count hand-written links only.

Search, the outline, home page, settings and the rest come from later work on this module and are described where
they land.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Shared

- [`Content.Shared/_WG/Guidebook/GuideEntry.Guidebook.cs`](GuideEntry.Guidebook.cs)
- [`Content.Shared/_WG/Guidebook/Markdown/WGGuideMarkdown.cs`](Markdown/WGGuideMarkdown.cs)
- [`Content.Shared/_WG/Guidebook/Markdown/WGGuidePageSource.cs`](Markdown/WGGuidePageSource.cs)
- [`Content.Shared/_WG/Guidebook/WGGuidebookCVars.cs`](WGGuidebookCVars.cs)
- [`Content.Shared/_WG/Guidebook/WGGuidebookKeys.cs`](WGGuidebookKeys.cs)
- [`Content.Shared/_WG/Guidebook/WGGuidebookSettingsCVars.cs`](WGGuidebookSettingsCVars.cs)
- [`Content.Shared/_WG/Guidebook/WGGuideChecklistPrototype.cs`](WGGuideChecklistPrototype.cs)
- [`Content.Shared/_WG/Guidebook/WGGuideLayoutPrototype.cs`](WGGuideLayoutPrototype.cs)

### Client

- [`Content.Client/_WG/Guidebook/Glossary/WGGlossary.cs`](../../../Content.Client/_WG/Guidebook/Glossary/WGGlossary.cs)
- [`Content.Client/_WG/Guidebook/Glossary/WGGlossaryFilter.cs`](../../../Content.Client/_WG/Guidebook/Glossary/WGGlossaryFilter.cs)
- [`Content.Client/_WG/Guidebook/Glossary/WGTermTag.cs`](../../../Content.Client/_WG/Guidebook/Glossary/WGTermTag.cs)
- [`Content.Client/_WG/Guidebook/GuidebookUIController.Guidebook.cs`](../../../Content.Client/_WG/Guidebook/GuidebookUIController.Guidebook.cs)
- [`Content.Client/_WG/Guidebook/Layout/WGGuideLayoutSystem.cs`](../../../Content.Client/_WG/Guidebook/Layout/WGGuideLayoutSystem.cs)
- [`Content.Client/_WG/Guidebook/Links/WGGuideAutoLinkFilter.cs`](../../../Content.Client/_WG/Guidebook/Links/WGGuideAutoLinkFilter.cs)
- [`Content.Client/_WG/Guidebook/Links/WGGuideAutoLinkTitles.cs`](../../../Content.Client/_WG/Guidebook/Links/WGGuideAutoLinkTitles.cs)
- [`Content.Client/_WG/Guidebook/Links/WGGuideLinkIndex.cs`](../../../Content.Client/_WG/Guidebook/Links/WGGuideLinkIndex.cs)
- [`Content.Client/_WG/Guidebook/Links/WGGuideLinkPreview.cs`](../../../Content.Client/_WG/Guidebook/Links/WGGuideLinkPreview.cs)
- [`Content.Client/_WG/Guidebook/Links/WGGuideMarkupScan.cs`](../../../Content.Client/_WG/Guidebook/Links/WGGuideMarkupScan.cs)
- [`Content.Client/_WG/Guidebook/Search/WGGuideSearchIndex.cs`](../../../Content.Client/_WG/Guidebook/Search/WGGuideSearchIndex.cs)
- [`Content.Client/_WG/Guidebook/Settings/WGGuideHelpKeySystem.cs`](../../../Content.Client/_WG/Guidebook/Settings/WGGuideHelpKeySystem.cs)
- [`Content.Client/_WG/Guidebook/Settings/WGGuideHiddenSectionsOption.cs`](../../../Content.Client/_WG/Guidebook/Settings/WGGuideHiddenSectionsOption.cs)
- [`Content.Client/_WG/Guidebook/Settings/WGGuideSettings.cs`](../../../Content.Client/_WG/Guidebook/Settings/WGGuideSettings.cs)
- [`Content.Client/_WG/Guidebook/Tags/Callout.cs`](../../../Content.Client/_WG/Guidebook/Tags/Callout.cs)
- [`Content.Client/_WG/Guidebook/Tags/Collapsible.cs`](../../../Content.Client/_WG/Guidebook/Tags/Collapsible.cs)
- [`Content.Client/_WG/Guidebook/Tags/GuideImage.cs`](../../../Content.Client/_WG/Guidebook/Tags/GuideImage.cs)
- [`Content.Client/_WG/Guidebook/Tags/Steps.cs`](../../../Content.Client/_WG/Guidebook/Tags/Steps.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookTree.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookTree.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.ContextHelp.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.ContextHelp.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.History.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.History.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Home.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Home.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Layout.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Layout.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Legend.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Legend.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Links.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Links.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Outline.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Outline.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Search.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Search.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Settings.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Settings.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.xaml`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.xaml)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.xaml.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.xaml.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideChecklist.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideChecklist.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideFooterLink.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideFooterLink.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideHomeTile.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideHomeTile.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideSearchRow.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideSearchRow.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideSearchTicker.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideSearchTicker.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideSettingsWindow.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideSettingsWindow.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideTreeShape.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideTreeShape.cs)
- [`Content.Client/_WG/Guidebook/WGGuidebookPages.cs`](../../../Content.Client/_WG/Guidebook/WGGuidebookPages.cs)
- [`Content.Client/_WG/Guidebook/WGGuidePage.cs`](../../../Content.Client/_WG/Guidebook/WGGuidePage.cs)
- [`Content.Client/_WG/Guidebook/WGGuidePageControls.cs`](../../../Content.Client/_WG/Guidebook/WGGuidePageControls.cs)
- [`Content.Client/_WG/Guidebook/WGGuidePageText.cs`](../../../Content.Client/_WG/Guidebook/WGGuidePageText.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookCoreTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookCoreTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookLayoutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookLayoutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookLinksTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookLinksTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookMarkdownTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookMarkdownTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSearchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSearchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSettingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSettingsTest.cs)

### Unit tests

- [`Content.Tests/_WG/Guidebook/WGGuideMarkdownTest.cs`](../../../Content.Tests/_WG/Guidebook/WGGuideMarkdownTest.cs)
- [`Content.Tests/_WG/Guidebook/WGGuideMarkdownVectors.cs`](../../../Content.Tests/_WG/Guidebook/WGGuideMarkdownVectors.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Guidebook/checklist.yml`](../../../Resources/Prototypes/_WG/Guidebook/checklist.yml)
- [`Resources/Prototypes/_WG/Guidebook/glossary.yml`](../../../Resources/Prototypes/_WG/Guidebook/glossary.yml)
- [`Resources/Prototypes/_WG/Guidebook/layout.yml`](../../../Resources/Prototypes/_WG/Guidebook/layout.yml)
- [`Resources/Prototypes/_WG/Guidebook/sections.yml`](../../../Resources/Prototypes/_WG/Guidebook/sections.yml)
- [`Resources/Prototypes/_WG/Guidebook/writing.yml`](../../../Resources/Prototypes/_WG/Guidebook/writing.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Guidebook/guide-names.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/guide-names.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/guidebook.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/guidebook.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/layout.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/layout.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/links.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/links.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/search.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/search.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/settings.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/settings.ftl)

### Guidebook

- [`Resources/ServerInfo/_WG/Guidebook/Glossary.md`](../../../Resources/ServerInfo/_WG/Guidebook/Glossary.md)
- [`Resources/ServerInfo/_WG/Guidebook/Sections/Character.md`](../../../Resources/ServerInfo/_WG/Guidebook/Sections/Character.md)
- [`Resources/ServerInfo/_WG/Guidebook/Sections/Combat.md`](../../../Resources/ServerInfo/_WG/Guidebook/Sections/Combat.md)
- [`Resources/ServerInfo/_WG/Guidebook/Sections/Earning.md`](../../../Resources/ServerInfo/_WG/Guidebook/Sections/Earning.md)
- [`Resources/ServerInfo/_WG/Guidebook/Sections/Ships.md`](../../../Resources/ServerInfo/_WG/Guidebook/Sections/Ships.md)
- [`Resources/ServerInfo/_WG/Guidebook/WritingPages.md`](../../../Resources/ServerInfo/_WG/Guidebook/WritingPages.md)

### Tools

- [`Tools/_WG/Guidebook/pages_md.py`](../../../Tools/_WG/Guidebook/pages_md.py)
- [`Tools/_WG/Guidebook/vectors.json`](../../../Tools/_WG/Guidebook/vectors.json)

### Docs

- [`Docs/_WG/Guidebook/page-format.md`](../../../Docs/_WG/Guidebook/page-format.md)

## Non-modular edits

- [`Content.Client/Guidebook/Controls/GuidebookWindow.xaml.cs`](../../../Content.Client/Guidebook/Controls/GuidebookWindow.xaml.cs): Markdown pages
- [`Content.Client/Guidebook/DocumentParsingManager.cs`](../../../Content.Client/Guidebook/DocumentParsingManager.cs): Markdown pages
- [`Content.Client/Guidebook/Richtext/TextLinkTag.cs`](../../../Content.Client/Guidebook/Richtext/TextLinkTag.cs)
  - supplies a link's hover preview: the label and its link target
  - hover preview of the linked page
- [`Content.Client/Input/ContentContexts.cs`](../../../Content.Client/Input/ContentContexts.cs): opens the guide for the hovered or held thing
- [`Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs`](../../../Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs): opens the guide for the hovered or held thing
- [`Content.Client/UserInterface/Systems/Guidebook/GuidebookUIController.cs`](../../../Content.Client/UserInterface/Systems/Guidebook/GuidebookUIController.cs)
  - the Wolfgate window replaces this one unless wg.guidebook.classic is on
  - players can turn the lobby auto-open off
  - the Wolfgate window is disposed in its own partial
  - toggles the Wolfgate window when it is the one in use
  - opens the Wolfgate window when it is the one in use
  - closes the Wolfgate window when it is the one in use
- [`Content.IntegrationTests/Tests/Guidebook/GuideEntryPrototypeTests.cs`](../../../Content.IntegrationTests/Tests/Guidebook/GuideEntryPrototypeTests.cs): Markdown pages
- [`Resources/keybinds.yml`](../../../Resources/keybinds.yml): guide for the hovered or held thing, beside F1 for admin help
- [`Resources/Locale/en-US/_NF/guidebook/guides.ftl`](../../../Resources/Locale/en-US/_NF/guidebook/guides.ftl): server name
- [`Resources/Locale/en-US/guidebook/guidebook.ftl`](../../../Resources/Locale/en-US/guidebook/guidebook.ftl): matches the Title Case entry name
- [`Resources/Locale/en-US/guidebook/guides.ftl`](../../../Resources/Locale/en-US/guidebook/guides.ftl): Title Case entry name
- [`Resources/Prototypes/_CE/Guidebook/flight.yml`](../../../Resources/Prototypes/_CE/Guidebook/flight.yml): Markdown page
- [`Resources/Prototypes/_DV/Guidebook/species.yml`](../../../Resources/Prototypes/_DV/Guidebook/species.yml): Markdown page
- [`Resources/Prototypes/_FarHorizons/Guidebook/engineering.yml`](../../../Resources/Prototypes/_FarHorizons/Guidebook/engineering.yml): Markdown page
- [`Resources/Prototypes/_Goobstation/Guidebook/engineering.yml`](../../../Resources/Prototypes/_Goobstation/Guidebook/engineering.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/basics.yml`](../../../Resources/Prototypes/_Mono/Guidebook/basics.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/creatures.yml`](../../../Resources/Prototypes/_Mono/Guidebook/creatures.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/economy.yml`](../../../Resources/Prototypes/_Mono/Guidebook/economy.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/factions.yml`](../../../Resources/Prototypes/_Mono/Guidebook/factions.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/gunnery.yml`](../../../Resources/Prototypes/_Mono/Guidebook/gunnery.yml)
  - Markdown page
  - an everyday word, so mentions of it don't link here
- [`Resources/Prototypes/_Mono/Guidebook/lore.yml`](../../../Resources/Prototypes/_Mono/Guidebook/lore.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/mechs.yml`](../../../Resources/Prototypes/_Mono/Guidebook/mechs.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/misc.yml`](../../../Resources/Prototypes/_Mono/Guidebook/misc.yml)
  - Markdown page
  - these pages sit in the guidebook's Wolfgate sections
- [`Resources/Prototypes/_Mono/Guidebook/rules.yml`](../../../Resources/Prototypes/_Mono/Guidebook/rules.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/shipyard.yml`](../../../Resources/Prototypes/_Mono/Guidebook/shipyard.yml): Markdown page
- [`Resources/Prototypes/_Mono/Guidebook/starsystem.yml`](../../../Resources/Prototypes/_Mono/Guidebook/starsystem.yml): Markdown page
- [`Resources/Prototypes/_NF/Guidebook/engineering.yml`](../../../Resources/Prototypes/_NF/Guidebook/engineering.yml): Markdown page
- [`Resources/Prototypes/_NF/Guidebook/expeditions.yml`](../../../Resources/Prototypes/_NF/Guidebook/expeditions.yml): Markdown page
- [`Resources/Prototypes/_NF/Guidebook/medical.yml`](../../../Resources/Prototypes/_NF/Guidebook/medical.yml): Markdown page
- [`Resources/Prototypes/_NF/Guidebook/nf14.yml`](../../../Resources/Prototypes/_NF/Guidebook/nf14.yml)
  - Markdown page
  - these pages sit in New Player and the guidebook's Wolfgate sections
- [`Resources/Prototypes/_NF/Guidebook/references.yml`](../../../Resources/Prototypes/_NF/Guidebook/references.yml): Markdown page
- [`Resources/Prototypes/_NF/Guidebook/rules.yml`](../../../Resources/Prototypes/_NF/Guidebook/rules.yml): Markdown page
- [`Resources/Prototypes/_NF/Guidebook/species.yml`](../../../Resources/Prototypes/_NF/Guidebook/species.yml): Markdown page
- [`Resources/Prototypes/_NF/Guidebook/starting_gear.yml`](../../../Resources/Prototypes/_NF/Guidebook/starting_gear.yml): Markdown page
- [`Resources/Prototypes/Guidebook/antagonist.yml`](../../../Resources/Prototypes/Guidebook/antagonist.yml): Markdown page
- [`Resources/Prototypes/Guidebook/cargo.yml`](../../../Resources/Prototypes/Guidebook/cargo.yml): Markdown page
- [`Resources/Prototypes/Guidebook/chemicals.yml`](../../../Resources/Prototypes/Guidebook/chemicals.yml)
  - Markdown page
  - an everyday word, so mentions of it don't link here
- [`Resources/Prototypes/Guidebook/command.yml`](../../../Resources/Prototypes/Guidebook/command.yml)
  - an everyday word, so mentions of it don't link here
  - Markdown page
- [`Resources/Prototypes/Guidebook/engineering.yml`](../../../Resources/Prototypes/Guidebook/engineering.yml)
  - an everyday word, so mentions of it don't link here
  - Markdown page
- [`Resources/Prototypes/Guidebook/medical.yml`](../../../Resources/Prototypes/Guidebook/medical.yml)
  - an everyday word, so mentions of it don't link here
  - Markdown page
- [`Resources/Prototypes/Guidebook/newplayer.yml`](../../../Resources/Prototypes/Guidebook/newplayer.yml)
  - Markdown page
  - the beginner guide and Monolith basics lead New Player
  - New Player holds the first-day pages; character pages sit in Your character
  - an everyday word, so mentions of it don't link here
  - these pages sit beside it in the Your character section
- [`Resources/Prototypes/Guidebook/references.yml`](../../../Resources/Prototypes/Guidebook/references.yml)
  - Markdown page
  - listed after Medical Recipes
  - the glossary and the page-writing guide are reference pages
  - an everyday word, so mentions of it don't link here
- [`Resources/Prototypes/Guidebook/rules.yml`](../../../Resources/Prototypes/Guidebook/rules.yml): Markdown page
- [`Resources/Prototypes/Guidebook/science.yml`](../../../Resources/Prototypes/Guidebook/science.yml)
  - an everyday word, so mentions of it don't link here
  - Markdown page
- [`Resources/Prototypes/Guidebook/security.yml`](../../../Resources/Prototypes/Guidebook/security.yml): Markdown page
- [`Resources/Prototypes/Guidebook/service.yml`](../../../Resources/Prototypes/Guidebook/service.yml)
  - an everyday word, so mentions of it don't link here
  - Markdown page
- [`Resources/Prototypes/Guidebook/shiftandcrew.yml`](../../../Resources/Prototypes/Guidebook/shiftandcrew.yml)
  - an everyday word, so mentions of it don't link here
  - after the Wolfgate sections in the contents tree
  - Markdown page
- [`Resources/Prototypes/Guidebook/species.yml`](../../../Resources/Prototypes/Guidebook/species.yml)
  - an everyday word, so mentions of it don't link here
  - Markdown page
- [`Resources/Prototypes/Guidebook/station.yml`](../../../Resources/Prototypes/Guidebook/station.yml): Markdown page
- `Resources/ServerInfo/**/*.md`: Guide pages converted from the old XML format to Markdown.

<!-- WOLFGATE-GENERATED END -->
