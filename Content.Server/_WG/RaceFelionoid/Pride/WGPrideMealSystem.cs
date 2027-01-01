using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server.Construction;
using Content.Server.Nutrition;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._WG.ExtraInteractions;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceFelionoid.Pride;

/// <summary>
/// The meal after a kill. Cuts remember the kill they came from through slicing and cooking, and once two people have finished a
/// piece of the same one near its host, everyone who did gains the comfort of a shared meal. The flesh of a person keeps saying
/// what it is.
/// </summary>
public sealed partial class WGPrideMealSystem : EntitySystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGMealSystem _meals = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPrideCutComponent, ConsumeDoAfterEvent>(OnBite, before: [typeof(FoodSystem)]);
        SubscribeLocalEvent<WGPrideCutComponent, AfterFullyEatenEvent>(OnEaten);
        SubscribeLocalEvent<WGPrideCutComponent, FoodSlicedEvent>(OnSliced);
        SubscribeLocalEvent<WGPrideCutComponent, ConstructionChangeEntityEvent>(OnCooked);
        SubscribeLocalEvent<WGPrideCutComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPrideHostComponent, WGOfferedItemTakenEvent>(OnHandedOver);
    }

    #region Marks

    /// <summary>Starts a meal from a kill that was just opened.</summary>
    public WGFeast StartFeast(Entity<WGPrideHostComponent> host, IEnumerable<EntityUid> cuts)
    {
        var feast = new WGFeast
        {
            Host = host,
            HostName = Identity.Name(host, EntityManager),
            Range = host.Comp.FeastRange,
            Until = _timing.CurTime + host.Comp.FeastTime,
        };

        foreach (var cut in cuts)
        {
            if (!TerminatingOrDeleted(cut))
                EnsureComp<WGPrideCutComponent>(cut).Feast = feast;
        }

        return feast;
    }

    /// <summary>Passes on where food came from to what was made of it.</summary>
    public void Carry(EntityUid from, EntityUid to)
    {
        Mark(to, CompOrNull<WGPrideCutComponent>(from));
    }

    /// <summary>The same for a piece of food that may be gone by now. A dish keeps the first kill that went into it.</summary>
    public void Mark(EntityUid to, WGPrideCutComponent? from)
    {
        if (TerminatingOrDeleted(to))
            return;

        if (from != null)
        {
            var added = EnsureComp<WGPrideCutComponent>(to);
            added.Feast ??= from.Feast;
            added.Person |= from.Person;
        }

        if (!TryComp<WGPrideCutComponent>(to, out var cut) || !cut.Person)
            return;

        // Whatever is made of a person says so in its name, also when adding to it has just named it anew.
        var tag = Loc.GetString("wg-felionoid-pride-person-tag");
        var name = Name(to);
        if (!name.EndsWith(tag, StringComparison.Ordinal))
            _metaData.SetEntityName(to, Loc.GetString("wg-felionoid-pride-person-dish", ("dish", name)));
    }

    /// <summary>The mark that a dish of these ingredients gets. A person's flesh goes before any animal's.</summary>
    public WGPrideCutComponent? MarkAmong(IEnumerable<EntityUid> ingredients)
    {
        WGPrideCutComponent? found = null;
        foreach (var item in ingredients)
        {
            AddMark(ref found, item);
        }

        return found;
    }

    /// <summary>The same, one ingredient at a time, before it is used up.</summary>
    public void AddMark(ref WGPrideCutComponent? found, EntityUid ingredient)
    {
        if (TryComp<WGPrideCutComponent>(ingredient, out var cut) && (found == null || cut.Person && !found.Person))
            found = cut;
    }

    private void OnSliced(Entity<WGPrideCutComponent> ent, ref FoodSlicedEvent args)
    {
        Mark(args.Slice, ent.Comp);
    }

    private void OnCooked(Entity<WGPrideCutComponent> ent, ref ConstructionChangeEntityEvent args)
    {
        if (args.Old == ent.Owner)
            Mark(args.New, ent.Comp);
    }

    private void OnExamined(Entity<WGPrideCutComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Person)
            args.PushMarkup(Loc.GetString("wg-felionoid-pride-examine-person"));

        if (ent.Comp.Feast is not { } feast || _timing.CurTime >= feast.Until)
            return;

        args.PushText(Loc.GetString("wg-felionoid-pride-examine", ("host", feast.HostName)));
        if (feast.Guest != null)
            args.PushText(Loc.GetString("wg-felionoid-pride-examine-guest", ("guest", feast.GuestName)));
    }

    #endregion

    #region Sharing

    /// <summary>The first person who takes a cut from the host's hand is the guest of the meal.</summary>
    private void OnHandedOver(Entity<WGPrideHostComponent> ent, ref WGOfferedItemTakenEvent args)
    {
        if (!TryComp<WGPrideCutComponent>(args.Item, out var cut) || cut.Feast is not { } feast || feast.Host != ent.Owner
            || feast.Guest != null || _timing.CurTime >= feast.Until || args.Taker == ent.Owner
            || !HasComp<HumanoidAppearanceComponent>(args.Taker))
            return;

        feast.Guest = args.Taker;
        feast.GuestName = Identity.Name(args.Taker, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-felionoid-pride-guest", ("host", Identity.Entity(ent, EntityManager)),
            ("guest", Identity.Entity(args.Taker, EntityManager))), args.Taker);
    }

    private void OnBite(Entity<WGPrideCutComponent> ent, ref ConsumeDoAfterEvent args)
    {
        if (!args.Cancelled)
            ent.Comp.Eater = args.Target;
    }

    private void OnEaten(Entity<WGPrideCutComponent> ent, ref AfterFullyEatenEvent args)
    {
        if (ent.Comp.Feast is { } feast)
            Eat(feast, ent.Comp.Eater ?? args.User);
    }

    /// <summary>Counts someone in who finished a piece of a kill, and comforts everyone who has once there are two of them.</summary>
    public void Eat(WGFeast feast, EntityUid eater)
    {
        if (_timing.CurTime >= feast.Until || !HasComp<HumanoidAppearanceComponent>(eater) || _mobState.IsDead(eater)
            || !IsWithHost(feast, eater) || !feast.Ate.Add(eater))
            return;

        if (feast.Ate.Count < 2)
        {
            _popup.PopupEntity(Loc.GetString("wg-felionoid-pride-alone"), eater, eater);
            return;
        }

        foreach (var guest in feast.Ate.ToArray())
        {
            if (!TerminatingOrDeleted(guest) && feast.Comforted.Add(guest))
                _meals.ShareKill(guest);
        }
    }

    private bool IsWithHost(WGFeast feast, EntityUid eater)
    {
        return eater == feast.Host
               || !TerminatingOrDeleted(feast.Host) && _mobState.IsAlive(feast.Host)
               && _examine.InRangeUnOccluded(eater, feast.Host, feast.Range);
    }

    #endregion
}
