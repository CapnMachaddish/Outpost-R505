using Content.Server.Botany;
using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Server.Cargo.Systems;
using Content.Server.Nutrition;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Bear fruit: a Diona swallows a seed of a common food crop, and after enough time in bright light, food and water has two
/// or three of the fruit to pick. The crop belongs to the body, so it outlasts a disconnect and ends with the body.
/// </summary>
public sealed partial class WGFruitSystem : EntitySystem
{
    [Dependency] private BotanySystem _botany = default!;
    [Dependency] private FoodSystem _food = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WGDionaBodySystem _body = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFruitBearerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGFruitBearerComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGFruitBearerComponent, WGPickFruitDoAfterEvent>(OnPicked);
        SubscribeLocalEvent<WGGraftComponent, ComponentShutdown>(OnGraftGone);
        SubscribeLocalEvent<WGGraftComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGGraftComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGGraftComponent, ExtinguishedEvent>(OnExtinguished);
        SubscribeLocalEvent<WGBorneFruitComponent, FoodSlicedEvent>(OnSliced);
        SubscribeLocalEvent<WGBorneFruitComponent, PriceCalculationEvent>(OnPrice);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGGraftComponent, WGFruitBearerComponent>();
        while (query.MoveNext(out var uid, out var graft, out var comp))
        {
            // Most ways of catching fire raise no event.
            if (IsBurning(uid))
            {
                Lose(uid, "wg-diona-fruit-burned");
                continue;
            }

            if (graft.Ripe > 0 || now < graft.NextGrow)
                continue;

            graft.NextGrow = now + comp.Interval;
            Grow((uid, comp), graft);
        }
    }

    #region Growing

    /// <summary>One interval of growth, paid for in food and water, if it has the light.</summary>
    private void Grow(Entity<WGFruitBearerComponent> ent, WGGraftComponent graft)
    {
        var share = (float) (ent.Comp.Interval / ent.Comp.GrowTime);
        var food = ent.Comp.HungerCost * share;
        var water = ent.Comp.ThirstCost * share;

        TryComp<HungerComponent>(ent, out var hunger);
        TryComp<ThirstComponent>(ent, out var thirst);
        if (!_mobState.IsAlive(ent))
            graft.Stalled = "wg-diona-fruit-stalled-hurt";
        else if (CompOrNull<WGSeasonsComponent>(ent)?.Season == WGSeason.Winter)
            graft.Stalled = "wg-diona-fruit-stalled-winter";
        else if (hunger != null && _hunger.GetHunger(hunger) - food < ent.Comp.HungerFloor)
            graft.Stalled = "wg-diona-fruit-stalled-hungry";
        else if (thirst != null && thirst.CurrentThirst - water < ent.Comp.ThirstFloor)
            graft.Stalled = "wg-diona-fruit-stalled-dry";
        else
            graft.Stalled = _body.InBrightLight(ent) ? null : "wg-diona-fruit-stalled-dark";

        if (graft.Stalled != null)
            return;

        if (hunger != null)
            _hunger.ModifyHunger(ent, -food, hunger);
        if (thirst != null)
            _thirst.ModifyThirst(ent, thirst, -water);

        graft.Grown += ent.Comp.Interval;
        if (graft.Grown < ent.Comp.GrowTime)
            return;

        graft.Ripe = _random.Next(ent.Comp.MinFruit, ent.Comp.MaxFruit + 1);
        Hang(ent, graft);
        _popup.PopupEntity(Loc.GetString("wg-diona-fruit-ripe", ("fruit", FruitName(graft.Crop))), ent, ent, PopupType.Medium);
    }

    /// <summary>Has as many fruit drawn on the body as there are to pick.</summary>
    private void Hang(EntityUid uid, WGGraftComponent graft)
    {
        if (!_prototypes.TryIndex(graft.Crop, out var crop) || crop.ProductPrototypes.Count == 0)
            return;

        var hanging = EnsureComp<WGHangingFruitComponent>(uid);
        hanging.Fruit = crop.ProductPrototypes[0];
        hanging.Count = graft.Ripe;
        Dirty(uid, hanging);
    }

    private void OnInteractUsing(Entity<WGFruitBearerComponent> ent, ref InteractUsingEvent args)
    {
        // Only one's own mouth: nobody plants anything in someone else.
        if (args.Handled || args.User != ent.Owner || !HasComp<SeedComponent>(args.Used))
            return;

        args.Handled = true;
        TrySwallow(ent, args.Used);
    }

    /// <summary>Swallows a packet of seeds, which takes hold at once, or tells the Diona why it won't.</summary>
    public bool TrySwallow(Entity<WGFruitBearerComponent> ent, EntityUid packet)
    {
        if (!_body.CanAct(ent) || _food.IsMouthBlocked(ent, ent))
            return false;

        if (IsBurning(ent))
            return Refuse(ent, "wg-diona-fruit-refuse-burning");

        if (HasComp<WGGraftComponent>(ent))
            return Refuse(ent, "wg-diona-fruit-refuse-already");

        // A seed whose plant ever mutated is a copy, and no longer the prototype itself.
        if (!TryComp<SeedComponent>(packet, out var seeds) || !_botany.TryGetSeed(seeds, out var seed)
            || seed is not SeedPrototype crop || !ent.Comp.Crops.Contains(crop.ID))
            return Refuse(ent, "wg-diona-fruit-refuse-seed");

        var graft = EnsureComp<WGGraftComponent>(ent);
        graft.Crop = crop.ID;
        graft.NextGrow = _timing.CurTime + ent.Comp.Interval;
        QueueDel(packet);
        _popup.PopupEntity(Loc.GetString("wg-diona-fruit-swallow", ("minutes", (int) Math.Ceiling(ent.Comp.GrowTime.TotalMinutes))), ent, ent);
        return true;
    }

    private bool Refuse(EntityUid uid, string reason)
    {
        _popup.PopupEntity(Loc.GetString(reason), uid, uid);
        return false;
    }

    private string FruitName(ProtoId<SeedPrototype> crop)
    {
        return _prototypes.TryIndex(crop, out var seed) && seed.ProductPrototypes.Count > 0
                                                        && _prototypes.TryIndex<EntityPrototype>(seed.ProductPrototypes[0], out var fruit)
            ? fruit.Name
            : string.Empty;
    }

    #endregion

    #region Losing it

    /// <summary>Takes the whole crop off a body, ripe or not.</summary>
    private void Lose(EntityUid uid, string message)
    {
        if (!RemComp<WGGraftComponent>(uid) || TerminatingOrDeleted(uid))
            return;

        _popup.PopupEntity(Loc.GetString(message), uid, uid, PopupType.MediumCaution);
    }

    /// <summary>Picked bare, shed, burned or withered: whatever took the graft, nothing hangs there any more.</summary>
    private void OnGraftGone(Entity<WGGraftComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemComp<WGHangingFruitComponent>(ent);
    }

    private void OnMobState(Entity<WGGraftComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            Lose(ent, "wg-diona-fruit-withered");
    }

    /// <summary>A fire that went out again before the next look at it.</summary>
    private void OnExtinguished(Entity<WGGraftComponent> ent, ref ExtinguishedEvent args)
    {
        Lose(ent, "wg-diona-fruit-burned");
    }

    private bool IsBurning(EntityUid uid)
    {
        return TryComp<FlammableComponent>(uid, out var flammable) && flammable.OnFire;
    }

    #endregion

    #region Picking

    private void OnGetVerbs(Entity<WGFruitBearerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        var own = user == ent.Owner;
        var graft = CompOrNull<WGGraftComponent>(ent);
        if (graft?.Ripe > 0 && (own || !IsConcealed(ent)))
        {
            var allowed = MayPick(ent, user);
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-diona-fruit-verb-pick"),
                Disabled = !allowed,
                Message = allowed ? null : Loc.GetString("wg-diona-fruit-refuse-pick"),
                Act = () => TryPick(ent, user),
            });
        }

        if (!own)
            return;

        if (args.Using is { } held && HasComp<SeedComponent>(held))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-diona-fruit-verb-swallow"),
                Message = Loc.GetString("wg-diona-fruit-verb-swallow-message"),
                Act = () => TrySwallow(ent, held),
            });
        }

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(IsShared(ent) ? "wg-diona-fruit-verb-keep" : "wg-diona-fruit-verb-share"),
            Message = Loc.GetString("wg-diona-fruit-verb-share-message"),
            Act = () => SetShared(ent, !IsShared(ent)),
        });

        if (graft != null)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("wg-diona-fruit-verb-shed"),
                Message = Loc.GetString("wg-diona-fruit-verb-shed-message"),
                Act = () => Lose(ent, "wg-diona-fruit-shed"),
            });
        }
    }

    /// <summary>Lets others pick this Diona's fruit, or stops letting them.</summary>
    public void SetShared(Entity<WGFruitBearerComponent> ent, bool shared)
    {
        ent.Comp.Shared = shared;
        ent.Comp.SharedBy = PlayerOf(ent);
        _popup.PopupEntity(Loc.GetString(shared ? "wg-diona-fruit-shared" : "wg-diona-fruit-kept"), ent, ent);
    }

    private bool IsShared(Entity<WGFruitBearerComponent> ent)
    {
        return ent.Comp.Shared && ent.Comp.SharedBy == PlayerOf(ent);
    }

    /// <summary>The player a body belongs to, there or not.</summary>
    private NetUserId? PlayerOf(EntityUid uid)
    {
        return _mind.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }

    private bool MayPick(Entity<WGFruitBearerComponent> ent, EntityUid user)
    {
        return user == ent.Owner || IsShared(ent);
    }

    /// <summary>Whether a body goes by another name than its own, as it does with its face covered.</summary>
    private bool IsConcealed(EntityUid uid)
    {
        return Identity.Name(uid, EntityManager) != Name(uid);
    }

    /// <summary>Starts picking one ripe fruit.</summary>
    public bool TryPick(Entity<WGFruitBearerComponent> ent, EntityUid user)
    {
        if (CompOrNull<WGGraftComponent>(ent) is not { Ripe: > 0 })
            return false;

        if (!MayPick(ent, user))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-fruit-refuse-pick"), ent, user);
            return false;
        }

        if (user == ent.Owner && !_body.CanAct(ent))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.PickTime, new WGPickFruitDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            CancelDuplicate = false,
        });
    }

    private void OnPicked(Entity<WGFruitBearerComponent> ent, ref WGPickFruitDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !TryComp<WGGraftComponent>(ent, out var graft) || graft.Ripe <= 0 || IsBurning(ent)
            || !MayPick(ent, args.User) || !_prototypes.TryIndex(graft.Crop, out var crop) || crop.ProductPrototypes.Count == 0)
            return;

        args.Handled = true;
        graft.Ripe--;
        if (graft.Ripe <= 0)
            RemComp<WGGraftComponent>(ent);
        else
            Hang(ent, graft);

        var fruit = SpawnAtPosition(_random.Pick(crop.ProductPrototypes), Transform(args.User).Coordinates);
        MarkBorne(fruit);
        _hands.PickupOrDrop(args.User, fruit);
        _popup.PopupEntity(Loc.GetString("wg-diona-fruit-picked",
            ("user", Identity.Entity(args.User, EntityManager)), ("fruit", fruit)), ent);
    }

    private void OnExamined(Entity<WGGraftComponent> ent, ref ExaminedEvent args)
    {
        var own = args.Examiner == ent.Owner;
        if (!args.IsInDetailsRange || !own && IsConcealed(ent))
            return;

        var fruit = FruitName(ent.Comp.Crop);
        if (ent.Comp.Ripe > 0)
        {
            args.PushMarkup(Loc.GetString("wg-diona-fruit-examine-ripe", ("count", ent.Comp.Ripe), ("fruit", fruit)));
            return;
        }

        args.PushMarkup(Loc.GetString("wg-diona-fruit-examine-green", ("fruit", fruit)));
        if (!own || !TryComp<WGFruitBearerComponent>(ent, out var comp))
            return;

        var left = (int) Math.Ceiling((comp.GrowTime - ent.Comp.Grown).TotalMinutes);
        args.PushMarkup(Loc.GetString("wg-diona-fruit-examine-left", ("minutes", left)));
        if (ent.Comp.Stalled is { } stalled)
            args.PushMarkup(Loc.GetString(stalled));
    }

    /// <summary>
    /// Makes something food and nothing else: no seeds to extract or cut out, no compost, biomass or artisan goods to make,
    /// and no worth.
    /// </summary>
    public void MarkBorne(EntityUid food)
    {
        EnsureComp<WGBorneFruitComponent>(food);
        RemComp<ProduceComponent>(food);
        RemComp<ButcherableComponent>(food);
    }

    private void OnSliced(Entity<WGBorneFruitComponent> ent, ref FoodSlicedEvent args)
    {
        MarkBorne(args.Slice);
    }

    private void OnPrice(Entity<WGBorneFruitComponent> ent, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    #endregion
}
