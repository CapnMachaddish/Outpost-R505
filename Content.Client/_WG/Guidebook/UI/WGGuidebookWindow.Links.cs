using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Guidebook.Glossary;
using Content.Client._WG.Guidebook.Links;
using Content.Client._WG.LoreBook;
using Content.Client.Guidebook.Components;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.RichText;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>How many pages the footer's "See also" row lists.</summary>
    public const int FooterSeeAlsoLimit = 6;

    /// <summary>How many pages the footer's "Linked from" row lists before it counts the rest.</summary>
    public const int FooterLinkedFromLimit = 8;

    private const int FooterLinkColumns = 3;
    private const string CardLinkName = "WGGuideCardLink";

    private static readonly IReadOnlyList<ProtoId<GuideEntryPrototype>> NoGuides = new List<ProtoId<GuideEntryPrototype>>();
    private static readonly Color FooterRuleColor = Color.FromHex("#3A3F4B");
    private static readonly Color FooterBulletColor = Color.FromHex("#6B7385");

    private IConfigurationManager _linksCfg => _cfg;
    [Dependency] private IComponentFactory _linksFactory = default!;

    private readonly BoxContainer _linksFooter = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
    };

    private WGGuideLinkIndex? _linkIndex;
    private Dictionary<string, List<ProtoId<GuideEntryPrototype>>>? _entityGuides;
    private List<WGGlossaryTerm>? _glossaryTerms;
    private WGGuideAutoLinkTitles? _autoLinkTitles;

    /// <summary>In the page footer after the related pages and backlinks, for rating and report buttons. Kept across pages.</summary>
    public BoxContainer FooterSignals { get; } = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
    };

    /// <summary>Last in the page footer, for the contributor line and edit button. Kept across pages.</summary>
    public BoxContainer FooterMeta { get; } = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
    };

    /// <summary>Which of this window's entries link to each entry. Built on first use, dropped when pages or the tree change.</summary>
    public WGGuideLinkIndex LinkIndex => _linkIndex ??= new WGGuideLinkIndex(_entries.Values, _pages, e => !IsLoreEntry(e.Id));

    /// <summary>The glossary's terms, read from the <c>WGGlossary</c> page on first use.</summary>
    public IReadOnlyList<WGGlossaryTerm> GlossaryTerms => _glossaryTerms ??= LoadGlossary();

    /// <summary>Whether glossary words and text links show hover tooltips.</summary>
    public bool HoverPreviews => _linksCfg.GetCVar(WGGuidebookSettingsCVars.HoverPreviews);

    /// <summary>Whether mentions of other pages' titles become links.</summary>
    public bool AutoLinks => _linksCfg.GetCVar(WGGuidebookSettingsCVars.AutoLinks);

    /// <summary>The titles automatic links point at: entries with a row in the tree, less lore and opted-out ones. Dropped when the tree changes.</summary>
    public WGGuideAutoLinkTitles AutoLinkTitles => _autoLinkTitles ??= BuildAutoLinkTitles();

    partial void InitLinks()
    {
        PageFooter.AddChild(_linksFooter);
        PageFooter.AddChild(FooterSignals);
        PageFooter.AddChild(FooterMeta);

        PageShown += OnLinksPageShown;
        HomeShown += ClearLinksFooter;
        TreeRebuilt += () => _linkIndex = null;
        TreeRebuilt += () => _autoLinkTitles = null;
        _pages.Invalidated += OnLinksPagesInvalidated;
        _linksCfg.OnValueChanged(WGGuidebookSettingsCVars.HoverPreviews, OnHoverPreviewsChanged);
        _linksCfg.OnValueChanged(WGGuidebookSettingsCVars.AutoLinks, OnAutoLinksChanged);
        _proto.PrototypesReloaded += OnLinksPrototypesReloaded;
        WindowDisposed += DropLinksSubscriptions;

        // Titles link before glossary marking: the glossary skips link text, but a term marked first would split a title.
        TextFilters.Add(LinkPageTitles);
        TextFilters.Add(MarkGlossaryTerms);
        TextLinkTag.WGPreview = WGGuideLinkPreview.Supply;
    }

    /// <summary>The guide entries an entity prototype's <c>GuideHelp</c> lists, first one first.</summary>
    public IReadOnlyList<ProtoId<GuideEntryPrototype>> GuidesForEntity(string prototype)
    {
        _entityGuides ??= BuildEntityGuides();
        return _entityGuides.TryGetValue(prototype, out var guides) ? guides : NoGuides;
    }

    /// <summary>
    /// The hover preview for a text link: the target page's title, and its section for <c>EntryId#anchor</c>, over the
    /// start of its text. Null for lore pages, links within the page, unknown pages, or with previews turned off.
    /// </summary>
    public Control? LinkPreview(string link)
    {
        var target = WGGuideLinkIndex.TargetId(link);
        if (target.Length == 0 || !HoverPreviews)
            return null;

        var id = new ProtoId<GuideEntryPrototype>(target);
        if (IsLoreEntry(id) || !TryGetEntry(id, out var entry))
            return null;

        var page = _pages.Get(entry);
        var title = Loc.GetString(entry.Name);
        if (WGGuideLinkIndex.TargetAnchor(link) is { } anchor)
        {
            foreach (var heading in page.Headings)
            {
                if (heading.Slug != anchor)
                    continue;

                title = Loc.GetString("wg-guidebook-links-preview-section",
                    ("page", title),
                    ("section", WGGuidePageText.Plain(heading.Text)));
                break;
            }
        }

        var plain = page.PlainText;
        if (page.Headings.Count > 0)
        {
            var first = WGGuidePageText.Plain(page.Headings[0].Text);
            if (first.Length > 0 && plain.StartsWith(first, StringComparison.Ordinal))
                plain = plain.Substring(first.Length).TrimStart();
        }

        return WGGuideLinkPreview.MakeTooltip(title, WGGuideLinkPreview.Snippet(plain));
    }

    private void OnLinksPageShown(GuideEntry entry, WGGuidePage page, string? anchor)
    {
        KeepFooterParts();
        FillLinksFooter(entry, page);
        AddCardLinks(entry);
    }

    /// <summary>Puts the links footer, <see cref="FooterSignals"/> and <see cref="FooterMeta"/> first in the footer, in that order.</summary>
    private void KeepFooterParts()
    {
        var parts = new Control[] { _linksFooter, FooterSignals, FooterMeta };
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Parent != PageFooter)
            {
                part.Orphan();
                PageFooter.AddChild(part);
            }

            part.SetPositionInParent(i);
        }
    }

    private void ClearLinksFooter()
    {
        _linksFooter.RemoveAllChildren();
        _linksFooter.Visible = false;
    }

    private void FillLinksFooter(GuideEntry entry, WGGuidePage page)
    {
        ClearLinksFooter();

        var linked = new HashSet<string>();
        foreach (var link in page.Links)
        {
            if (!link.Lore)
                linked.Add(WGGuideLinkIndex.TargetId(link.Target));
        }

        var seeAlso = SeeAlso(entry, linked);
        var linkedFrom = LinkIndex.LinkedFrom(entry.Id)
            .Where(id => TryGetEntry(id, out _))
            .OrderBy(EntryName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (seeAlso.Count == 0 && linkedFrom.Count == 0)
            return;

        _linksFooter.Visible = true;
        _linksFooter.AddChild(new PanelContainer
        {
            MinHeight = 1,
            HorizontalExpand = true,
            Margin = new Thickness(0, 12, 0, 6),
            PanelOverride = new StyleBoxFlat { BackgroundColor = FooterRuleColor },
        });

        if (seeAlso.Count > 0)
            _linksFooter.AddChild(FooterRow("wg-guidebook-links-see-also", seeAlso, 0));

        if (linkedFrom.Count > 0)
        {
            var shown = linkedFrom.Take(FooterLinkedFromLimit).ToList();
            _linksFooter.AddChild(FooterRow("wg-guidebook-links-linked-from", shown, linkedFrom.Count - shown.Count));
        }
    }

    /// <summary>The entry's related pages, then its siblings in the tree, leaving out itself, lore and pages it already links to.</summary>
    private List<ProtoId<GuideEntryPrototype>> SeeAlso(GuideEntry entry, HashSet<string> linked)
    {
        var result = new List<ProtoId<GuideEntryPrototype>>();
        var seen = new HashSet<string> { entry.Id };

        void Offer(ProtoId<GuideEntryPrototype> id)
        {
            if (result.Count >= FooterSeeAlsoLimit
                || !seen.Add(id.Id)
                || linked.Contains(id.Id)
                || IsLoreEntry(id)
                || !TryGetEntry(id, out _))
                return;

            result.Add(id);
        }

        foreach (var related in entry.Related)
        {
            Offer(related);
        }

        ProtoId<GuideEntryPrototype> self = entry.Id;
        if (TreeBuilder.TryGetParent(self, out var parent)
            && TreeBuilder.Shape is { } shape
            && shape.Children.TryGetValue(parent, out var siblings))
        {
            foreach (var sibling in siblings)
            {
                if (TreeBuilder.Items.ContainsKey(sibling))
                    Offer(sibling);
            }
        }

        return result;
    }

    private BoxContainer FooterRow(string header, List<ProtoId<GuideEntryPrototype>> ids, int more)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(0, 2, 0, 6),
        };
        row.AddChild(new Label { Text = Loc.GetString(header), StyleClasses = { "LabelKeyText" } });

        var grid = new GridContainer
        {
            Columns = FooterLinkColumns,
            HorizontalExpand = true,
            HSeparationOverride = 12,
        };
        foreach (var id in ids)
        {
            var target = id;
            var name = EntryName(id);

            // A bullet before each link, so neighbouring names read as separate choices.
            var cell = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
            var bullet = WGFontAwesome.Label("caret-right", 10);
            bullet.FontColorOverride = FooterBulletColor;
            bullet.VerticalAlignment = VAlignment.Center;
            bullet.Margin = new Thickness(0, 0, 5, 0);
            cell.AddChild(bullet);
            cell.AddChild(new WGGuideFooterLink(name, () => Navigate(target)) { HorizontalExpand = true, ToolTip = name });
            grid.AddChild(cell);
        }

        row.AddChild(grid);

        if (more > 0)
        {
            row.AddChild(new Label
            {
                Text = Loc.GetString("wg-guidebook-links-more", ("count", more)),
                FontColorOverride = Color.DarkGray,
            });
        }

        return row;
    }

    /// <summary>Under each item card whose entity has its own guide page, a link that opens that page.</summary>
    private void AddCardLinks(GuideEntry entry)
    {
        var embeds = new List<GuideEntityEmbed>();
        CollectEmbeds(PageBody, embeds);

        foreach (var embed in embeds)
        {
            if (embed.Sprite is not { } sprite
                || embed.Children.Any(c => c.Name == CardLinkName)
                || !_entMan.TryGetComponent(sprite.Owner, out MetaDataComponent? meta)
                || meta.EntityPrototype is not { } proto)
                continue;

            foreach (var guide in GuidesForEntity(proto.ID))
            {
                if (guide.Id == entry.Id || IsLoreEntry(guide) || !TryGetEntry(guide, out var target))
                    continue;

                var id = guide;
                embed.AddChild(new WGGuideFooterLink(
                    Loc.GetString("wg-guidebook-links-card", ("page", Loc.GetString(target.Name))),
                    () => Navigate(id))
                {
                    Name = CardLinkName,
                    HorizontalAlignment = HAlignment.Center,
                    ToolTip = Loc.GetString("wg-guidebook-links-card-tooltip"),
                });
                break;
            }
        }
    }

    private static void CollectEmbeds(Control control, List<GuideEntityEmbed> found)
    {
        foreach (var child in control.Children)
        {
            if (child is GuideEntityEmbed embed)
                found.Add(embed);
            else
                CollectEmbeds(child, found);
        }
    }

    private Dictionary<string, List<ProtoId<GuideEntryPrototype>>> BuildEntityGuides()
    {
        var guides = new Dictionary<string, List<ProtoId<GuideEntryPrototype>>>();
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract
                || !proto.TryComp<GuideHelpComponent>(out var help, _linksFactory)
                || help.Guides.Count == 0)
                continue;

            guides[proto.ID] = new List<ProtoId<GuideEntryPrototype>>(help.Guides);
        }

        return guides;
    }

    private string MarkGlossaryTerms(GuideEntry entry, WGGuidePage page, string text)
    {
        if (entry.Id == WGGlossary.EntryId || !HoverPreviews)
            return text;

        var terms = GlossaryTerms;
        return terms.Count == 0 ? text : WGGlossaryFilter.Apply(text, terms);
    }

    private string LinkPageTitles(GuideEntry entry, WGGuidePage page, string text)
    {
        if (!AutoLinks)
            return text;

        var titles = AutoLinkTitles;
        if (titles.Count == 0)
            return text;

        var linked = new HashSet<string>();
        foreach (var target in page.LinkTargets)
        {
            var id = WGGuideLinkIndex.TargetId(target);
            if (id.Length > 0)
                linked.Add(id);
        }

        return WGGuideAutoLinkFilter.Apply(text, titles, entry.Id, linked);
    }

    private WGGuideAutoLinkTitles BuildAutoLinkTitles()
    {
        var titles = new List<WGGuideAutoLinkTitle>();
        foreach (var id in TreeBuilder.Items.Keys)
        {
            if (IsLoreEntry(id) || !TryGetEntry(id, out var entry))
                continue;

            titles.Add(new WGGuideAutoLinkTitle(entry.Id, Loc.GetString(entry.Name), entry.AutoLink));
        }

        return new WGGuideAutoLinkTitles(titles);
    }

    private List<WGGlossaryTerm> LoadGlossary()
    {
        var terms = _pages.TryGet(WGGlossary.EntryId, out var page) && !page.Missing
            ? WGGlossary.Parse(page.Text)
            : new List<WGGlossaryTerm>();
        WGGlossary.SetTerms(terms);
        return terms;
    }

    private string EntryName(ProtoId<GuideEntryPrototype> id)
    {
        return TryGetEntry(id, out var entry) ? Loc.GetString(entry.Name) : id.Id;
    }

    private bool IsLoreEntry(ProtoId<GuideEntryPrototype> id)
    {
        return _entMan.System<WGLoreBookSystem>().IsLore(id);
    }

    private void OnLinksPagesInvalidated(ProtoId<GuideEntryPrototype>? id)
    {
        if (IsShutDown)
        {
            _pages.Invalidated -= OnLinksPagesInvalidated;
            return;
        }

        _linkIndex = null;
        if (id is not { } changed || changed.Id == WGGlossary.EntryId)
        {
            _glossaryTerms = null;
            Redraw();
            return;
        }

        if (CurrentEntry is { } entry && CurrentPage is { } page)
            FillLinksFooter(entry, page);
    }

    private void OnHoverPreviewsChanged(bool enabled)
    {
        if (IsShutDown)
        {
            _linksCfg.UnsubValueChanged(WGGuidebookSettingsCVars.HoverPreviews, OnHoverPreviewsChanged);
            return;
        }

        Redraw();
    }

    private void OnAutoLinksChanged(bool enabled)
    {
        if (IsShutDown)
        {
            _linksCfg.UnsubValueChanged(WGGuidebookSettingsCVars.AutoLinks, OnAutoLinksChanged);
            return;
        }

        Redraw();
    }

    private void OnLinksPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _entityGuides = null;
    }

    private void DropLinksSubscriptions()
    {
        _pages.Invalidated -= OnLinksPagesInvalidated;
        _linksCfg.UnsubValueChanged(WGGuidebookSettingsCVars.HoverPreviews, OnHoverPreviewsChanged);
        _linksCfg.UnsubValueChanged(WGGuidebookSettingsCVars.AutoLinks, OnAutoLinksChanged);
        _proto.PrototypesReloaded -= OnLinksPrototypesReloaded;
    }
}
