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
  picked up on the next `Get`. An upload whose markup fails `WGGuideMarkupCheck` is logged at debug level and the
  shipped page is shown instead, until the upload changes or the page is invalidated.
- `bool IsTag(string name)`: whether a component tag name has a control, for `WGGuideMarkupCheck`.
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

Each row of a page that can be a favourite (`IsBookEntry`: a guide entry that isn't lore) ends in a star
(`WGGuidebookWindow.TreeStars.cs`, rules in `WGGuideTreeStars`). A favourite's star is filled and always shown; any
other row shows an outline star while the cursor is on it, found once a frame from `CurrentlyHovered`. A click on the
star changes the favourite without selecting the row, and every star follows `FavoritesChanged`.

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

### Page editing

Players past `wg.guidebook.edit_min_playtime_minutes` (600) may suggest `wg.guidebook.edit_daily_limit` (5) edits a
rolling day to any page but lore and rule pages, from the Edit button in game or from the panel's web editor. Staff,
any active admin (`IAdminManager.IsAdmin`, or a stored admin row neither suspended nor deadminned for the panel), skip
the playtime floor and the daily limit, with or without the `Guidebook` flag; they still need editing on, an unlocked
page, the licence agreement and a suggestion that passes the text checks. A suggestion is the whole page as stored: guide Markdown for a `.md` page. The editor opens on the stored text, its
toolbar writes Markdown where the format has a form (bold, italic, code, links, lore links, pictures, tip, warning and
note callouts) and tags for the rest (colour, keys, item cards, boxes, collapsibles, steps, tables), and its Writing
guide button opens `WGGuideWriting`. The preview, the review window's two previews and every check turn the text into
document markup first (`WGGuidePageSource.ToMarkup`); the review diff is of the stored text.

`WGGuideMarkupCheck` (shared) reads document markup as the parser does without building controls: comments close,
component tags are well formed and nest, and the rich text between them parses (`FormattedMessage.ValidMarkup`). It is
lenient where the parser depends on context, and every shipped page passes it (`WGGuidebookEditingTest`). The server
runs it on every suggestion (`WGGuideEditRules.CheckMarkup`) and refuses one that fails with a `markup-*` reason; the
client's preview runs it with tag names too. An approved edit is served at `/Uploaded/guidebook/<EntryId>.md`
(`WGGuideEditRules.UploadName`), and the client falls back to the shipped page when an upload fails the check.

The panel reaches the same paths through `SymphonyGuidebookEditsSystem`: `EligibilityAsync` and `SuggestFromPanelAsync`
work for an offline player (playtime from `play_time`, admin flags from the stored rank and flags), and
`WGGuidebookAccountSystem.AgreeLicenseAsync` records the licence agreement in the account data, through memory when
the player's document is loaded and straight to `wolfgate_guidebook_player` otherwise. Live edits written before the
pages became Markdown carry the old page's hash, so they go stale at start and stop being served.

### Reading signals, visits and page reports

The client times each page view (`WGGuideDwellClock`, 2 s to 10 min) and sends finished views and searches that found
nothing about once a minute (`WGGuideSignalsBatchEvent`). `WGGuideSignalsSystem` checks them (guide entries only, not
lore, 300 views per player an hour), adds them to the day's totals in memory and writes every
`wg.guidebook.stats_flush_seconds` (300), at round end and at shutdown. With `wg.guidebook.visit_log` on (default), each
counted view is also queued as a visit row and goes in the same write as one batch; once a day that write also
deletes visits older than `wg.guidebook.visit_log_days` (90; 0 keeps all).

Report a Problem with This Page, under each page, opens `WGGuideReportWindow`: the page's name, a section (the whole
page or one of its headings), up to 1000 characters and Send. `WGGuideReportSystem` refuses lore and unknown pages,
bad hashes, text under 5 or over 1000 characters, more than 5 tries a minute and more than
`wg.guidebook.reports_per_day` (3; 0 turns reports off) a rolling day, then stores the report. Ratings and reports
take no playtime check. When staff decide a report with a reply, the player's client gets it the next time the
guidebook opens (asked at most every 5 minutes) and shows it in a strip above the page until they press Dismiss, which
marks it seen. Bug reports in the Feedback module are separate and know nothing of the guidebook.

Tables (one migration, `WolfgateGuidebook`):

| Table | Columns | Indexes |
|---|---|---|
| `wolfgate_guidebook_visit` | `wolfgate_guidebook_visit_id` int, `player_user_id` uuid, `page` varchar(128), `opened` timestamp (UTC), `seconds` int | `player_user_id`, `page`, `opened` |
| `wolfgate_guidebook_report` | `wolfgate_guidebook_report_id` int, `player_user_id` uuid, `page` varchar(128), `heading` varchar(128) null, `page_hash` varchar(16), `text` varchar(1000), `status` varchar(16) (`open`, `resolved`, `dismissed`), `created` timestamp, `handled_by_user_id` uuid null, `handled_by_name` varchar(64) null, `handled_at` timestamp null, `reply` varchar(1000) null, `reply_seen` bool | (`status`, `created`), `page`, (`player_user_id`, `created`) |

