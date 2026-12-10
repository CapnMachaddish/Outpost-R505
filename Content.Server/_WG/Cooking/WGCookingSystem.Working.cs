using System.Linq;
using Content.Shared._WG.Cooking;
using Content.Shared.Construction.NodeEntities;
using Content.Shared.Construction.Steps;
using Content.Shared.FixedPoint;
using Content.Shared.Kitchen;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cooking;

/// <summary>
/// Work by hand that isn't cutting: kneading, rolling and whisking on the board, and steeping the kettle. Each has a
/// minigame, each is a bonus only, and what it adds is care, which shows as a finer grade in what the thing becomes.
/// </summary>
public sealed partial class WGCookingSystem
{
    [Dependency] private SharedToolSystem _tool = default!;

    /// <summary>The tool quality a rolling pin has, and that a rolling step asks for.</summary>
    private const string Rolling = WGBoardTools.Rolling;

    /// <summary>The most seconds a perfect round of dunking takes off something steeping in the kettle.</summary>
    private const float SteepSpeedUp = 8f;

    private static readonly SoundSpecifier Knead = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg");
    private static readonly SoundSpecifier Whisk = new SoundPathSpecifier("/Audio/Items/soda_shake.ogg");

    private List<WGBoardWorkPrototype>? _boardWork;

    private void InitializeWorking()
    {
        SubscribeLocalEvent<WGPrepBoardComponent, WGPrepBoardWorkMessage>((ent, ref args) =>
        {
            if (TryGetEntity(args.Item, out var item))
                WorkItem(ent, item.Value, args.Actor, args.Work, args.Score);
        });
        SubscribeLocalEvent<WGHearthComponent, WGKettleSteepMessage>((ent, ref args) => Steep(ent, args.Actor, args.Score));
    }

    private bool Listed(EntityUid item, WGBoardWork work)
    {
        _boardWork ??= _proto.EnumeratePrototypes<WGBoardWorkPrototype>().OrderBy(w => w.ID).ToList();
        return _boardWork.Any(w => w.Work == work && Matches(item, w.Inputs, w.Tags));
    }

    /// <summary>An unbaked dish of poured ingredients alone, such as pancake batter: something to whisk.</summary>
    private bool IsBatter(EntityUid item)
    {
        return TryComp<WGRawDishComponent>(item, out var raw) && _proto.TryIndex<FoodRecipePrototype>(raw.Recipe, out var recipe)
               && recipe.IngredientsSolids.Count == 0;
    }

    /// <summary>What rolling an item out with a rolling pin makes of it, by its construction graph's rolling step.</summary>
    public EntProtoId? RollResult(EntityUid item)
    {
        if (!HasComp<Content.Server.Construction.Components.ConstructionComponent>(item)
            || _construction.GetCurrentGraph(item) is not { } graph
            || _construction.GetCurrentNode(item) is not { } node)
            return null;

        foreach (var edge in node.Edges)
        {
            if (edge.Steps.Count != 1 || edge.Steps[0] is not ToolConstructionGraphStep { Tool: Rolling }
                || !graph.Nodes.TryGetValue(edge.Target, out var target)
                || target.Entity is not StaticNodeEntity { Id: { } result }
                || result == MetaData(item).EntityPrototype?.ID)
                continue;
            return result;
        }

        return null;
    }

    /// <summary>The work an item on the board can still be given by hand.</summary>
    public List<WGBoardWork> WorksFor(EntityUid item)
    {
        var done = CompOrNull<WGCareComponent>(item)?.Worked;
        var works = new List<WGBoardWork>();
        if (Listed(item, WGBoardWork.Knead) && done?.Contains(WGBoardWork.Knead) != true)
            works.Add(WGBoardWork.Knead);
        if (RollResult(item) != null)
            works.Add(WGBoardWork.Roll);
        if ((Listed(item, WGBoardWork.Whisk) || IsBatter(item)) && done?.Contains(WGBoardWork.Whisk) != true)
            works.Add(WGBoardWork.Whisk);
        return works;
    }

