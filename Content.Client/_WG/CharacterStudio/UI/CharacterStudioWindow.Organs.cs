using System.Linq;
using System.Numerics;
using Content.Client._Common.Consent;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Genitals;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Body.Part;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Random;

namespace Content.Client._WG.CharacterStudio.UI;

// The organs, in the Build room under Abilities: those picked, then a line for each other one by group, only what fits the
// part picked if there is one. On the canvas each part one can go in has a pin, which is clicked to list what fits there and
// dragged to move the organ in it.
public sealed partial class CharacterStudioWindow
{
    /// <summary>How near the cursor a part's pin has to be, in pixels.</summary>
    private const float OrganRange = 4;

    private const int OrganIconSize = 14;

    /// <summary>The room an icon takes in front of a line.</summary>
    private const int OrganIconWidth = 24;

    private static readonly Color OrganEmpty = Color.White.WithAlpha(0.5f);
    private static readonly Color OrganFits = Color.FromHex("#7CD67C");
    private static readonly Color OrganWarning = Color.FromHex("#E5786D");

    /// <summary>The tint of an adult organ's card and text.</summary>
    private static readonly Color OrganAdult = Color.FromHex("#C58CFF");

    /// <summary>The server switches adult organs need, as <see cref="InnateOrganRules.AdultEnabled"/> reads them.</summary>
    private static readonly CVarDef<bool>[] AdultFlags =
    {
        WolfgateCVars.IntimacyNsfwEnabled,
        WolfgateCVars.AnatomyEnabled,
        WolfgateCVars.IntimacyEnabled,
    };

    /// <summary>Where the pins of a species' body go on its 32 pixel frame, seen from the south.</summary>
    private static readonly Dictionary<WGAugmentSlot, Vector2> SpeciesPins = new()
    {
        [WGAugmentSlot.Head] = new Vector2(16, 7),
        [WGAugmentSlot.Chest] = new Vector2(16, 15),
        [WGAugmentSlot.LeftArm] = new Vector2(21, 14),
        [WGAugmentSlot.RightArm] = new Vector2(11, 14),
        [WGAugmentSlot.LeftHand] = new Vector2(22, 19),
        [WGAugmentSlot.RightHand] = new Vector2(10, 19),
        [WGAugmentSlot.LeftLeg] = new Vector2(18, 24),
        [WGAugmentSlot.RightLeg] = new Vector2(14, 24),
        [WGAugmentSlot.LeftFoot] = new Vector2(19, 29),
        [WGAugmentSlot.RightFoot] = new Vector2(13, 29),
        [WGAugmentSlot.Tail] = new Vector2(16, 20),
        [WGAugmentSlot.Segment] = new Vector2(16, 27),
    };

    private Control _organPanel = default!;
    private BoxContainer _organSummary = default!;
    private BoxContainer _organList = default!;
    private LineEdit _organSearch = default!;

    /// <summary>The groups whose organs are listed. A search lists those of every group.</summary>
    private readonly HashSet<WGOrganGroup> _organGroups = new();

    /// <summary>The organ whose description is shown, or null for none.</summary>
    private string? _organOpen;

    /// <summary>The body as the organ rules see it, or null without a character.</summary>
    private InnateOrganBody? _organBody;

    /// <summary>The part of the custom body at each place.</summary>
    private Dictionary<WGAugmentPlace, int> _organParts = new();

    /// <summary>The part whose organs are listed, or null for all.</summary>
    private WGAugmentPlace? _organFilter;

    /// <summary>The layer that the list last followed.</summary>
    private StudioPick _organsOf = StudioPick.Body;

    /// <summary>Whether what is listed goes by the part picked, rather than by a place or all of them that were asked for.</summary>
    private bool _organsFollow = true;

    /// <summary>The place a drag started on and the option of the organ it moves, if there was one.</summary>
    private (WGAugmentPlace From, string? Option)? _organGrab;

    private InnateOrganRules.Limits OrganLimits => InnateOrganRules.Limits.Of(_cfg);

    /// <summary>
    /// Whether adult organs are listed: the server has private interactions, the player turned them on and the character is
    /// adult. Ones picked before stay picked while they aren't.
    /// </summary>
    private bool ShowAdultOrgans => _organBody is { Adult: true }
        && InnateOrganRules.AdultEnabled(_cfg)
        && _entMan.System<ClientGenitalConsentSystem>().ViewerHasMaster()
        && IoCManager.Resolve<IClientConsentManager>().GetConsentSettings().Toggles.TryGetValue("WGIntimacy", out var state)
        && state == "on";