Symphony endpoints, behind the admin API token (times are UTC, written `2026-12-19T10:00:00Z`):

- `GET /symphony/guidebook/stats?from&to&page`: as before (`days`), plus `readers` (`[{ page, readers }]`: distinct
  players with a visit over the range) and `open_reports` (`{ "<page>": count }`).
- `GET /symphony/guidebook/visits?player=<guid>&before=<time>&limit=100` (at most 1000): `player`, `name` (last seen,
  or null), `visits` (`[{ page, opened, seconds }]`, newest first), `next_before` (the last `opened` when the page is
  full, else null).
- `GET /symphony/guidebook/visitors?page=Id&from=YYYY-MM-DD&to=YYYY-MM-DD&limit=500` (at most 5000; days as for
  `stats`): `page`, `from`, `to`, `visitors` (`[{ player, name, views, seconds, last_opened }]`, most views first).
- `GET /symphony/guidebook/reports?status=&page=&before=<report id>&limit=50` (at most 500): `status`, `page`,
  `reports` (`[{ id, player, name, page, heading, hash, text, status, created, handled_by, handled_by_user_id,
  handled_at, reply, reply_seen }]`, newest first), `next_before` (the last `id` when the page is full, else null).
- `POST /symphony/guidebook/reports/decide` with `{ "id": 1, "status": "resolved", "reply": "optional", "staff":
  "name", "staff_user_id": "optional guid" }`: sets the status, reply (trimmed, cut to 1000) and handler, marks the
  reply unseen, and answers `id`, `status`, `reply`, `handled_by`, `handled_at`. 400 for a bad body, 404 for an
  unknown id.

