using System.Linq;
using Content.Server._WG.Farming;
using Content.Server.Nutrition.Components;
using Content.Shared._WG.Cooking;
using Content.Shared._WG.Farming;
using Content.Shared.Kitchen;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cooking;

/// <summary>
/// Minding the hearth: its window shows what fries in the pan and bakes in the oven and hands things out, and its two
/// minigames, tending the oven's heat and flipping the pan, bring the food along faster and finer.
/// </summary>
public sealed partial class WGCookingSystem
{
    /// <summary>A tending counts once in this long.</summary>
    public static readonly TimeSpan TendEvery = TimeSpan.FromSeconds(20);

    /// <summary>A round of flipping counts once in this long.</summary>
    public static readonly TimeSpan FlipEvery = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The share of a job's whole time a perfect round of minding takes off it, up to that game's own most. A flat
    /// number of seconds all but finished a quick fry or a short steep in one round.
    /// </summary>
    private const float MindShare = 0.2f;

    /// <summary>The most seconds a perfect tending takes off something still baking.</summary>
    private const float TendSpeedUp = 10f;

    /// <summary>The most seconds a perfect round of flipping takes off something still frying.</summary>
    private const float FlipSpeedUp = 8f;

    /// <summary>How well food must be minded to come out finer: one good tending or round of flipping, or two fair ones.</summary>
    private const float MindedAt = 0.75f;

    /// <summary>The finest grade minding can bring food to; a finer one comes from finer ingredients.</summary>
    private const WGCropQuality MindedCap = WGCropQuality.Gold;

    private static readonly SoundSpecifier Stoke = new SoundPathSpecifier("/Audio/Effects/sizzle.ogg");

    private void InitializeMinding()
    {
        SubscribeLocalEvent<WGHearthComponent, BoundUIOpenedEvent>(OnHearthUiOpened);
        SubscribeLocalEvent<WGHearthComponent, WGHearthTakeMessage>(OnHearthTakeMessage);
        SubscribeLocalEvent<WGHearthComponent, WGOvenTendMessage>((ent, ref args) => Tend(ent, args.Actor, args.Score));
        SubscribeLocalEvent<WGHearthComponent, WGPanFlipMessage>((ent, ref args) => Flip(ent, args.Actor, args.Score));
    }

