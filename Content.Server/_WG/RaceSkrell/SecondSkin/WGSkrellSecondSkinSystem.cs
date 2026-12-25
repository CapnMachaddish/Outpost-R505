using Content.Server._WG.Liquids;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Carrying;
using Content.Shared._WG.PlayerAsk;
using Content.Shared._WG.RaceSkrell.SecondSkin;
using Content.Shared.Armor;
using Content.Shared.Atmos.Components;
using Content.Shared.Carrying;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.SecondSkin;

/// <summary>
/// The Second Skin: a coat of mucus a Skrell spreads on itself or on someone who agrees. It softens blows and cuts until it
/// is used up, puts flames out faster and leaves nothing to hold on to.
/// </summary>
public sealed partial class WGSkrellSecondSkinSystem : SharedWGSkrellSecondSkinSystem
{
    [Dependency] private FlammableSystem _fire = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private WGCoatingSystem _coats = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGSkrellDepthSystem _depth = default!;
    [Dependency] private WGSkrellMindSystem _minds = default!;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);
    private static readonly Color Tint = Color.FromHex("#d9f4ec");
    private static readonly string[] Softened = { "Blunt", "Slash" };
    private static readonly string[] ArmorTypes = { "Blunt", "Slash", "Piercing" };

    /// <summary>A coat or a jacket that lets through more than this share of a blow is no armor.</summary>
    private const float ArmorLine = 0.9f;

    private TimeSpan _nextLook;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellMucusComponent, WGSkrellSecondSkinActionEvent>(OnAction);
        SubscribeLocalEvent<WGSkrellMucusComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGSkrellMucusComponent, WGSkrellSecondSkinDoAfterEvent>(OnSpread);
        SubscribeLocalEvent<WGSkrellSecondSkinComponent, DamageModifyEvent>(OnDamageModify);
        SubscribeLocalEvent<WGSkrellSecondSkinComponent, DidEquipEvent>(OnEquipped);
        SubscribeLocalEvent<WGSkrellSecondSkinComponent, WGScentWashedEvent>(OnWashed);
        SubscribeLocalEvent<WGSkrellSecondSkinComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGSkrellSecondSkinComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSkrellSecondSkinComponent, CarryDoAfterEvent>(OnLifted, before: new[] { typeof(CarryingSystem) });
    }

    #region Spreading it

    private void OnAction(Entity<WGSkrellMucusComponent> ent, ref WGSkrellSecondSkinActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryOffer(ent, args.Target);
    }

    /// <summary>Begins to coat the Skrell itself, or asks someone else whether they want a coat.</summary>
    public bool TryOffer(Entity<WGSkrellMucusComponent> ent, EntityUid target)
    {
        var reason = Refusal(ent, target);
        if (reason == null && target != ent.Owner && !_ask.TryAsk(ent, target, ent.Comp.AskAlert, ent.Comp.AskTime))
            reason = Loc.GetString("wg-second-skin-asked", ("friend", Identity.Entity(target, EntityManager)));

        if (reason != null)
        {
            Popup.PopupEntity(reason, ent, ent);
            return false;
        }

        if (target == ent.Owner)
            return Spread(ent, target, ent.Comp.SelfTime);

        Popup.PopupEntity(Loc.GetString("wg-second-skin-ask-self", ("friend", Identity.Entity(target, EntityManager))), ent, ent);
        Popup.PopupEntity(Loc.GetString("wg-second-skin-ask-friend", ("skrell", Identity.Entity(ent, EntityManager))), ent, target);
        return true;
    }

    private string? Refusal(Entity<WGSkrellMucusComponent> ent, EntityUid target)
    {
        if (!_minds.CanUse(ent.Owner, WGSkrellPower.SecondSkin, out var numbers, out var reason))
            return reason;

        if (_minds.CannotTouch(ent, target, numbers) is { } far)
            return far;

        // Someone who is dead or has no player is asked like anyone else, and doesn't answer.
        if (!HasComp<HumanoidAppearanceComponent>(target))
            return Loc.GetString("wg-second-skin-no-skin");

        // Everyone can see what they wear.
        if (!_inventory.TryGetSlotEntity(target, "outerClothing", out var worn) || !RubsOff(worn.Value))
            return null;

        return Loc.GetString(target == ent.Owner ? "wg-second-skin-armor-self" : "wg-second-skin-armor",
            ("friend", Identity.Entity(target, EntityManager)));
    }

    private void OnAccepted(Entity<WGSkrellMucusComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.AskAlert)
            return;

        if (Refusal(ent, args.Asked) is { } reason)
        {
            Popup.PopupEntity(reason, ent, ent);
            Popup.PopupEntity(Loc.GetString("wg-second-skin-failed"), args.Asked, args.Asked);
            return;
        }

        Spread(ent, args.Asked, ent.Comp.FriendTime);
    }

    private bool Spread(Entity<WGSkrellMucusComponent> ent, EntityUid target, TimeSpan time)
    {
        var numbers = _minds.GetNumbers(ent.Owner, WGSkrellPower.SecondSkin);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, time, new WGSkrellSecondSkinDoAfterEvent(), ent, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = numbers?.Reach,
        });
    }

    private void OnSpread(Entity<WGSkrellMucusComponent> ent, ref WGSkrellSecondSkinDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target || TerminatingOrDeleted(target))
            return;

        args.Handled = true;
        if (Refusal(ent, target) is { } reason)
        {
            Popup.PopupEntity(reason, ent, ent);
            return;
        }

        _minds.Pay(ent, _minds.GetNumbers(ent.Owner, WGSkrellPower.SecondSkin)?.Water ?? 0f);
        _minds.StartWait(ent.Owner, WGSkrellPower.SecondSkin);
        Coat(target, ent.Comp);
        Popup.PopupEntity(Loc.GetString("wg-second-skin-on"), target, target);
        if (target == ent.Owner)
            return;

        Popup.PopupEntity(Loc.GetString("wg-second-skin-on-friend", ("friend", Identity.Entity(target, EntityManager))), ent, ent);
        _depth.Gain(ent, WGSkrellInsight.SecondSkin);
    }

    /// <summary>Puts a fresh coat on someone. It takes the place of an old one and never adds to it.</summary>
    public void Coat(EntityUid uid, WGSkrellMucusComponent mucus)
    {
        var skin = EnsureComp<WGSkrellSecondSkinComponent>(uid);
        _coats.DryMucus(uid, skin.Until);
        skin.Until = _timing.CurTime + mucus.Lasts;
        skin.Left = mucus.Soaks;
        skin.Guard = mucus.Guard;
        skin.Shock = mucus.Shock;
        _coats.ShineWithMucus(uid, Tint, skin.Until);

        if (SlipsAway(uid) && TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(uid, pullable);
    }

    #endregion

    #region Wearing it

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        var query = EntityQueryEnumerator<WGSkrellSecondSkinComponent>();
        while (query.MoveNext(out var uid, out var skin))
        {
            if (now >= skin.Until)
            {
                End(uid, "wg-second-skin-dried");
                continue;
            }

            // Whatever goes over it, or a rinse, takes the shine and not the coat.
            _coats.ShineWithMucus(uid, Tint, skin.Until);
            if (TryComp<FlammableComponent>(uid, out var fire) && fire.OnFire)
                _fire.AdjustFireStacks(uid, fire.FirestackFade * (fire.Resisting ? 15f : 1f), fire);
        }
    }

    private void OnDamageModify(Entity<WGSkrellSecondSkinComponent> ent, ref DamageModifyEvent args)
    {
        var damage = new DamageSpecifier(args.Damage);
        if (damage.DamageDict.TryGetValue("Shock", out var shock) && shock > FixedPoint2.Zero)
            damage.DamageDict["Shock"] = shock * ent.Comp.Shock;

        // A bullet goes straight through, blunt ones too.
        if (ent.Comp.Left > 0f && !HasComp<ProjectileComponent>(args.Tool))
        {
            foreach (var type in Softened)
            {
                if (!damage.DamageDict.TryGetValue(type, out var amount) || amount <= FixedPoint2.Zero)
                    continue;

                var taken = Math.Min(ent.Comp.Left, amount.Float() * ent.Comp.Guard);
                ent.Comp.Left -= taken;
                damage.DamageDict[type] = amount - FixedPoint2.New(taken);
            }

            if (ent.Comp.Left <= 0f)
                End(ent, "wg-second-skin-used-up");
        }

        args.Damage = damage;
    }

    private void OnEquipped(Entity<WGSkrellSecondSkinComponent> ent, ref DidEquipEvent args)
    {
        if (args.SlotFlags.HasFlag(SlotFlags.OUTERCLOTHING) && RubsOff(args.Equipment))
            End(ent, "wg-second-skin-rubbed-off");
    }

    /// <summary>Whether a garment is a hardsuit or armor, which rubs the coat off.</summary>
    private bool RubsOff(EntityUid item)
    {
        if (HasComp<PressureProtectionComponent>(item))
            return true;

        if (!TryComp<ArmorComponent>(item, out var armor))
            return false;

        foreach (var type in ArmorTypes)
        {
            if (armor.Modifiers.Coefficients.TryGetValue(type, out var coefficient) && coefficient < ArmorLine
                || armor.Modifiers.FlatReduction.TryGetValue(type, out var flat) && flat > 0f)
                return true;
        }

        return false;
    }

    private void OnWashed(Entity<WGSkrellSecondSkinComponent> ent, ref WGScentWashedEvent args)
    {
        End(ent, "wg-second-skin-washed");
    }

    // Lifting someone who stands is dragging them too.
    private void OnLifted(Entity<WGSkrellSecondSkinComponent> ent, ref CarryDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !SlipsAway(ent))
            return;

        args.Handled = true;
        Popup.PopupEntity(Loc.GetString("wg-second-skin-slips", ("wearer", Identity.Entity(ent, EntityManager))), ent, args.User);
    }

    private void OnExamined(Entity<WGSkrellSecondSkinComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-second-skin-examine", ("wearer", Identity.Entity(ent, EntityManager))));
    }

    private void End(EntityUid uid, string line)
    {
        Popup.PopupEntity(Loc.GetString(line), uid, uid);
        RemCompDeferred<WGSkrellSecondSkinComponent>(uid);
    }

    private void OnShutdown(Entity<WGSkrellSecondSkinComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _coats.DryMucus(ent, ent.Comp.Until);
    }

    #endregion
}