    /// <summary>The picked organs, without adult ones while those aren't listed.</summary>
    private IEnumerable<WGOrganPick> ShownOrgans()
    {
        var adult = ShowAdultOrgans;
        return _doc.Organs.Where(pick => adult || !_proto.TryIndex(pick.Option, out var option) || !option.Adult);
    }

    private void WatchAdultFlags()
    {
        foreach (var flag in AdultFlags)
            _cfg.OnValueChanged(flag, OnAdultFlag);
    }

    private void UnwatchAdultFlags()
    {
        foreach (var flag in AdultFlags)
            _cfg.UnsubValueChanged(flag, OnAdultFlag);
    }

    /// <summary>The server turned adult content on or off: lists the organs and their problems again.</summary>
    private void OnAdultFlag(bool enabled)
    {
        _organGrab = null;
        UpdateErrors();
        FillOrgans();
    }

    private void BuildOrganPanel()
    {
        _organSummary = Column();
        _organList = Column();
        _organSearch = new LineEdit { Name = "OrganSearch", PlaceHolder = Loc.GetString("wg-organ-search"), HorizontalExpand = true };
        _organSearch.OnTextChanged += _ =>
        {
            FillOrgans();
            RefreshFolds();
        };
        _organPanel = Column(Mark("organs", Column(Heading("wg-studio-tool-organs"), _organSummary)), _organList);
    }

    /// <summary>
    /// Lists what fits the part picked, or everything without one, until something else is asked for. An edit can give the
    /// part another place, or none.
    /// </summary>
    private void FollowPick()
    {
        if (_organsOf != _pick)
        {
            _organsOf = _pick;
            _organsFollow = true;
        }

        if (_organsFollow)
            _organFilter = PickedPlace;
    }

    /// <summary>The place that the part picked has among those that hold organs, if any.</summary>
    private WGAugmentPlace? PickedPlace
    {
        get
        {
            WGAugmentPlace? found = null;
            foreach (var (place, part) in _organParts)
            {
                if (PickedPart != null && part == _pick.Id)
                    found = place;
            }

            return found;
        }
    }

    /// <summary>Reads the body again, and lists what is wrong with the organs picked for it with the other tasks.</summary>
    private void CheckOrgans()
    {
        _organParts = _doc.Body is { } rig ? WGAugmentLayout.Parts(rig) : new Dictionary<WGAugmentPlace, int>();
        // While the body worn is loading, or can't be opened, the character keeps its hash and its parts aren't known.
        var profile = _doc.Body == null && _loading == null && _unread == null ? _character?.WithBodyRig(null) : _character;
        _organBody = profile == null ? null : InnateOrganBody.Of(profile, _proto, _factory, _doc.Body);
        if (_organFilter is { } filter && _organBody?.HasPlace(filter) != true)
            _organFilter = null;

        foreach (var problem in OrganProblems())
        {
            _taskList.Add(new StudioTask(string.Empty, false, Mode: StudioMode.Organs, Text: problem));
        }
    }

    /// <summary>What would keep a picked organ out of the body, or from working in it.</summary>
    private List<string> OrganProblems()
    {
        var problems = new List<string>();
        if (_organBody is not { } body)
            return problems;

        var adult = ShowAdultOrgans;
        foreach (var pick in _doc.Organs)
        {
            if (!_proto.TryIndex(pick.Option, out var option) || option.Adult && !adult)
                continue;

            var name = Loc.GetString(option.Name);
            if (InnateOrganRules.Refusal(option, body) is { } reason)
                problems.Add(Loc.GetString("wg-organ-task", ("organ", name), ("reason", Loc.GetString(reason))));
            else if (!InnateOrganRules.Fits(option, pick.Host, body))
                problems.Add(Loc.GetString("wg-organ-task", ("organ", name), ("reason", Loc.GetString("wg-organ-task-host"))));
            else if (option.NeedsWings && !body.Wings)
                problems.Add(Loc.GetString("wg-organ-task", ("organ", name), ("reason", Loc.GetString("wg-organ-task-wings"))));
            else if (!InnateOrganRules.HasTailFor(option, pick.Host, body))
                problems.Add(Loc.GetString("wg-organ-task", ("organ", name), ("reason", Loc.GetString("wg-organ-task-tail"))));
        }

        var limits = OrganLimits;
        if (InnateOrganRules.Spent(_doc.Organs, limits.MaxRefund, _proto) > limits.Budget)
            problems.Add(Loc.GetString("wg-organ-task-points"));

        if (InnateOrganRules.CountActive(_doc.Organs, _proto) > limits.MaxActive)
            problems.Add(Loc.GetString("wg-organ-task-active", ("max", limits.MaxActive)));

        if (adult && InnateOrganRules.CountAdult(_doc.Organs, _proto) > limits.MaxAdult)
            problems.Add(Loc.GetString("wg-organ-task-adult", ("max", limits.MaxAdult)));

        return problems;
    }

