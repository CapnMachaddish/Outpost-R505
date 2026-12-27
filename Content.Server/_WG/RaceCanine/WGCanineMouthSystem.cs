using Content.Server.Nutrition.EntitySystems;
using Content.Server.Speech.Components;
using Content.Shared._WG.RaceCanine.Mouth;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Popups;
using Content.Shared.Standing;

namespace Content.Server._WG.RaceCanine;

/// <summary>What a Canine can use its body and its mouth for right now, and what a full mouth stops.</summary>
public sealed partial class WGCanineMouthSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private FoodSystem _food = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMouthFullComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGMouthFullComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMouthFullComponent, IngestionAttemptEvent>(OnIngest);
    }

    private void OnStartup(Entity<WGMouthFullComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.Mumbles = !HasComp<MumbleAccentComponent>(ent);
        if (ent.Comp.Mumbles)
            EnsureComp<MumbleAccentComponent>(ent);

        _alerts.ShowAlert(ent, ent.Comp.Alert);
    }

    private void OnShutdown(Entity<WGMouthFullComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (ent.Comp.Mumbles)
            RemComp<MumbleAccentComponent>(ent);

        _alerts.ClearAlert(ent, ent.Comp.Alert);
    }

    private void OnIngest(Entity<WGMouthFullComponent> ent, ref IngestionAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-canine-refuse-mouth-full"), ent, ent);
    }

    /// <summary>Whether a Canine is up, awake and free to act, telling it why not if asked to.</summary>
    public bool CanAct(EntityUid uid, bool popup = true)
    {
        return Allow(uid, BodyRefusal(uid), popup);
    }

    /// <summary>Whether a Canine can act and has nothing in or over its mouth, telling it why not if asked to.</summary>
    public bool CanBite(EntityUid uid, bool popup = true)
    {
        return Allow(uid, BodyRefusal(uid) ?? MouthRefusal(uid), popup);
    }

    private bool Allow(EntityUid uid, string? refusal, bool popup)
    {
        if (refusal == null)
            return true;

        if (popup)
            _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    private string? BodyRefusal(EntityUid uid)
    {
        if (!_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid))
            return "wg-canine-refuse-out";

        if (_standing.IsDown(uid))
            return "wg-canine-refuse-down";

        return TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract ? "wg-canine-refuse-cuffed" : null;
    }

    private string? MouthRefusal(EntityUid uid)
    {
        if (HasComp<WGMouthFullComponent>(uid))
            return "wg-canine-refuse-mouth-full";

        return _inventory.TryGetSlotEntity(uid, "mask", out _) || _food.IsMouthBlocked(uid) ? "wg-canine-refuse-mouth-covered" : null;
    }
}