A bad parameter is a 400 `{ "error": "bad_request", "message" }`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Guidebook/Account/WGGuideAccountSerializer.cs`](Account/WGGuideAccountSerializer.cs)
- [`Content.Server/_WG/Guidebook/Account/WGGuidebookAccountSystem.cs`](Account/WGGuidebookAccountSystem.cs)
- [`Content.Server/_WG/Guidebook/Editing/WGGuideEditSystem.cs`](Editing/WGGuideEditSystem.cs)
- [`Content.Server/_WG/Guidebook/ServerDbBase.Guidebook.cs`](ServerDbBase.Guidebook.cs)
- [`Content.Server/_WG/Guidebook/ServerDbManager.Guidebook.cs`](ServerDbManager.Guidebook.cs)
- [`Content.Server/_WG/Guidebook/Signals/WGGuideMissTally.cs`](Signals/WGGuideMissTally.cs)
- [`Content.Server/_WG/Guidebook/Signals/WGGuidePageTally.cs`](Signals/WGGuidePageTally.cs)
- [`Content.Server/_WG/Guidebook/Signals/WGGuideRateLimiter.cs`](Signals/WGGuideRateLimiter.cs)
- [`Content.Server/_WG/Guidebook/Signals/WGGuideReportSystem.cs`](Signals/WGGuideReportSystem.cs)
- [`Content.Server/_WG/Guidebook/Signals/WGGuideSignalsSystem.cs`](Signals/WGGuideSignalsSystem.cs)
- [`Content.Server/_WG/Guidebook/WGGuidebookDbRecords.cs`](WGGuidebookDbRecords.cs)

### Shared

- [`Content.Shared/_WG/Guidebook/Account/WGGuideAccountData.cs`](../../../Content.Shared/_WG/Guidebook/Account/WGGuideAccountData.cs)
- [`Content.Shared/_WG/Guidebook/Account/WGGuideAccountEvents.cs`](../../../Content.Shared/_WG/Guidebook/Account/WGGuideAccountEvents.cs)
- [`Content.Shared/_WG/Guidebook/Editing/WGGuideEditCVars.cs`](../../../Content.Shared/_WG/Guidebook/Editing/WGGuideEditCVars.cs)
- [`Content.Shared/_WG/Guidebook/Editing/WGGuideEditLocks.cs`](../../../Content.Shared/_WG/Guidebook/Editing/WGGuideEditLocks.cs)
- [`Content.Shared/_WG/Guidebook/Editing/WGGuideEditMessages.cs`](../../../Content.Shared/_WG/Guidebook/Editing/WGGuideEditMessages.cs)
- [`Content.Shared/_WG/Guidebook/Editing/WGGuideEditRules.cs`](../../../Content.Shared/_WG/Guidebook/Editing/WGGuideEditRules.cs)
- [`Content.Shared/_WG/Guidebook/Editing/WGGuideLineDiff.cs`](../../../Content.Shared/_WG/Guidebook/Editing/WGGuideLineDiff.cs)
- [`Content.Shared/_WG/Guidebook/Editing/WGGuideMarkupCheck.cs`](../../../Content.Shared/_WG/Guidebook/Editing/WGGuideMarkupCheck.cs)
- [`Content.Shared/_WG/Guidebook/Editing/WGGuideTextHash.cs`](../../../Content.Shared/_WG/Guidebook/Editing/WGGuideTextHash.cs)
- [`Content.Shared/_WG/Guidebook/GuideEntry.Guidebook.cs`](../../../Content.Shared/_WG/Guidebook/GuideEntry.Guidebook.cs)
- [`Content.Shared/_WG/Guidebook/Markdown/WGGuideMarkdown.cs`](../../../Content.Shared/_WG/Guidebook/Markdown/WGGuideMarkdown.cs)
- [`Content.Shared/_WG/Guidebook/Markdown/WGGuidePageSource.cs`](../../../Content.Shared/_WG/Guidebook/Markdown/WGGuidePageSource.cs)
- [`Content.Shared/_WG/Guidebook/Signals/WGGuideReportMessages.cs`](../../../Content.Shared/_WG/Guidebook/Signals/WGGuideReportMessages.cs)
- [`Content.Shared/_WG/Guidebook/Signals/WGGuideReportRules.cs`](../../../Content.Shared/_WG/Guidebook/Signals/WGGuideReportRules.cs)
- [`Content.Shared/_WG/Guidebook/Signals/WGGuideSignalMessages.cs`](../../../Content.Shared/_WG/Guidebook/Signals/WGGuideSignalMessages.cs)
- [`Content.Shared/_WG/Guidebook/Signals/WGGuideSignalRules.cs`](../../../Content.Shared/_WG/Guidebook/Signals/WGGuideSignalRules.cs)
- [`Content.Shared/_WG/Guidebook/WGGuidebookCVars.cs`](../../../Content.Shared/_WG/Guidebook/WGGuidebookCVars.cs)
- [`Content.Shared/_WG/Guidebook/WGGuidebookKeys.cs`](../../../Content.Shared/_WG/Guidebook/WGGuidebookKeys.cs)
- [`Content.Shared/_WG/Guidebook/WGGuidebookServerCVars.cs`](../../../Content.Shared/_WG/Guidebook/WGGuidebookServerCVars.cs)
- [`Content.Shared/_WG/Guidebook/WGGuidebookSettingsCVars.cs`](../../../Content.Shared/_WG/Guidebook/WGGuidebookSettingsCVars.cs)
- [`Content.Shared/_WG/Guidebook/WGGuideChecklistPrototype.cs`](../../../Content.Shared/_WG/Guidebook/WGGuideChecklistPrototype.cs)
- [`Content.Shared/_WG/Guidebook/WGGuideLayoutPrototype.cs`](../../../Content.Shared/_WG/Guidebook/WGGuideLayoutPrototype.cs)

### Client

- [`Content.Client/_WG/Guidebook/Account/WGGuideAccountClientSystem.cs`](../../../Content.Client/_WG/Guidebook/Account/WGGuideAccountClientSystem.cs)
- [`Content.Client/_WG/Guidebook/Editing/WGGuideEditClientSystem.cs`](../../../Content.Client/_WG/Guidebook/Editing/WGGuideEditClientSystem.cs)
- [`Content.Client/_WG/Guidebook/Editing/WGGuideEditorMarkup.cs`](../../../Content.Client/_WG/Guidebook/Editing/WGGuideEditorMarkup.cs)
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
- [`Content.Client/_WG/Guidebook/Signals/WGGuideDwellClock.cs`](../../../Content.Client/_WG/Guidebook/Signals/WGGuideDwellClock.cs)
- [`Content.Client/_WG/Guidebook/Signals/WGGuideReportClientSystem.cs`](../../../Content.Client/_WG/Guidebook/Signals/WGGuideReportClientSystem.cs)
- [`Content.Client/_WG/Guidebook/Signals/WGGuideSignalsSystem.cs`](../../../Content.Client/_WG/Guidebook/Signals/WGGuideSignalsSystem.cs)
- [`Content.Client/_WG/Guidebook/Tags/Callout.cs`](../../../Content.Client/_WG/Guidebook/Tags/Callout.cs)
- [`Content.Client/_WG/Guidebook/Tags/Collapsible.cs`](../../../Content.Client/_WG/Guidebook/Tags/Collapsible.cs)
- [`Content.Client/_WG/Guidebook/Tags/GuideImage.cs`](../../../Content.Client/_WG/Guidebook/Tags/GuideImage.cs)
- [`Content.Client/_WG/Guidebook/Tags/Steps.cs`](../../../Content.Client/_WG/Guidebook/Tags/Steps.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideAccountPageRow.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideAccountPageRow.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookTree.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookTree.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Account.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Account.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.ContextHelp.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.ContextHelp.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Editing.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Editing.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.History.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.History.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Home.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Home.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Layout.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Layout.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Legend.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Legend.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Links.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Links.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Outline.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Outline.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Reports.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Reports.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Search.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Search.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Settings.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Settings.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Signals.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.Signals.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.TreeStars.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.TreeStars.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.xaml`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.xaml)
- [`Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.xaml.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuidebookWindow.xaml.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideChecklist.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideChecklist.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideEditorDialog.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideEditorDialog.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideEditorPicker.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideEditorPicker.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideEditorWindow.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideEditorWindow.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideFooterLink.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideFooterLink.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideHomeTile.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideHomeTile.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideReportReplyNotice.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideReportReplyNotice.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideReportWindow.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideReportWindow.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideReviewWindow.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideReviewWindow.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideSearchRow.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideSearchRow.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideSearchTicker.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideSearchTicker.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideSettingsWindow.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideSettingsWindow.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideSignalsFooter.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideSignalsFooter.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideSignalsTicker.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideSignalsTicker.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideTreeShape.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideTreeShape.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideTreeStars.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideTreeStars.cs)
- [`Content.Client/_WG/Guidebook/UI/WGGuideTreeStarTicker.cs`](../../../Content.Client/_WG/Guidebook/UI/WGGuideTreeStarTicker.cs)
- [`Content.Client/_WG/Guidebook/WGGuidebookPages.cs`](../../../Content.Client/_WG/Guidebook/WGGuidebookPages.cs)
- [`Content.Client/_WG/Guidebook/WGGuidePage.cs`](../../../Content.Client/_WG/Guidebook/WGGuidePage.cs)
- [`Content.Client/_WG/Guidebook/WGGuidePageControls.cs`](../../../Content.Client/_WG/Guidebook/WGGuidePageControls.cs)
- [`Content.Client/_WG/Guidebook/WGGuidePageText.cs`](../../../Content.Client/_WG/Guidebook/WGGuidePageText.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookAccountTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookAccountTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookCoreTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookCoreTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookDbTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookDbTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookEditingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookEditingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookLayoutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookLayoutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookLinksTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookLinksTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookMarkdownTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookMarkdownTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookReportsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookReportsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSearchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSearchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSettingsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSettingsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSignalsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Guidebook/WGGuidebookSignalsTest.cs)

### Unit tests

- [`Content.Tests/_WG/Guidebook/WGGuideMarkdownTest.cs`](../../../Content.Tests/_WG/Guidebook/WGGuideMarkdownTest.cs)
- [`Content.Tests/_WG/Guidebook/WGGuideMarkdownVectors.cs`](../../../Content.Tests/_WG/Guidebook/WGGuideMarkdownVectors.cs)
- [`Content.Tests/_WG/Guidebook/WGGuideTreeStarsTest.cs`](../../../Content.Tests/_WG/Guidebook/WGGuideTreeStarsTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Guidebook/checklist.yml`](../../../Resources/Prototypes/_WG/Guidebook/checklist.yml)
- [`Resources/Prototypes/_WG/Guidebook/glossary.yml`](../../../Resources/Prototypes/_WG/Guidebook/glossary.yml)
- [`Resources/Prototypes/_WG/Guidebook/layout.yml`](../../../Resources/Prototypes/_WG/Guidebook/layout.yml)
- [`Resources/Prototypes/_WG/Guidebook/sections.yml`](../../../Resources/Prototypes/_WG/Guidebook/sections.yml)
- [`Resources/Prototypes/_WG/Guidebook/writing.yml`](../../../Resources/Prototypes/_WG/Guidebook/writing.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Guidebook/account.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/account.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/editing.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/editing.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/guide-names.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/guide-names.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/guidebook.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/guidebook.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/layout.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/layout.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/links.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/links.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/search.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/search.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/settings.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/settings.ftl)
- [`Resources/Locale/en-US/_WG/Guidebook/signals.ftl`](../../../Resources/Locale/en-US/_WG/Guidebook/signals.ftl)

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
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - players' guidebook settings, page totals, visits, ratings, page reports and suggested edits
  - one row per player, per day and page, per day and term, and per player and page; visit and report lookups
- [`Content.Shared/Administration/AdminFlags.cs`](../../../Content.Shared/Administration/AdminFlags.cs): guidebook editor flag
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