    private List<BodyRigStat>? OrganStats()
    {
        return _character == null ? null : InnateOrganStats.Of(_character.WithInnateOrgans(_doc.Organs), _proto, true);
    }

    /// <summary>Lists the organs again, while they are what is worked on.</summary>
    private void FillOrgans()
    {
        if (_mode != StudioMode.Organs)
            return;

        FollowPick();
        FillOrganSummary();
        _organList.RemoveAllChildren();
        if (_organBody is not { } body)
            return;

        var adult = ShowAdultOrgans;
        var words = _organSearch.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var picked = new List<Control>();
        var groups = new SortedDictionary<WGOrganGroup, List<WGOrganOptionPrototype>>();
        foreach (var option in _proto.EnumeratePrototypes<WGOrganOptionPrototype>().OrderBy(option => option.Group).ThenBy(option => option.Order))
        {
            if (option.Adult && !adult)
                continue;

            if (_doc.Organs.FirstOrDefault(pick => pick.Option == option.ID) is { } pick)
            {
                picked.Add(OrganCard(option, pick, body));
                continue;
            }

            if (IsForOthers(option, body)
                || _organFilter is { } filter && !InnateOrganRules.Fits(option, filter, body)
                || !MatchesSearch(option, words))
                continue;

            if (!groups.TryGetValue(option.Group, out var options))
                groups[option.Group] = options = new List<WGOrganOptionPrototype>();

            options.Add(option);
        }

        if (picked.Count > 0)
        {
            _organList.AddChild(Heading("wg-organ-picked"));
            foreach (var card in picked)
            {
                _organList.AddChild(card);
            }
        }

        // What was asked for is shown, whichever group it is in.
        var asked = words.Length > 0 || _organFilter != null;
        foreach (var (group, options) in groups)
        {
            var open = asked || _organGroups.Contains(group);
            _organList.AddChild(GroupHeader(group, options.Count, open, asked));
            if (!open)
                continue;

            if (group == WGOrganGroup.Adult)
                AddIndented(Text(Loc.GetString("wg-organ-adult-count", ("count", InnateOrganRules.CountAdult(_doc.Organs, _proto)), ("max", OrganLimits.MaxAdult))));

            foreach (var option in options)
            {
                AddIndented(OrganCard(option, null, body));
            }
        }

        if (groups.Count == 0)
            _organList.AddChild(Text(Loc.GetString("wg-organ-search-none")));

        // Under a group, set in as far as the group's name.
        void AddIndented(Control control)
        {
            control.Margin = new Thickness(OrganIconWidth, 0, 0, 0);
            _organList.AddChild(control);
        }
    }