    private void OnHearthUiOpened(Entity<WGHearthComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is WGHearthUiKey)
            UpdateHearthUi(ent);
    }

    /// <summary>Opens the hearth's window for a player standing at it; a machine arm or anything out of reach gets none.</summary>
    private void ShowHearth(EntityUid hearth, EntityUid user)
    {
        if (HasComp<ActorComponent>(user) && _interaction.InRangeUnobstructed(user, hearth))
            _ui.OpenUi(hearth, WGHearthUiKey.Key, user);
    }

    /// <summary>The pan on a hearth's hob, if that is what sits there.</summary>
    private Entity<WGPanComponent>? PanOn(EntityUid hearth)
    {
        return HobItem(hearth) is { } item && TryComp<WGPanComponent>(item, out var pan) ? (item, pan) : null;
    }

    private IReadOnlyList<EntityUid> Frying(EntityUid hearth)
    {
        return PanOn(hearth) is { } pan ? _containers.GetContainer(pan, WGPanComponent.Contents).ContainedEntities : Array.Empty<EntityUid>();
    }

    private IReadOnlyList<EntityUid> Baking(EntityUid hearth)
    {
        return _containers.GetContainer(hearth, WGHearthComponent.Oven).ContainedEntities;
    }

    private void OnHearthTakeMessage(Entity<WGHearthComponent> ent, ref WGHearthTakeMessage args)
    {
        if (!TryGetEntity(args.Item, out var item) || !_containers.TryGetContainingContainer(item.Value, out var holder))
            return;

        // Only out of this hearth's own oven, or the pan on its hob.
        var mine = holder.Owner == ent.Owner && holder.ID == WGHearthComponent.Oven
                   || PanOn(ent) is { } pan && holder.Owner == pan.Owner && holder.ID == WGPanComponent.Contents;
        if (!mine)
            return;

        _containers.Remove(item.Value, holder);
        _hands.PickupOrDrop(args.Actor, item.Value);
        UpdateHearthUi(ent);
    }

    /// <summary>
    /// What an item on the heat becomes and after how many seconds, as <see cref="Cook"/> works it out; null if heat
    /// only warms and then burns it.
    /// </summary>
    /// <param name="waiting">It is a secret dish this hearth can't cook, so it takes no heat here.</param>
    private (float Seconds, string Result)? CookTarget(EntityUid hearth, EntityUid food, WGCookMethod method, out bool waiting)
    {
        waiting = false;
        if (TryComp<WGHeatingComponent>(food, out var state) && state.Done || MetaData(food).EntityPrototype?.ID == BurnedMess)
            return null;

        if (TryComp<WGRawDishComponent>(food, out var raw) && _proto.TryIndex<FoodRecipePrototype>(raw.Recipe, out var kitchen))
        {
            waiting = !CanCook(hearth, food);
            return (kitchen.CookTime * HearthTimeScale + RawDishTime, kitchen.Result);
        }

        if (HearthRecipe(food, method) is { } recipe)
            return (recipe.Seconds, recipe.Result);
        return HeatResult(hearth, food, method) is { } heated ? (heated.Seconds, heated.Result) : null;
    }

    /// <summary>Whether an item is still cooking toward something on this hearth.</summary>
    private bool StillCooking(EntityUid hearth, EntityUid food, WGCookMethod method)
    {
        return CookTarget(hearth, food, method, out var waiting) != null && !waiting;
    }

    /// <summary>Where one thing in the pan or the oven is, for the hearth window.</summary>
    private WGHeatItemView HeatView(Entity<WGHearthComponent> hearth, EntityUid food, WGCookMethod method, bool lit)
    {
        var state = CompOrNull<WGHeatingComponent>(food);
        var heat = state?.Heat ?? 0f;
        var perSecond = lit ? hearth.Comp.Heat : 0f;
        var minded = CareOf(food) >= MindedAt;
        var net = GetNetEntity(food);
        var name = Name(food);
        var proto = MetaData(food).EntityPrototype?.ID;

        if (proto == BurnedMess)
            return new WGHeatItemView(net, name, proto, null, WGHeatStage.Burned, 3f, 0f, false);

        // As in Cook, a garment with something in it takes no heat: it stays where it was.
        if (_cloth.Refusal(food) != null)
        {
            var dish = _cloth.DishOf(food);
            var cooked = Math.Clamp(heat / (dish?.Seconds ?? BurnAfter), 0f, 0.999f);
            return new WGHeatItemView(net, name, proto, dish?.Dish.Id, WGHeatStage.Paused, cooked, 0f, false);
        }

        if (CookTarget(hearth, food, method, out var waiting) is { } target)
        {
            var share = target.Seconds <= 0f ? 1f : Math.Clamp(heat / target.Seconds, 0f, 0.999f);
            return waiting
                ? new WGHeatItemView(net, name, proto, target.Result, WGHeatStage.Waiting, share, 0f, false)
                : new WGHeatItemView(net, name, proto, target.Result, WGHeatStage.Cooking, share,
                    target.Seconds <= 0f ? 0f : perSecond / target.Seconds, minded);
        }

        // Done, or never going to be anything else: it sits safe for a while, then smokes, then burns.
        if (!HasComp<FoodComponent>(food))
            return new WGHeatItemView(net, name, proto, null, WGHeatStage.Done, 1f, 0f, false);
        if (heat < SmokeAfter)
            return new WGHeatItemView(net, name, proto, null, WGHeatStage.Done, 1f + heat / SmokeAfter, perSecond / SmokeAfter, false);

        var smoked = Math.Clamp((heat - SmokeAfter) / (BurnAfter - SmokeAfter), 0f, 1f);
        return new WGHeatItemView(net, name, proto, null, WGHeatStage.Smoking, 2f + smoked, perSecond / (BurnAfter - SmokeAfter), false);
    }

    /// <summary>Whether the oven can be tended now, or why not.</summary>
    public WGHearthMind TendState(Entity<WGHearthComponent> hearth)
    {
        if (!Lit(hearth))
            return WGHearthMind.Cold;
        if (!Baking(hearth).Any(e => StillCooking(hearth, e, WGCookMethod.Bake)))
            return WGHearthMind.NothingCooking;
        return hearth.Comp.LastTend is { } last && _timing.CurTime - last < TendEvery ? WGHearthMind.TooSoon : WGHearthMind.Ready;
    }

    /// <summary>Whether the pan on the hob can be flipped now, or why not.</summary>
    public WGHearthMind FlipState(Entity<WGHearthComponent> hearth)
    {
        if (!Lit(hearth))
            return WGHearthMind.Cold;
        if (PanOn(hearth) is not { } pan || !Frying(hearth).Any(e => StillCooking(hearth, e, WGCookMethod.Fry)))
            return WGHearthMind.NothingCooking;
        return pan.Comp.LastFlip is { } last && _timing.CurTime - last < FlipEvery ? WGHearthMind.TooSoon : WGHearthMind.Ready;
    }

    /// <summary>Sends the hearth window what is frying and baking and how far along.</summary>
    private void UpdateHearthUi(Entity<WGHearthComponent> hearth)
    {
        if (!_ui.IsUiOpen(hearth.Owner, WGHearthUiKey.Key))
            return;

        var lit = Lit(hearth);
        var frying = Frying(hearth).Select(e => HeatView(hearth, e, WGCookMethod.Fry, lit)).ToList();
        var baking = Baking(hearth).Select(e => HeatView(hearth, e, WGCookMethod.Bake, lit)).ToList();
        _ui.SetUiState(hearth.Owner, WGHearthUiKey.Key, new WGHearthState(lit, PanOn(hearth) != null, frying, FlipState(hearth),
            hearth.Comp.OvenCapacity > 0, baking, TendState(hearth), KettleOn(hearth) != null, SteepingIn(hearth), SteepState(hearth),
            PotOn(hearth) != null, StewingIn(hearth), StirState(hearth)));
    }

    /// <summary>Keeps every open hearth window following what cooks.</summary>
    private void RefreshHearthWindows()
    {
        var query = EntityQueryEnumerator<WGHearthComponent>();
        while (query.MoveNext(out var uid, out var hearth))
            UpdateHearthUi((uid, hearth));
    }

    /// <summary>Why minding is refused, as a loc id under <paramref name="prefix"/>, or null if it may go ahead.</summary>
    private static string? Refusal(WGHearthMind state, string prefix)
    {
        return state switch
        {
            WGHearthMind.Cold => prefix + "-cold",
            WGHearthMind.NothingCooking => prefix + "-nothing",
            WGHearthMind.TooSoon => prefix + "-too-soon",
            _ => null,
        };
    }

    /// <summary>A minigame's score as the server takes it: 0 to 1, and nothing for a number that isn't one, which a clamp lets through.</summary>
    public static float Score(float score)
    {
        return float.IsNaN(score) ? 0f : Math.Clamp(score, 0f, 1f);
    }

    /// <summary>Seconds a round of minding takes off a job of a given length: a share of it, no more than the game's most, by the score.</summary>
    private static float Hurry(float seconds, float most, float score)
    {
        return Math.Min(most, seconds * MindShare) * score;
    }

    /// <summary>Brings on everything still cooking among the items by a minigame's score, each by its own length.</summary>
    private void Mind(EntityUid hearth, IReadOnlyList<EntityUid> items, WGCookMethod method, float most, float score)
    {
        foreach (var food in items)
        {
            if (CookTarget(hearth, food, method, out var waiting) is not { } target || waiting)
                continue;

            EnsureComp<WGHeatingComponent>(food).Heat += Hurry(target.Seconds, most, score);
            AddCare(food, score);
        }
    }

    /// <summary>The pot on a hearth's hob, if a pot and not a kettle sits there.</summary>
    private Entity<WGPotComponent>? PotOn(EntityUid hearth)
    {
        return HobItem(hearth) is { } item && TryComp<WGPotComponent>(item, out var pot) && !pot.Kettle ? (item, pot) : null;
    }

    /// <summary>Whether the pot on the hob can be stirred now, or why not.</summary>
    public WGHearthMind StirState(Entity<WGHearthComponent> hearth)
    {
        if (!Lit(hearth))
            return WGHearthMind.Cold;
        if (PotOn(hearth) is not { } pot)
            return WGHearthMind.NothingCooking;
        return StirBlocked(pot) switch
        {
            null => WGHearthMind.Ready,
            "wg-stir-too-soon" => WGHearthMind.TooSoon,
            _ => WGHearthMind.NothingCooking,
        };
    }

    /// <summary>What is in the pot on the hob, by name: each soup on its way, and each ingredient waiting for the rest of its stew.</summary>
    private List<string> StewingIn(EntityUid hearth)
    {
        var names = new List<string>();
        if (PotOn(hearth) is not { } pot)
            return names;
        foreach (var job in pot.Comp.Jobs)
        {
            if (_proto.TryIndex<WGStewRecipePrototype>(job.Recipe, out var recipe) && _proto.TryIndex<Content.Shared.Chemistry.Reagent.ReagentPrototype>(recipe.Soup, out var soup))
                names.Add(soup.LocalizedName);
            else if (job.Recipe.Length == 0 && _proto.TryIndex<EntityPrototype>(job.Ingredient, out var waiting))
                names.Add(Loc.GetString("wg-hearth-pot-waiting", ("item", waiting.Name)));
        }

        return names;
    }

    /// <summary>Tends the oven as the minigame scored it: everything still baking bakes on faster, and comes out finer if tended well.</summary>
    public bool Tend(Entity<WGHearthComponent> hearth, EntityUid user, float score)
    {
        score = Score(score);
        if (Refusal(TendState(hearth), "wg-oven-tend") is { } why)
        {
            _popup.PopupEntity(Loc.GetString(why), hearth, user);
            return false;
        }

        hearth.Comp.LastTend = _timing.CurTime;
        Mind(hearth, Baking(hearth), WGCookMethod.Bake, TendSpeedUp, score);
        _audio.PlayPvs(Stoke, hearth, AudioParams.Default.WithVolume(-6f));
        _popup.PopupEntity(Loc.GetString(score >= 0.75f ? "wg-oven-tend-good" : score >= 0.4f ? "wg-oven-tend-fair" : "wg-oven-tend-poor"),
            hearth, user, score >= 0.75f ? PopupType.Medium : PopupType.Small);
        UpdateHearthUi(hearth);
        return true;
    }

    /// <summary>Flips the pan as the minigame scored it: everything still frying fries on faster, and comes out finer if flipped well.</summary>
    public bool Flip(Entity<WGHearthComponent> hearth, EntityUid user, float score)
    {
        score = Score(score);
        if (Refusal(FlipState(hearth), "wg-pan-flip") is { } why || PanOn(hearth) is not { } pan)
        {
            _popup.PopupEntity(Loc.GetString(Refusal(FlipState(hearth), "wg-pan-flip") ?? "wg-pan-flip-nothing"), hearth, user);
            return false;
        }

        pan.Comp.LastFlip = _timing.CurTime;
        Mind(hearth, Frying(hearth), WGCookMethod.Fry, FlipSpeedUp, score);
        _audio.PlayPvs(Sizzle, hearth);
        _popup.PopupEntity(Loc.GetString(score >= 0.75f ? "wg-pan-flip-good" : score >= 0.4f ? "wg-pan-flip-fair" : "wg-pan-flip-poor"),
            hearth, user, score >= 0.75f ? PopupType.Medium : PopupType.Small);
        UpdateHearthUi(hearth);
        return true;
    }

    #region For a cook with no hands on the board (the crew's chef)

    /// <summary>Kitchen recipe types that take heat, which a hearth's oven bakes.</summary>
    private const int HeatedTypes = (int) (MicrowaveRecipeType.Oven | MicrowaveRecipeType.Microwave);

    /// <summary>Whether something is a hearth with an oven.</summary>
    public bool HasOven(EntityUid uid)
    {
        return TryComp<WGHearthComponent>(uid, out var hearth) && hearth.OvenCapacity > 0;
    }

    /// <summary>Whether a hearth's oven would bake a kitchen recipe now: lit, empty, and a recipe that takes heat and that this hearth may cook.</summary>
    public bool OvenReady(EntityUid uid, FoodRecipePrototype recipe)
    {
        return HasOven(uid) && Lit(uid) && (recipe.RecipeType & HeatedTypes) != 0
               && (!recipe.SecretRecipe || SecretRecipes(uid).Contains(recipe.ID))
               && Baking(uid).Count == 0;
    }

    /// <summary>Seconds a hearth takes to bake a kitchen recipe's unbaked dish.</summary>
    public float BakeSeconds(EntityUid uid, FoodRecipePrototype recipe)
    {
        return (recipe.CookTime * HearthTimeScale + RawDishTime) / Math.Max(0.01f, CompOrNull<WGHearthComponent>(uid)?.Heat ?? 1f);
    }

    /// <summary>
    /// Puts a kitchen recipe together as its unbaked dish straight into a hearth's oven, as fine as the ingredients it
    /// is made from, as <paramref name="cook"/>'s to take out again. The caller uses the ingredients up. Null if the
    /// oven won't take it now.
    /// </summary>
    public EntityUid? BakeFrom(EntityUid uid, FoodRecipePrototype recipe, IReadOnlyList<EntityUid> ingredients, EntityUid cook)
    {
        if (!OvenReady(uid, recipe))
            return null;

        var unbaked = SpawnRawDish(recipe, uid, WGHearthComponent.Oven, Average(ingredients), Withheld(ingredients));
        if (Baking(uid).Contains(unbaked))
        {
            EnsureComp<WGBakedForComponent>(unbaked).Cook = cook;
            return unbaked;
        }

        Del(unbaked);
        return null;
    }

    /// <summary>
    /// Takes out of a hearth's oven what <paramref name="cook"/> put in with <see cref="BakeFrom"/> and sets it down
    /// beside it: all of it, or with <paramref name="bakedOnly"/> only what has finished baking. What anyone else slid
    /// in stays. Until it is taken out, a finished dish of theirs keeps in the oven and doesn't burn.
    /// </summary>
    public void TakeFromOven(EntityUid uid, EntityUid cook, bool bakedOnly = false)
    {
        if (!_containers.TryGetContainer(uid, WGHearthComponent.Oven, out var oven))
            return;

        foreach (var item in oven.ContainedEntities.ToArray())
        {
            if (CompOrNull<WGBakedForComponent>(item)?.Cook != cook || bakedOnly && HasComp<WGRawDishComponent>(item))
                continue;

            RemComp<WGBakedForComponent>(item);
            _containers.Remove(item, oven);
        }
    }

    #endregion

    /// <summary>The care that has gone into something so far.</summary>
    public float CareOf(EntityUid item)
    {
        return CompOrNull<WGCareComponent>(item)?.Care ?? 0f;
    }

    private void AddCare(EntityUid item, float amount)
    {
        if (amount > 0f)
            EnsureComp<WGCareComponent>(item).Care += amount;
    }

    /// <summary>Food made with enough care comes out a grade finer, up to gold.</summary>
    private void Tended(EntityUid dish, float care)
    {
        if (care < MindedAt)
            return;

        var quality = CompOrNull<WGProduceQualityComponent>(dish)?.Quality ?? WGCropQuality.Normal;
        if (quality < MindedCap)
            EnsureComp<WGProduceQualityComponent>(dish).Quality = quality + 1;
    }
}
