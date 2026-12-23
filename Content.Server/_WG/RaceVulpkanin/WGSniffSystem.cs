using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server.Nutrition.Components;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.Fluids.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>
/// The Sniff verb on food, drink, open containers, puddles and dead bodies: one line about what is there, never a
/// name or an amount.
/// </summary>
public sealed partial class WGSniffSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRottingSystem _rotting = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private WGNoseSystem _nose = default!;

    /// <summary>The share of the contents a smell has to be before a nose picks it out.</summary>
    public const float FaintShare = 0.05f;

    private static readonly TimeSpan FreshBody = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RecentBody = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan OldBody = TimeSpan.FromMinutes(45);
    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/paw.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGNoseComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGNoseComponent, WGSniffDoAfterEvent>(OnSniffed);
    }

    private void OnGetVerbs(Entity<WGNoseComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !CanBeSniffed(args.Target))
            return;

        var target = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Act = () => StartSniff(ent, target),
            Text = Loc.GetString("wg-sniff-verb"),
            Message = Loc.GetString("wg-sniff-verb-message"),
            Icon = VerbIcon,
        });
    }

    /// <summary>Starts a sniff; the line comes when it ends.</summary>
    public bool StartSniff(Entity<WGNoseComponent> ent, EntityUid target)
    {
        // A closed container says so by itself.
        if (!_nose.CanSmell(ent) || !CanBeSniffed(target) || _openable.IsClosed(target, ent))
            return false;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.SniffDelay, new WGSniffDoAfterEvent(), ent, target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = false,
            }))
            return false;

        _nose.PlaySniff(ent);
        return true;
    }

    private void OnSniffed(Entity<WGNoseComponent> ent, ref WGSniffDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (!_nose.CanSmell(ent) || _openable.IsClosed(target, ent) || Read(target, out var harsh) is not { } line)
            return;

        _popup.PopupEntity(line, target, ent, PopupType.Medium);
        if (harsh)
            _nose.Numb(ent);
    }

    private bool CanBeSniffed(EntityUid target)
    {
        return HasComp<MobStateComponent>(target) ? _mobState.IsDead(target) : TryGetContents(target, out _);
    }

    /// <summary>The line a nose gets from something, and whether the smell burns.</summary>
    public string? Read(EntityUid target, out bool harsh)
    {
        harsh = false;
        if (HasComp<MobStateComponent>(target))
            return _mobState.IsDead(target) ? Loc.GetString(ReadBody(target)) : null;

        if (!TryGetContents(target, out var contents))
            return null;

        if (contents.Volume <= 0)
            return Loc.GetString("wg-sniff-empty");

        var line = ReadContents(contents, out harsh);
        return !harsh && ReadAge(target) is { } age ? Loc.GetString(age, ("line", line)) : line;
    }

    private string ReadBody(EntityUid body)
    {
        if (HasComp<RottingComponent>(body))
            return "wg-sniff-body-rotten";

        if (!TryComp<PerishableComponent>(body, out var perishable))
            return "wg-sniff-body-unsure";

        // Cold storage holds this back, so a kept body smells as it did when it went in.
        var dead = perishable.RotAccumulator;
        if (dead < FreshBody)
            return "wg-sniff-body-minutes";
        if (dead < RecentBody)
            return "wg-sniff-body-recent";
        return dead < OldBody ? "wg-sniff-body-half-hour" : "wg-sniff-body-hour";
    }

    /// <summary>How fresh food is, or null for something that doesn't go off.</summary>
    private string? ReadAge(EntityUid target)
    {
        if (_rotting.IsRotten(target))
            return "wg-sniff-age-rotten";

        if (TryComp<PerishableComponent>(target, out var perishable))
            return _rotting.PerishStage((target, perishable), SharedRottingSystem.MaxStages) > 1 ? "wg-sniff-age-turning" : "wg-sniff-age-fresh";

        if (!TryComp<WGMealComponent>(target, out var meal) || meal.NeverStale)
            return null;

        return WGMealSystem.Freshness(meal) >= 1f ? "wg-sniff-age-fresh" : "wg-sniff-age-turning";
    }

    private string ReadContents(Solution contents, out bool harsh)
    {
        harsh = false;
        var total = contents.Volume.Float();
        var smells = _prototypes.EnumeratePrototypes<WGSmellPrototype>().OrderBy(smell => smell.ID).ToList();
        var shares = new Dictionary<WGSmellPrototype, float>();
        foreach (var (reagent, quantity) in contents.GetReagentPrototypes(_prototypes))
        {
            if (SmellOf(smells, reagent) is { } smell)
                shares[smell] = shares.GetValueOrDefault(smell) + quantity.Float() / total;
        }

        WGSmellPrototype? main = null;
        var wrong = false;
        var covered = false;
        foreach (var (smell, share) in shares.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key.ID))
        {
            if (share < FaintShare)
                break;

            if (smell.Role == WGSmellRole.Harsh)
            {
                harsh = true;
                return Loc.GetString("wg-sniff-harsh", ("smell", Loc.GetString(smell.Line)));
            }

            if (smell.Role == WGSmellRole.Wrong)
            {
                wrong = true;
                continue;
            }

            covered |= smell.Role == WGSmellRole.Cover;
            main ??= smell;
        }

        if (wrong && !covered)
            return main == null ? Loc.GetString("wg-sniff-wrong") : Loc.GetString("wg-sniff-wrong-under", ("smell", Loc.GetString(main.Line)));

        return main == null ? Loc.GetString("wg-sniff-faint") : Loc.GetString("wg-sniff-line", ("smell", Loc.GetString(main.Line)));
    }

    private static WGSmellPrototype? SmellOf(List<WGSmellPrototype> smells, ReagentPrototype reagent)
    {
        return smells.FirstOrDefault(smell => smell.Reagents.Contains(reagent.ID))
               ?? smells.FirstOrDefault(smell => smell.Groups.Contains(reagent.Group))
               ?? (reagent.Flavor is { } flavor ? smells.FirstOrDefault(smell => smell.Flavors.Contains(flavor)) : null);
    }

    private bool TryGetContents(EntityUid target, [NotNullWhen(true)] out Solution? contents)
    {
        var name = CompOrNull<FoodComponent>(target)?.Solution
                   ?? CompOrNull<DrinkComponent>(target)?.Solution
                   ?? CompOrNull<PuddleComponent>(target)?.SolutionName;
        if (name != null && _solutions.TryGetSolution(target, name, out _, out contents))
            return true;

        return _solutions.TryGetDrainableSolution(target, out _, out contents);
    }
}
