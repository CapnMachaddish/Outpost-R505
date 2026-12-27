using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Content.Shared._WG.Intimacy;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Shared.Player;

namespace Content.Server._WG.Intimacy;

/// <summary>The key is bound to the exact belt instance, never its prototype or display name.</summary>
[RegisterComponent]
public sealed partial class WGInteractionGearComponent : Component
{
    [DataField(required: true)] public InteractionGear Kind;
    internal EntityUid? Key;
    internal EntityUid? Wearer;
    internal ICommonSession? WearerSession;
}

/// <summary>Manage worn equipment and belt ownership independently of open panels.</summary>
public sealed partial class InteractionGearSystem : EntitySystem
{
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private SharedGenitalsSystem _genitals = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private InventorySystem _inventory = default!;
    private TimeSpan _gearCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGInteractionGearComponent, BeingEquippedAttemptEvent>(OnEquip);
        SubscribeLocalEvent<WGInteractionGearComponent, BeingUnequippedAttemptEvent>(OnRemove);
        SubscribeLocalEvent<WGInteractionGearComponent, GotUnequippedEvent>(OnRemoved);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEquipment, GearFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyNsfwEnabled, GearFlag);
        Subs.CVar(_cfg, WolfgateCVars.AnatomyEnabled, GearFlag);
        Subs.CVar(_cfg, WolfgateCVars.IntimacyEnabled, GearFlag);
    }

    private void GearFlag(bool enabled)
    {
        if (enabled)
            return;
        var query = AllEntityQuery<WGInteractionGearComponent>();
        while (query.MoveNext(out var uid, out var item))
        {
            Unfasten(item);
            QueueDel(uid);
        }
    }

    private bool GearEnabled() => _genitals.AnatomyEnabled && _cfg.GetCVar(WolfgateCVars.IntimacyEnabled)
        && _cfg.GetCVar(WolfgateCVars.IntimacyEquipment);

    private bool UsesGear(EntityUid body) => GearEnabled() && EntityManager.System<IntimacySystem>().Eligible(body)
        && _consent.HasStrictConsent(body, "WGIntimacyGear");

    private void OnEquip(Entity<WGInteractionGearComponent> item, ref BeingEquippedAttemptEvent args)
    {
        if (args.Equipee != args.EquipTarget || !UsesGear(args.EquipTarget))
            args.Cancel();
    }

    private void OnRemove(Entity<WGInteractionGearComponent> item, ref BeingUnequippedAttemptEvent args)
    {
        if (item.Comp.Key != null && Bound(item.Comp))
            args.Cancel();
    }

    private void OnRemoved(Entity<WGInteractionGearComponent> item, ref GotUnequippedEvent args)
        => Unfasten(item.Comp);

    private static void Unfasten(WGInteractionGearComponent belt)
    {
        belt.Key = null;
        belt.Wearer = null;
        belt.WearerSession = null;
    }

    private bool Bound(WGInteractionGearComponent belt) =>
        belt.Key is { } key && !TerminatingOrDeleted(key) && belt.Wearer is { } wearer
        && belt.WearerSession?.AttachedEntity == wearer && !TerminatingOrDeleted(wearer)
        && GearEnabled() && _consent.HasMaster(wearer) && _consent.HasStrictConsent(wearer, IntimacySystem.Toggle)
        && _consent.HasStrictConsent(wearer, "WGIntimacyGear") && Belt(wearer) == belt;

    /// <summary>A lost key, changed body, or withdrawal of consent cannot trap a wearer.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _gearCheck)
            return;
        _gearCheck = _time.CurTime + TimeSpan.FromSeconds(1);
        var query = AllEntityQuery<WGInteractionGearComponent>();
        while (query.MoveNext(out var uid, out var item))
        {
            if (item.Key != null && !Bound(item))
                Unfasten(item);
            if (!GearEnabled())
                QueueDel(uid);
        }
    }

    private WGInteractionGearComponent? Belt(EntityUid body)
    {
        return _inventory.TryGetSlotEntity(body, "belt", out var item)
            && TryComp<WGInteractionGearComponent>(item, out var gear) && gear.Kind == InteractionGear.Belt ? gear : null;
    }

    internal bool Locked(EntityUid body) => GearEnabled() && Belt(body) is { Key: not null } belt && Bound(belt);

    internal bool Bell(EntityUid body) => UsesGear(body) && _inventory.TryGetSlotEntity(body, "neck", out var item)
        && (TryComp<WGInteractionGearComponent>(item, out var gear) && gear.Kind == InteractionGear.Bell
            || MetaData(item.Value).EntityPrototype?.ID == "WGMeridianClothingNeckCollarBell");

    private EntityUid? Held(EntityUid body, InteractionGear kind)
    {
        foreach (var item in _hands.EnumerateHeld(body))
        {
            if (TryComp<WGInteractionGearComponent>(item, out var gear) && gear.Kind == kind)
                return item;
        }
        return null;
    }

    internal bool GearMatches(EntityUid actor, EntityUid target, InteractionGear gear)
    {
        if (gear == InteractionGear.None)
            return true;
        return UsesGear(actor) && UsesGear(target)
            && (gear == InteractionGear.Bell ? Bell(actor) : Held(actor, gear) != null);
    }

    internal void Describe(EntityUid body, EntityUid partner, IntimacyView view)
    {
        if (!UsesGear(body))
            return;

        view.Equipment = true;
        view.WornBelt = Belt(body) != null;
        view.LockedBelt = Locked(body);
        var key = Held(body, InteractionGear.Key);
        view.HoldingKey = key != null && (!view.LockedBelt || Belt(body)?.Key == key);
        view.CanUnlockPartner = body != partner && Belt(partner) is { Key: { } otherKey } other
            && Bound(other) && _hands.IsHolding(body, otherKey);
    }

    /// <summary>Only the wearer locks a belt. They may hand the bound key to a partner or release it themselves.</summary>
    internal bool Handle(EntityUid body, EntityUid partner, ICommonSession player, IntimacyRequest ev)
    {
        if (!UsesGear(body) || !_blocker.CanInteract(body, body))
            return false;

        if (ev.Command == IntimacyCommand.UnlockPartner && body == partner)
            return false;

        var wearer = ev.Command == IntimacyCommand.UnlockPartner ? partner : body;
        if (Belt(wearer) is not { } belt || !UsesGear(wearer))
            return false;
        if (ev.Command == IntimacyCommand.Lock && belt.Key == null && Held(body, InteractionGear.Key) is { } key)
        {
            belt.Key = key;
            belt.Wearer = body;
            belt.WearerSession = player;
        }
        else if (belt.Key is { } bound && (ev.Command == IntimacyCommand.SafetyRelease
            || ev.Command is IntimacyCommand.Unlock or IntimacyCommand.UnlockPartner && _hands.IsHolding(body, bound)))
            Unfasten(belt);
        else
            return false;
        return true;
    }
}
