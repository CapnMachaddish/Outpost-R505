using System.Linq;
using Content.Server._WG.Avali.Feathers;
using Content.Server._WG.PlayerAsk;
using Content.Server.Forensics;
using Content.Server.Kitchen.Components;
using Content.Server.Stack;
using Content.Shared._WG.Avali.Feathers;
using Content.Shared._WG.RaceAvali.PackBraid;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Localizations;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceAvali.PackBraid;

/// <summary>
/// Weaves preened feathers into a braid. Everyone whose feather goes in is there and says yes first, and only their names
/// end up on it.
/// </summary>
public sealed partial class WGPackBraidSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ForensicsSystem _forensics = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private static readonly EntProtoId Braid = "WGPackBraid";
    private static readonly EntProtoId Feather = "AvaliFeather";
    private static readonly ProtoId<AlertPrototype> FeatherAlert = "WGPackBraidFeather";

    /// <summary>The stacks that can tie a braid, one piece each time.</summary>
    private static readonly HashSet<string> Ties = new() { "Cloth", "Durathread", "Cotton", "Cable", "CableMV", "CableHV" };

    private static readonly TimeSpan WeaveTime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>How long past its end a weaving is given to finish by itself.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(2);

    private const int MinFeathers = 2;
    private const int MaxFeathers = 4;

    /// <summary>How far from the weaver a feather can lie, and its owner stand, in tiles.</summary>
    private const float Reach = 1.5f;
    private const float OwnerRange = 3f;

    private readonly HashSet<Entity<WGOwnedFeatherComponent>> _near = new();
    private readonly List<Entity<WGBraidPlanComponent>> _due = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PreenableComponent, WGFeatherPreenedEvent>(OnPreened);
        SubscribeLocalEvent<FeatherComponent, InteractUsingEvent>(OnFeatherUsed);
        SubscribeLocalEvent<FeatherComponent, WGWeaveBraidDoAfterEvent>(OnWoven);
        SubscribeLocalEvent<WGBraidPlanComponent, WGAskAcceptedEvent>(OnOwnerAgreed);
        SubscribeLocalEvent<WGPackBraidComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGPackBraidComponent, InteractUsingEvent>(OnBraidUsed);
        SubscribeLocalEvent<WGPackBraidComponent, WGCutBraidDoAfterEvent>(OnCut);
        SubscribeLocalEvent<WGPackBraidComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<WGPackBraidComponent, WGAskAcceptedEvent>(OnBraidAccepted);
        SubscribeLocalEvent<WGPackBraidComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _due.Clear();
        var query = EntityQueryEnumerator<WGBraidPlanComponent>();
        while (query.MoveNext(out var uid, out var plan))
        {
            if (_timing.CurTime >= plan.Until)
                _due.Add((uid, plan));
        }

        foreach (var plan in _due)
        {
            // A weaving ends this itself, unless the feather it was working on is gone.
            if (plan.Comp.Weaving)
                RemComp<WGBraidPlanComponent>(plan);
            else
                StartWeaving(plan);
        }
    }

    private void OnPreened(Entity<PreenableComponent> ent, ref WGFeatherPreenedEvent args)
    {
        EnsureComp<WGOwnedFeatherComponent>(args.Feather).Donor = ent;
    }

    #region Weaving

    private void OnFeatherUsed(Entity<FeatherComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsTie(args.Used))
            return;

        args.Handled = true;
        TryPlan(ent, args.User, args.Used);
    }

    /// <summary>
    /// Asks everyone whose feather lies by this one, or in the weaver's hands, whether it may be woven. Those who aren't
    /// close by are left out. The weaving starts by itself once all have agreed, or time is up and enough have.
    /// </summary>
    public bool TryPlan(EntityUid feather, EntityUid user, EntityUid tie)
    {
        if (HasComp<WGBraidPlanComponent>(user))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-still-asking"), user, user);
            return false;
        }

        var owners = Gather(feather, user).Select(found => found.Comp.Donor).Where(owner => IsBeside(user, owner)).Take(MaxFeathers).ToList();
        if (owners.Count < MinFeathers)
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-too-few"), user, user);
            return false;
        }

        var plan = AddComp<WGBraidPlanComponent>(user);
        plan.Feather = feather;
        plan.Tie = tie;
        plan.Until = _timing.CurTime + AskTime;
        foreach (var owner in owners)
        {
            if (owner == user)
            {
                plan.Agreed[owner] = Identity.Name(owner, EntityManager);
                continue;
            }

            if (!_ask.TryAsk(user, owner, FeatherAlert, AskTime))
                continue;

            plan.Waiting.Add(owner);
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-ask-owner", ("user", Identity.Entity(user, EntityManager))), user, owner, PopupType.Medium);
        }

        // They have all let a question of this weaver's go just now, or have another's to answer.
        if (plan.Waiting.Count == 0)
        {
            StartWeaving((user, plan));
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-pack-braid-ask-owners"), user, user);
        return true;
    }

    private void OnOwnerAgreed(Entity<WGBraidPlanComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != FeatherAlert || ent.Comp.Weaving || !ent.Comp.Waiting.Remove(args.Asked))
            return;

        if (IsBeside(ent, args.Asked))
            ent.Comp.Agreed[args.Asked] = Identity.Name(args.Asked, EntityManager);

        if (ent.Comp.Waiting.Count == 0)
            StartWeaving(ent);
    }

    private void StartWeaving(Entity<WGBraidPlanComponent> ent)
    {
        foreach (var owner in ent.Comp.Waiting)
        {
            _ask.TryWithdraw(ent, owner, FeatherAlert);
        }

        ent.Comp.Waiting.Clear();
        ent.Comp.Weaving = true;
        ent.Comp.Until = _timing.CurTime + WeaveTime + Slack;
        if (ent.Comp.Agreed.Count < MinFeathers)
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-too-few-agreed"), ent, ent);
        else if (!TerminatingOrDeleted(ent.Comp.Feather) && !TerminatingOrDeleted(ent.Comp.Tie)
                 && _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, WeaveTime, new WGWeaveBraidDoAfterEvent(), ent.Comp.Feather,
                     target: ent.Comp.Feather, used: ent.Comp.Tie)
                 {
                     BreakOnMove = true,
                     BreakOnDamage = true,
                     NeedHand = true,
                 }))
            return;

        RemCompDeferred<WGBraidPlanComponent>(ent);
    }

    private void OnWoven(Entity<FeatherComponent> ent, ref WGWeaveBraidDoAfterEvent args)
    {
        if (!TryComp<WGBraidPlanComponent>(args.User, out var plan))
            return;

        RemCompDeferred<WGBraidPlanComponent>(args.User);
        if (args.Cancelled || args.Handled || args.Used is not { } tie || !IsTie(tie))
            return;

        args.Handled = true;
        var feathers = Gather(ent, args.User).Where(found => plan.Agreed.ContainsKey(found.Comp.Donor)).ToList();
        if (feathers.Count < MinFeathers)
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-too-few"), args.User, args.User);
            return;
        }

        if (!_stack.Use(tie, 1))
            return;

        var uid = SpawnAtPosition(Braid, Transform(args.User).Coordinates);
        Entity<WGPackBraidComponent> braid = (uid, Comp<WGPackBraidComponent>(uid));
        foreach (var feather in feathers)
        {
            WeaveIn(braid, feather, plan.Agreed[feather.Comp.Donor]);
        }

        _hands.TryPickupAnyHand(args.User, uid);
        _popup.PopupEntity(Loc.GetString("wg-pack-braid-woven", ("braid", uid)), args.User, args.User);
    }

    /// <summary>One feather from each owner: the one worked on first, then those in hand, then those in plain reach.</summary>
    private List<Entity<WGOwnedFeatherComponent>> Gather(EntityUid feather, EntityUid user)
    {
        var found = new List<Entity<WGOwnedFeatherComponent>>();
        Consider(feather);
        foreach (var held in _hands.EnumerateHeld(user))
        {
            Consider(held);
        }

        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(user).Coordinates, Reach, _near, LookupFlags.Uncontained);
        foreach (var near in _near)
        {
            if (_interaction.InRangeUnobstructed(user, near.Owner, Reach))
                Consider(near);
        }

        return found;

        void Consider(EntityUid uid)
        {
            if (!IsSpent(uid) && TryComp<WGOwnedFeatherComponent>(uid, out var owned) && !found.Any(other => other.Comp.Donor == owned.Donor))
                found.Add((uid, owned));
        }
    }

    private bool IsBeside(EntityUid user, EntityUid owner)
    {
        return owner == user || !TerminatingOrDeleted(owner) && _transform.InRange(user, owner, OwnerRange);
    }

    #endregion

    private void OnStartup(Entity<WGPackBraidComponent> ent, ref ComponentStartup args)
    {
        ShowColors(ent);
    }

    private void OnBraidUsed(Entity<WGPackBraidComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<FeatherComponent>(args.Used))
        {
            args.Handled = true;
            TryOfferFeather(ent, args.User, args.Used);
        }
        else if (HasComp<SharpComponent>(args.Used))
        {
            args.Handled = true;
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.CutTime, new WGCutBraidDoAfterEvent(), ent, target: ent, used: args.Used)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            });
        }
    }

    /// <summary>Weaves one more feather in, once its owner has agreed. The owner's own hand is agreement enough.</summary>
    public bool TryOfferFeather(Entity<WGPackBraidComponent> ent, EntityUid user, EntityUid feather)
    {
        if (IsSpent(ent) || IsSpent(feather))
            return false;

        if (!TryComp<WGOwnedFeatherComponent>(feather, out var owned) || !IsBeside(user, owned.Donor))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-no-owner"), ent, user);
            return false;
        }

        var owner = owned.Donor;
        if (!HasRoom(ent, owner, user))
            return false;

        if (owner == user)
        {
            WeaveIn(ent, (feather, owned), Identity.Name(owner, EntityManager));
            return true;
        }

        if (!_ask.TryAsk(ent, owner, FeatherAlert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-still-asking"), ent, user);
            return false;
        }

        ent.Comp.Offered[owner] = feather;
        _popup.PopupEntity(Loc.GetString("wg-pack-braid-ask-owners"), user, user);
        _popup.PopupEntity(Loc.GetString("wg-pack-braid-ask-owner", ("user", Identity.Entity(user, EntityManager))), user, owner, PopupType.Medium);
        return true;
    }

    /// <summary>The feathers come out whole, with whatever evidence is left on the braid. A friend's strand is lost.</summary>
    private void OnCut(Entity<WGPackBraidComponent> ent, ref WGCutBraidDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || IsSpent(ent))
            return;

        args.Handled = true;
        foreach (var strand in ent.Comp.Strands)
        {
            if (!strand.Feather)
                continue;

            var feather = SpawnAtPosition(Feather, Transform(args.User).Coordinates);
            EnsureComp<FeatherComponent>(feather).Color = strand.Color;
            _appearance.SetData(feather, FeatherVisuals.FeatherColor, strand.Color);
            if (strand.Owner is { } owner)
                EnsureComp<WGOwnedFeatherComponent>(feather).Donor = owner;

            if (TryComp<ForensicsComponent>(ent, out var evidence))
                _forensics.CopyForensicsFrom(evidence, feather);
        }

        _popup.PopupEntity(Loc.GetString("wg-pack-braid-cut"), args.User, args.User);
        QueueDel(ent);
    }

    /// <summary>Holding the braid out to someone offers them a place in it.</summary>
    private void OnAfterInteract(Entity<WGPackBraidComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } friend || friend == args.User || !HasComp<HumanoidAppearanceComponent>(friend))
            return;

        args.Handled = true;
        TryOfferPlace(ent, args.User, friend);
    }

    /// <summary>
    /// Offers someone without feathers a place in the braid. They have to accept. A body nobody plays gets the same offer
    /// and never answers it, so the offer doesn't tell the two apart.
    /// </summary>
    public bool TryOfferPlace(Entity<WGPackBraidComponent> ent, EntityUid user, EntityUid friend)
    {
        if (HasComp<PreenableComponent>(friend))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-own-feathers", ("friend", Identity.Entity(friend, EntityManager))), friend, user);
            return false;
        }

        if (!HasRoom(ent, friend, user))
            return false;

        if (!_ask.TryAsk(ent, friend, ent.Comp.PlaceAlert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-asked", ("friend", Identity.Entity(friend, EntityManager))), friend, user);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-pack-braid-offer-self", ("friend", Identity.Entity(friend, EntityManager))), friend, user);
        _popup.PopupEntity(Loc.GetString("wg-pack-braid-offer-friend", ("user", Identity.Entity(user, EntityManager))), user, friend, PopupType.Medium);
        return true;
    }

    private void OnBraidAccepted(Entity<WGPackBraidComponent> ent, ref WGAskAcceptedEvent args)
    {
        var person = args.Asked;
        if (IsSpent(ent))
            return;

        if (args.Alert == FeatherAlert)
        {
            if (!ent.Comp.Offered.Remove(person, out var feather))
                return;

            if (IsSpent(feather) || !TryComp<WGOwnedFeatherComponent>(feather, out var owned) || owned.Donor != person || !_transform.InRange(ent.Owner, person, OwnerRange)
                || !_interaction.InRangeUnobstructed(ent.Owner, feather, ent.Comp.Range))
                _popup.PopupEntity(Loc.GetString("wg-pack-braid-gone"), person, person);
            else if (HasRoom(ent, person, person))
                WeaveIn(ent, (feather, owned), Identity.Name(person, EntityManager));

            return;
        }

        if (args.Alert != ent.Comp.PlaceAlert)
            return;

        if (!_interaction.InRangeUnobstructed(person, ent.Owner, ent.Comp.Range))
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-gone"), person, person);
            return;
        }

        if (!HasRoom(ent, person, person))
            return;

        var look = CompOrNull<HumanoidAppearanceComponent>(person);
        ent.Comp.Strands.Add(new WGBraidStrand
        {
            Name = Identity.Name(person, EntityManager),
            Color = look?.CachedHairColor ?? look?.SkinColor ?? Color.White,
            Feather = false,
            Owner = person,
        });
        _forensics.TransferDna(ent, person);
        Refresh(ent);
        _popup.PopupEntity(Loc.GetString("wg-pack-braid-placed", ("friend", Identity.Entity(person, EntityManager))), person);
    }

    /// <summary>Whether someone can still be woven in: the braid isn't full, and they aren't in it yet.</summary>
    private bool HasRoom(Entity<WGPackBraidComponent> ent, EntityUid person, EntityUid user)
    {
        if (ent.Comp.Strands.Count >= ent.Comp.MaxStrands)
        {
            _popup.PopupEntity(Loc.GetString("wg-pack-braid-full"), ent, user);
            return false;
        }

        // A braid from storage has lost track of the bodies, so it goes by name.
        var name = Identity.Name(person, EntityManager);
        if (!ent.Comp.Strands.Any(strand => strand.Owner is { } owner ? owner == person : strand.Name == name))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-pack-braid-already-in"), ent, user);
        return false;
    }

    private void WeaveIn(Entity<WGPackBraidComponent> braid, Entity<WGOwnedFeatherComponent> feather, string name)
    {
        braid.Comp.Strands.Add(new WGBraidStrand
        {
            Name = name,
            Color = CompOrNull<FeatherComponent>(feather)?.Color ?? Color.White,
            Owner = feather.Comp.Donor,
        });

        if (TryComp<ForensicsComponent>(feather, out var evidence))
            _forensics.CopyForensicsFrom(evidence, braid);

        Refresh(braid);
        QueueDel(feather);
    }

    private void Refresh(Entity<WGPackBraidComponent> ent)
    {
        ShowColors(ent);
        if (WGPackNames.PackOf(ent.Comp.Strands.Select(strand => strand.Name)) is { } pack)
            _meta.SetEntityName(ent, Loc.GetString("wg-pack-braid-name", ("pack", pack)));
    }

    /// <summary>Appearance data isn't saved, so a braid from storage gets its colors here too.</summary>
    private void ShowColors(Entity<WGPackBraidComponent> ent)
    {
        for (var i = 0; i < ent.Comp.Strands.Count && i <= (int) WGPackBraidLayers.Fourth; i++)
        {
            _appearance.SetData(ent, (WGPackBraidLayers) i, ent.Comp.Strands[i].Color);
        }
    }

    private void OnExamined(Entity<WGPackBraidComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (WGPackNames.PackOf(ent.Comp.Strands.Select(strand => strand.Name)) is { } pack)
            args.PushMarkup(Loc.GetString("wg-pack-braid-examine-pack", ("pack", FormattedMessage.EscapeText(pack))));

        PushNames(args, ent.Comp.Strands.Where(strand => strand.Feather), "wg-pack-braid-examine-feathers");
        PushNames(args, ent.Comp.Strands.Where(strand => !strand.Feather), "wg-pack-braid-examine-friends");
    }

    private void PushNames(ExaminedEvent args, IEnumerable<WGBraidStrand> strands, string key)
    {
        var names = strands.Select(strand => FormattedMessage.EscapeText(strand.Name)).ToList();
        if (names.Count > 0)
            args.PushMarkup(Loc.GetString(key, ("names", ContentLocalizationManager.FormatList(names))));
    }

    /// <summary>Woven in or cut apart already. It is only gone at the end of the tick, and someone else may finish with it before.</summary>
    private bool IsSpent(EntityUid uid) => EntityManager.IsQueuedForDeletion(uid);

    private bool IsTie(EntityUid uid) => TryComp<StackComponent>(uid, out var stack) && Ties.Contains(stack.StackTypeId);
}