    /// <summary>Whether an organ's name, description or limit has every word.</summary>
    private static bool MatchesSearch(WGOrganOptionPrototype option, string[] words)
    {
        if (words.Length == 0)
            return true;

        var text = $"{Loc.GetString(option.Name)} {Loc.GetString(option.Description)} {(option.Limit is { } limit ? Loc.GetString(limit) : null)}";
        return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A group's name and how many organs it has, which opens or closes it.</summary>
    private Control GroupHeader(WGOrganGroup group, int count, bool open, bool held)
    {
        var color = group == WGOrganGroup.Adult ? OrganAdult : (Color?) null;
        var button = Line($"OrganGroup{group}", open ? "chevron-down" : "chevron-right", color,
            new Label
            {
                Text = Loc.GetString("wg-organ-group-count", ("group", Loc.GetString($"wg-organ-group-{group.ToString().ToLowerInvariant()}")), ("count", count)),
                HorizontalExpand = true,
                ClipText = true,
                FontColorOverride = color,
            });
        button.Disabled = held;
        button.OnPressed += _ =>
        {
            if (!_organGroups.Remove(group))
                _organGroups.Add(group);

            FillOrgans();
        };
        return button;
    }

    /// <summary>Opens or closes every group.</summary>
    public void OpenOrganGroups(bool open)
    {
        _organGroups.Clear();
        if (open)
            _organGroups.UnionWith(Enum.GetValues<WGOrganGroup>());

        FillOrgans();
    }

    /// <summary>A button as wide as the list, with an icon in front.</summary>
    private static ContainerButton Line(string name, string icon, Color? color, params Control[] content)
    {
        var glyph = WGFontAwesome.Label(icon, OrganIconSize);
        glyph.MinWidth = OrganIconWidth;
        glyph.FontColorOverride = color;
        var row = Row(glyph);
        foreach (var child in content)
        {
            row.AddChild(child);
        }

        return new ContainerButton { Name = name, HorizontalExpand = true, StyleClasses = { ContainerButton.StyleClassButton }, Children = { row } };
    }

    /// <summary>
    /// Whether an organ is only for flesh or only for a synthetic and the body is the other, or replaces one that this
    /// kind of chassis isn't built with.
    /// </summary>
    private static bool IsForOthers(WGOrganOptionPrototype option, InnateOrganBody body)
    {
        return !option.Biotypes.Contains(body.Biotype)
               || body.Biotype == WGBiotype.Synthetic && !InnateOrganRules.IsAdded(option.Slot) && !body.HasOrgan(option.Slot);
    }

    private void FillOrganSummary()
    {
        _organSummary.RemoveAllChildren();
        var limits = OrganLimits;
        var left = limits.Budget - InnateOrganRules.Spent(_doc.Organs, limits.MaxRefund, _proto);
        var points = new Label
        {
            Name = "OrganPoints",
            Text = Loc.GetString("wg-organ-points", ("left", left), ("active", InnateOrganRules.CountActive(_doc.Organs, _proto)), ("max", limits.MaxActive)),
            ToolTip = Loc.GetString("wg-organ-points-tooltip", ("budget", limits.Budget), ("refund", limits.MaxRefund)),
            MouseFilter = MouseFilterMode.Pass,
            HorizontalExpand = true,
        };
        if (left < 0)
            points.AddStyleClass("Danger");

        var random = TextButton("wg-organ-random", ScatterOrgans);
        Allow(random, Loc.GetString("wg-organ-random-tooltip"), !ShownOrgans().Any() ? Loc.GetString("wg-organ-random-none") : null);
        _organSummary.AddChild(Row(points, random));
        if (_organFilter is { } filter)
        {
            _organSummary.AddChild(Row(
                new Label { Text = Loc.GetString("wg-organ-filter", ("part", PlaceName(filter))), HorizontalExpand = true, ClipText = true },
                TextButton("wg-organ-filter-clear", () => FilterOrgans(null))));
        }

        foreach (var problem in OrganProblems())
        {
            _organSummary.AddChild(Text(problem, true));
        }
    }

    /// <summary>An organ on one line, with the rest under it while it is open. A picked one always has what can be chosen about it.</summary>
    private Control OrganCard(WGOrganOptionPrototype option, WGOrganPick? pick, InnateOrganBody body)
    {
        var open = _organOpen == option.ID;
        var host = pick?.Host ?? BestHost(option, body);
        var cost = InnateOrganRules.Cost(option, host ?? option.Home);
        var reason = pick == null ? OrganReason(option, host, body) : null;
        var toggle = new Button
        {
            Name = $"Organ{option.ID}",
            Text = Loc.GetString(pick != null ? "wg-organ-remove" : "wg-organ-add"),
            ToolTip = reason,
            Disabled = reason != null,
        };
        toggle.OnPressed += _ =>
        {
            if (pick != null)
                RemoveOrgan(option.ID);
            else if (host is { } place)
                AddOrgan(option.ID, place);
        };

        var color = option.Adult ? OrganAdult : (Color?) null;
        var content = new List<Control> { new Label { Text = Loc.GetString(option.Name), HorizontalExpand = true, ClipText = true, FontColorOverride = color } };
        var about = Loc.GetString(option.Description);
        if (option.Limit is { } drawback)
        {
            about += "\n\n" + Loc.GetString(drawback);
            var more = WGFontAwesome.Label("circle-info", OrganIconSize);
            more.Name = $"Limit{option.ID}";
            content.Add(more);
        }

        content.Add(new Label { Text = Loc.GetString("wg-organ-cost", ("cost", cost)) });
        var line = Line($"More{option.ID}", option.Icon, color, content.ToArray());
        line.ToolTip = about;
        line.OnPressed += _ =>
        {
            _organOpen = open ? null : option.ID;
            FillOrgans();
        };

        var card = Column(Row(line, toggle));
        if (open)
        {
            card.AddChild(Text(Loc.GetString(option.Description)));
            if (option.Limit is { } limit)
                card.AddChild(Text(Loc.GetString(limit)));

            if (reason != null)
                card.AddChild(Text(reason, true));
        }
        else if (pick == null)
        {
            return card;
        }

        if (pick != null)
            AddOrganControls(card, option, pick, body);

        var panel = Card(card);
        if (option.Adult)
            panel.ModulateSelfOverride = OrganAdult;

        return panel;
    }

    /// <summary>Where a picked organ goes, how it is used there and what else can be chosen about it.</summary>
    private void AddOrganControls(BoxContainer card, WGOrganOptionPrototype option, WGOrganPick pick, InnateOrganBody body)
    {
        if (InnateOrganRules.HostsFor(option, body) is { } hosts && (hosts.Count > 1 || !hosts.Contains(pick.Host)))
        {
            // One whose part is gone stays shown there until it is moved.
            if (!hosts.Contains(pick.Host))
                hosts.Insert(0, pick.Host);

            var button = new OptionButton { Name = $"Host{option.ID}" };
            for (var i = 0; i < hosts.Count; i++)
            {
                var extra = InnateOrganRules.Cost(option, hosts[i]) - option.Cost;
                button.AddItem(extra > 0 ? Loc.GetString("wg-organ-host-cost", ("part", PlaceName(hosts[i])), ("cost", extra)) : PlaceName(hosts[i]), i);
            }

            button.SelectId(hosts.IndexOf(pick.Host));
            button.OnItemSelected += args => MoveOrgan(option.ID, hosts[args.Id]);
            card.AddChild(Field("wg-organ-host", button));
        }

        if (option.Delivery == WGOrganDelivery.Strike)
        {
            var strike = InnateOrganRules.StrikeOf(InnateOrganRules.PartType(pick.Host), body.DrawnTail);
            card.AddChild(Text(Loc.GetString($"wg-organ-strike-{strike.ToString().ToLowerInvariant()}")));
        }

        if (option.Delivery == WGOrganDelivery.Dose)
        {
            var dose = InnateOrganRules.StrikeOf(InnateOrganRules.PartType(pick.Host), body.DrawnTail);
            card.AddChild(Text(Loc.GetString($"wg-organ-dose-{dose.ToString().ToLowerInvariant()}")));
        }

        if (option.Vital && InnateOrganRules.PartType(pick.Host) is not (BodyPartType.Torso or BodyPartType.Head))
            card.AddChild(Text(Loc.GetString("wg-organ-vital", ("part", PlaceName(pick.Host))), true));

        foreach (var setting in option.Settings)
        {
            if (setting.Options.Count < 2)
                continue;

            var button = new OptionButton();
            for (var i = 0; i < setting.Options.Count; i++)
            {
                button.AddItem(Loc.GetString($"wg-organ-setting-{setting.Id}-{setting.Options[i]}"), i);
            }

            button.SelectId(Math.Max(0, setting.Options.IndexOf(pick.Settings.GetValueOrDefault(setting.Id) ?? string.Empty)));
            button.OnItemSelected += args => EditOrgans(organs => organs.ConvertAll(organ =>
                organ.Option == option.ID ? organ.With(setting.Id, setting.Options[args.Id]) : organ));
            card.AddChild(Field($"wg-organ-setting-{setting.Id}", button));
        }
    }

    /// <summary>The part a new organ goes in: the one listed, else its home, else the first that takes it.</summary>
    private WGAugmentPlace? BestHost(WGOrganOptionPrototype option, InnateOrganBody body)
    {
        if (_organFilter is { } filter && InnateOrganRules.Fits(option, filter, body))
            return filter;

        return InnateOrganRules.HostsFor(option, body) is { Count: > 0 } hosts ? hosts[0]
            : InnateOrganRules.Fits(option, option.Home, body) ? option.Home
            : null;
    }

    /// <summary>Why an organ can't be added, or null when it can.</summary>
    private string? OrganReason(WGOrganOptionPrototype option, WGAugmentPlace? host, InnateOrganBody body)
    {
        if (InnateOrganRules.Refusal(option, body) is { } refusal)
            return Loc.GetString(refusal);

        foreach (var pick in _doc.Organs)
        {
            if (_proto.TryIndex(pick.Option, out var other) && InnateOrganRules.Conflicts(option, other))
                return Loc.GetString("wg-organ-reason-conflict", ("other", Loc.GetString(other.Name)));
        }

        if (host is not { } place)
            return Loc.GetString("wg-organ-reason-host");

        var limits = OrganLimits;
        if (option.Active && InnateOrganRules.CountActive(_doc.Organs, _proto) >= limits.MaxActive)
            return Loc.GetString("wg-organ-reason-active");

        if (option.Adult && InnateOrganRules.CountAdult(_doc.Organs, _proto) >= limits.MaxAdult)
            return Loc.GetString("wg-organ-reason-adult-limit");

        var after = _doc.Organs.Append(new WGOrganPick(option.ID, place));
        return InnateOrganRules.Cost(option, place) > 0 && InnateOrganRules.Spent(after, limits.MaxRefund, _proto) > limits.Budget
            ? Loc.GetString("wg-organ-reason-points")
            : null;
    }

    private void EditOrgans(Func<List<WGOrganPick>, List<WGOrganPick>> edit)
    {
        if (_filling)
            return;

        EndStroke();
        _doc.SetOrgans(edit(_doc.Organs.ToList()));
        AfterEdit();
    }

    public void AddOrgan(string option, WGAugmentPlace host)
    {
        var settings = _proto.Index<WGOrganOptionPrototype>(option).Settings.ToDictionary(setting => setting.Id, setting => setting.Options[0]);
        EditOrgans(organs => organs.Append(new WGOrganPick(option, host, settings)).ToList());
    }

    public void RemoveOrgan(string option)
    {
        EditOrgans(organs => organs.Where(organ => organ.Option != option).ToList());
    }

    public void MoveOrgan(string option, WGAugmentPlace host)
    {
        EditOrgans(organs => organs.ConvertAll(organ => organ.Option == option ? organ.At(host) : organ));
    }

    /// <summary>Puts each picked organ in a random part that takes it, as far as the points go.</summary>
    public void ScatterOrgans()
    {
        if (_organBody is not { } body)
            return;

        var random = new RobustRandom();
        var limits = OrganLimits;
        EditOrgans(organs =>
        {
            for (var i = 0; i < organs.Count; i++)
            {
                var pick = organs[i];
                if (!_proto.TryIndex(pick.Option, out var option) || InnateOrganRules.HostsFor(option, body) is not { } hosts)
                    continue;

                hosts.RemoveAll(host =>
                {
                    var moved = organs.ToList();
                    moved[i] = pick.At(host);
                    return InnateOrganRules.Spent(moved, limits.MaxRefund, _proto) > limits.Budget;
                });
                if (hosts.Count > 0)
                    organs[i] = pick.At(random.Pick(hosts));
            }

            return organs;
        });
    }

    /// <summary>Lists only what fits a part, or everything.</summary>
    private void FilterOrgans(WGAugmentPlace? place)
    {
        _organFilter = place;
        // Set before the list is filled, which would go by the part picked otherwise.
        _organsOf = _pick;
        _organsFollow = place != null && place == PickedPlace;
        FillOrgans();
    }

    /// <summary>What a part is called: on a custom body as its player named it.</summary>
    private string PlaceName(WGAugmentPlace place)
    {
        if (_organParts.TryGetValue(place, out var part) && _doc.Body is { } body && part < body.Parts.Count)
            return PartName(part);

        return Loc.GetString($"wg-organ-place-{place.Slot.ToString().ToLowerInvariant()}");
    }

    /// <summary>Text that wraps, already localized.</summary>
    private static RichTextLabel Text(string text, bool warning = false)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(text, warning ? OrganWarning : null);
        return label;
    }

