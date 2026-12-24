using System.Linq;
using Content.Server._WG.Farming;
using Content.Server._WG.PlayerAsk;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Botany.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Alert;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// What the seasons give others. In spring a Diona can be tapped, and the sap stops a bleeding wound it is pressed on. In
/// autumn it drops leaves that feed crops or a campfire, and crops near it grow faster.
/// </summary>
public sealed partial class WGSeasonGiftSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _parts = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGFarmingSystem _farming = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WoundBleedingSystem _bleeding = default!;
    [Dependency] private WoundSystem _wounds = default!;

    private static readonly ProtoId<AlertPrototype> AskAlert = "WGSapAsk";

    /// <summary>How often crops near an autumn Diona are told so, and how long each telling holds.</summary>
    private static readonly TimeSpan CropEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CropHold = TimeSpan.FromSeconds(15);

    /// <summary>How near a heap has to lie for no other to fall.</summary>
    private const float HeapRange = 2f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSeasonGiftComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSeasonGiftComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSeasonGiftComponent, WGTapSapDoAfterEvent>(OnTapped);
        SubscribeLocalEvent<WGSapAskerComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGPressedSapComponent, AfterInteractEvent>(OnPress);
        SubscribeLocalEvent<WoundHostComponent, WGPressSapDoAfterEvent>(OnPressed);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGSeasonGiftComponent, WGSeasonsComponent>();
        while (query.MoveNext(out var uid, out var gift, out var seasons))
        {
            if (seasons.Season != WGSeason.Autumn)
            {
                // The first heap falls a full wait after the turn, not at once.
                gift.NextLeaves = now + gift.LeafTime;
                continue;
            }

            if (now >= gift.NextCrops)
            {
                gift.NextCrops = now + CropEvery;
                if (_mobState.IsAlive(uid) && !_containers.IsEntityInContainer(uid))
                {
                    foreach (var plot in _lookup.GetEntitiesInRange<PlantHolderComponent>(Transform(uid).Coordinates, gift.CropRange))
                    {
                        _farming.Hasten(plot, gift.CropSpeed, now + CropHold);
                    }
                }
            }

            if (now < gift.NextLeaves)
                continue;

            gift.NextLeaves = now + gift.LeafTime;
            DropLeaves((uid, gift));
        }
    }

    #region Autumn

    /// <summary>A clone made in autumn waits for its first leaves as well.</summary>
    private void OnMapInit(Entity<WGSeasonGiftComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextLeaves = _timing.CurTime + ent.Comp.LeafTime;
    }

    private void DropLeaves(Entity<WGSeasonGiftComponent> ent)
    {
        var where = Transform(ent).Coordinates;
        if (!_mobState.IsAlive(ent) || _containers.IsEntityInContainer(ent) || _lookup.GetEntitiesInRange<WGLeafHeapComponent>(where, HeapRange).Count > 0)
            return;

        SpawnAtPosition(ent.Comp.Leaves, where);
        _popup.PopupEntity(Loc.GetString("wg-diona-leaves-fall"), ent, ent);
    }

    #endregion

    #region Spring: tapping

    private void OnGetVerbs(Entity<WGSeasonGiftComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || args.User == ent.Owner || !IsSpring(ent)
            || Identity.Name(ent, EntityManager) != Name(ent))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-diona-sap-verb"),
            Message = Loc.GetString("wg-diona-sap-verb-message"),
            Act = () => TryAsk(ent, user),
        });
    }

    private bool IsSpring(EntityUid uid)
    {
        return CompOrNull<WGSeasonsComponent>(uid)?.Season == WGSeason.Spring;
    }

    /// <summary>Why a Diona has no sap to give, as the name of a string, or null if it has.</summary>
    private string? NoSap(Entity<WGSeasonGiftComponent> ent)
    {
        if (!IsSpring(ent) || !_mobState.IsAlive(ent) || !TryComp<BloodstreamComponent>(ent, out var blood))
            return "wg-diona-sap-none";

        // What a tap would leave. A share has rounding in it.
        var most = blood.BloodMaxVolume;
        var left = _bloodstream.GetBloodLevelPercentage(ent, blood) - ent.Comp.TapCost.Float() / most.Float();
        return left < ent.Comp.TapFloor - 0.001f ? "wg-diona-sap-low" : null;
    }

    /// <summary>Asks a Diona for a tap of its sap.</summary>
    public bool TryAsk(Entity<WGSeasonGiftComponent> ent, EntityUid user)
    {
        if (NoSap(ent) is { } none)
        {
            _popup.PopupEntity(Loc.GetString(none), ent, user);
            return false;
        }

        if (!_ask.TryAsk(user, ent, AskAlert, ent.Comp.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-sap-asked"), ent, user);
            return false;
        }

        EnsureComp<WGSapAskerComponent>(user).Diona = ent;
        _popup.PopupEntity(Loc.GetString("wg-diona-sap-ask", ("user", Identity.Entity(user, EntityManager))), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-sap-ask-self"), ent, user);
        return true;
    }

    private void OnAccepted(Entity<WGSapAskerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != AskAlert || args.Asked != ent.Comp.Diona || !TryComp<WGSeasonGiftComponent>(args.Asked, out var gift))
            return;

        RemCompDeferred<WGSapAskerComponent>(ent);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, gift.TapTime, new WGTapSapDoAfterEvent(), args.Asked, target: args.Asked)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnTapped(Entity<WGSeasonGiftComponent> ent, ref WGTapSapDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (NoSap(ent) is { } none)
        {
            _popup.PopupEntity(Loc.GetString(none), ent, args.User);
            return;
        }

        _bloodstream.TryModifyBloodLevel(ent, -ent.Comp.TapCost);
        var sap = SpawnAtPosition(ent.Comp.Sap, Transform(args.User).Coordinates);
        _hands.PickupOrDrop(args.User, sap);
        _popup.PopupEntity(Loc.GetString("wg-diona-sap-done", ("user", Identity.Entity(args.User, EntityManager)),
            ("target", Identity.Entity(ent, EntityManager))), ent);
    }

    #endregion

    #region Spring: pressing it on a wound

    private void OnPress(Entity<WGPressedSapComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<WoundHostComponent>(target))
            return;

        args.Handled = true;
        if (_mobState.IsDead(target) || WorstBleed(target) == null)
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-sap-no-wound"), target, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.PressTime, new WGPressSapDoAfterEvent(), target,
            target: target, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnPressed(Entity<WoundHostComponent> ent, ref WGPressSapDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } used || !TryComp<WGPressedSapComponent>(used, out var sap))
            return;

        args.Handled = true;
        if (_mobState.IsDead(ent) || WorstBleed(ent) is not { } wound
            || !_bleeding.ReduceBleeding(wound.Owner, wound.Comp.BleedingSeverity, dressing: true))
        {
            _popup.PopupEntity(Loc.GetString("wg-diona-sap-no-wound"), ent, args.User);
            return;
        }

        _audio.PlayPvs(sap.Sound, ent);
        _popup.PopupEntity(Loc.GetString("wg-diona-sap-set"), ent, args.User);
        QueueDel(used);
    }

    /// <summary>The wound that bleeds the most on living flesh, of those a dressing can reach.</summary>
    private Entity<WoundBleedingComponent>? WorstBleed(EntityUid body)
    {
        Entity<WoundBleedingComponent>? worst = null;
        foreach (var (part, _) in _parts.GetBodyChildren(body))
        {
            if (!TryComp<WoundableComponent>(part, out var woundable) || !_prototypes.TryIndex(woundable.Profile, out var profile)
                || !profile.TreatmentCapabilities.Contains(TreatmentCapability.Biological)
                || !_bleeding.CanDressBleeding((part, woundable)))
                continue;

            foreach (var wound in _wounds.GetWounds((part, woundable)))
            {
                if (_bleeding.AllowsTopicalBleedReduction(wound) && TryComp<WoundBleedingComponent>(wound, out var bleeding) && bleeding.CurrentRate > (worst?.Comp.CurrentRate ?? 0f))
                    worst = (wound, bleeding);
            }
        }

        return worst;
    }

    #endregion
}