    /// <summary>Kneads, rolls or whisks something on the board, as its minigame scored it.</summary>
    public bool WorkItem(Entity<WGPrepBoardComponent> board, EntityUid item, EntityUid user, WGBoardWork work, float score)
    {
        score = Score(score);
        var contents = _containers.GetContainer(board, WGPrepBoardComponent.Contents);
        if (!contents.Contains(item) || !WorksFor(item).Contains(work))
            return false;

        var name = Name(item);
        if (work == WGBoardWork.Roll)
        {
            if (!_hands.EnumerateHeld(user).Any(held => _tool.HasQuality(held, Rolling)))
            {
                _popup.PopupEntity(Loc.GetString("wg-work-need-pin"), board, user);
                return false;
            }

            // Rolled out, it is what its rolling makes, as fine and as cared for as it was, and the rolling on top.
            var care = CareOf(item);
            var worked = CompOrNull<WGCareComponent>(item)?.Worked.ToHashSet();
            item = Replace(item, RollResult(item)!.Value);
            AddCare(item, care);
            if (worked is { Count: > 0 })
                EnsureComp<WGCareComponent>(item).Worked.UnionWith(worked);
        }

        AddCare(item, score);
        if (work != WGBoardWork.Roll)
            EnsureComp<WGCareComponent>(item).Worked.Add(work);

        var key = work switch
        {
            WGBoardWork.Knead => "wg-work-knead",
            WGBoardWork.Roll => "wg-work-roll",
            _ => "wg-work-whisk",
        };
        _audio.PlayPvs(work == WGBoardWork.Whisk ? Whisk : Knead, board, AudioParams.Default.WithVolume(-6f));
        _popup.PopupEntity(Loc.GetString(key + (score >= 0.75f ? "-good" : score >= 0.4f ? "-fair" : "-poor"), ("item", name)), board, user);
        UpdateBoardUi(board);
        return true;
    }

    #region Steeping

    /// <summary>The kettle on a hearth's hob, if that is what sits there.</summary>
    private Entity<WGPotComponent>? KettleOn(EntityUid hearth)
    {
        return HobItem(hearth) is { } item && TryComp<WGPotComponent>(item, out var pot) && pot.Kettle ? (item, pot) : null;
    }

    /// <summary>Whether the kettle on the hob can be steeped now, or why not.</summary>
    public WGHearthMind SteepState(Entity<WGHearthComponent> hearth)
    {
        if (!Lit(hearth))
            return WGHearthMind.Cold;
        if (KettleOn(hearth) is not { } kettle || kettle.Comp.Jobs.Count == 0)
            return WGHearthMind.NothingCooking;
        return kettle.Comp.LastStir is { } last && _timing.CurTime - last < StirEvery ? WGHearthMind.TooSoon : WGHearthMind.Ready;
    }

    /// <summary>The drinks steeping in the kettle on the hob, by name.</summary>
    private List<string> SteepingIn(EntityUid hearth)
    {
        var names = new List<string>();
        if (KettleOn(hearth) is not { } kettle)
            return names;
        foreach (var job in kettle.Comp.Jobs)
        {
            if (_proto.TryIndex<WGBrewRecipePrototype>(job.Recipe, out var recipe) && _proto.TryIndex(recipe.Drink, out var drink))
                names.Add(drink.LocalizedName);
        }

        return names;
    }

    /// <summary>
    /// Steeps the kettle as the minigame scored it: what is steeping comes on faster, and steeped well enough the next
    /// brew comes out a quarter bigger, as a well-stirred pot's does.
    /// </summary>
    public bool Steep(Entity<WGHearthComponent> hearth, EntityUid user, float score)
    {
        score = Score(score);
        if (Refusal(SteepState(hearth), "wg-steep") is { } why || KettleOn(hearth) is not { } kettle)
        {
            _popup.PopupEntity(Loc.GetString(Refusal(SteepState(hearth), "wg-steep") ?? "wg-steep-nothing"), hearth, user);
            return false;
        }

        kettle.Comp.LastStir = _timing.CurTime;
        foreach (var job in kettle.Comp.Jobs)
        {
            if (_proto.TryIndex<WGBrewRecipePrototype>(job.Recipe, out var recipe))
                job.Left -= Hurry(recipe.Seconds, SteepSpeedUp, score);
        }
        kettle.Comp.Stirred += score;
        _audio.PlayPvs(Bubbles, hearth);
        _popup.PopupEntity(Loc.GetString(score >= 0.75f ? "wg-steep-good" : score >= 0.4f ? "wg-steep-fair" : "wg-steep-poor"),
            hearth, user, score >= 0.75f ? PopupType.Medium : PopupType.Small);
        UpdateHearthUi(hearth);
        return true;
    }

    #endregion
}