    /// <summary>Where a part's pin is on the canvas, or null where the part shows nothing in this facing.</summary>
    private Vector2? OrganPin(WGAugmentPlace place)
    {
        if (_doc.Body != null)
            return _organParts.TryGetValue(place, out var part) && part < _centres.Count && _centres[part] is { } centre ? FromBody(centre) : null;

        if (!SpeciesPins.TryGetValue(place.Slot, out var pin))
            return null;

        const float middle = BodyRigRules.FrameSize / 2f;
        var side = pin.X - middle;
        pin.X = Directions[Facing] switch
        {
            Direction.North => middle - side,
            // From the side a limb is over its pair, so their pins only lie next to each other.
            Direction.East => middle - MathF.Sign(side) * 2,
            Direction.West => middle + MathF.Sign(side) * 2,
            _ => pin.X,
        };
        return pin + new Vector2(Art.Size - BodyRigRules.FrameSize, Art.Size - BodyRigRules.FrameSize) / 2;
    }

    /// <summary>A pin on each part that can hold an organ, filled where one is. While one is dragged, those that take it stand out.</summary>
    private void DrawOrgans(DrawingHandleScreen handle, float cell)
    {
        if (_organBody is not { Places: { } places } body)
            return;

        var dragged = _organGrab?.Option is { } id && _proto.TryIndex<WGOrganOptionPrototype>(id, out var option) ? option : null;
        var radius = MathF.Max(4, cell / 2);
        var shown = ShownOrgans().ToList();
        foreach (var place in places)
        {
            if (body.Blocked.Contains(place) || OrganPin(place) is not { } pin)
                continue;

            var holds = shown.Any(organ => organ.Host == place && (dragged == null || organ.Option != dragged.ID));
            handle.DrawCircle(pin * cell, radius + 1, Color.Black.WithAlpha(0.6f), false);
            if (holds)
                handle.DrawCircle(pin * cell, radius, PinColour);

            var ring = place == _organFilter ? PinPicked : dragged != null && InnateOrganRules.Fits(dragged, place, body) ? OrganFits : OrganEmpty;
            handle.DrawCircle(pin * cell, radius, ring, false);
        }

        if (dragged != null && _organGrab is { } grab && OrganPin(grab.From) is { } from)
            handle.DrawCircle((from + _dragged) * cell, radius, PinPicked);
    }

    /// <summary>The part whose pin is nearest a pixel, among those that pass.</summary>
    private WGAugmentPlace? OrganPlaceAt(Vector2i pixel, Func<WGAugmentPlace, bool> pass)
    {
        WGAugmentPlace? nearest = null;
        var best = OrganRange;
        foreach (var place in _organBody?.Places ?? new List<WGAugmentPlace>())
        {
            if (_organBody!.Blocked.Contains(place) || !pass(place) || OrganPin(place) is not { } pin)
                continue;

            var distance = (pin - new Vector2(pixel.X + 0.5f, pixel.Y + 0.5f)).Length();
            if (distance >= best)
                continue;

            best = distance;
            nearest = place;
        }

        return nearest;
    }

    private void GrabOrgan(Vector2i pixel)
    {
        _organGrab = OrganPlaceAt(pixel, _ => true) is { } place
            ? (place, ShownOrgans().LastOrDefault(organ => organ.Host == place)?.Option.Id)
            : null;
    }

    /// <summary>Ends a drag: an organ goes in the part it was let go on, and a click lists what fits the part.</summary>
    private void DropOrgan(Vector2i pixel, bool moved)
    {
        var grab = _organGrab;
        _organGrab = null;
        if (!moved)
        {
            var place = grab?.From == _organFilter ? null : grab?.From;
            // Let go of first, as picking a part ends the drag under way.
            _dragFrom = null;
            if (place is { } clicked && _organParts.TryGetValue(clicked, out var part))
                Pick(StudioPick.Part(part));

            FilterOrgans(place);
            return;
        }

        if (grab is not { Option: { } id } || _organBody is not { } body || !_proto.TryIndex<WGOrganOptionPrototype>(id, out var option))
            return;

        // Let go of first, as an edit ends the drag under way.
        _dragFrom = null;
        if (OrganPlaceAt(pixel, place => InnateOrganRules.Fits(option, place, body)) is { } onto && onto != grab.Value.From)
            MoveOrgan(id, onto);
    }
}
