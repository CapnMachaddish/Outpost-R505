using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Logs;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Radiation.Components;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Actions;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Radiation.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The vent's purge. The component arrives on a body with a fitted WGMoyoVent organ (its onAdd) and leaves with
/// it; the action it adds opens past the radiation or toxin threshold, and using it dumps the load into the air as
/// a radiation burst, with a cloud of ink over it. The body's own radiation receiver is off for the burst, so it
/// does not breathe its own dose straight back in. A body in a toxic coma cannot use the action, so the vent fires
/// on its own there, on the same cooldown.
/// </summary>
public sealed partial class WGMoyoPurgeSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SmokeSystem _smoke = default!;
    [Dependency] private WolfmedDamageableSystem _damageable = default!;
    [Dependency] private WolfmedRadiationSystem _radiation = default!;
    [Dependency] private WolfmedToxinSystem _toxin = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoPurgeComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGMoyoPurgeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMoyoPurgeComponent, WGMoyoPurgeActionEvent>(OnPurge);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMoyoPurgeComponent>();
        while (query.MoveNext(out var uid, out var purge))
        {
            if (purge.RestoreReceiverAt is { } restoreAt && now >= restoreAt)
            {
                purge.RestoreReceiverAt = null;
                EnsureComp<RadiationReceiverComponent>(uid);
            }

            if (now < purge.NextUpdate)
                continue;

            purge.NextUpdate = now + purge.UpdateInterval;
            if (purge.ActionEntity is not { } action)
                continue;

            var load = MathF.Max(_radiation.GetRadiation(uid), _toxin.GetLoad(uid));
            _actions.SetEnabled(action, load >= purge.Threshold);

            // The reflex: a body too far under to use the action vents on its own, as soon as the cooldown allows.
            if (load >= purge.Threshold && _toxin.InComa(uid) && _actions.TryGetActionData(action, out var data) &&
                (data.Cooldown is not { } cooldown || cooldown.End <= now) && TryPurge((uid, purge), reflex: true))
                _actions.StartUseDelay(action);
        }
    }

    private void OnStartup(Entity<WGMoyoPurgeComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.UpdateInterval;
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGMoyoPurgeComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        // Deleted here, server-side, rather than marked temporary: the shared system would also queue the deletion on
        // the client, which logs an error. The next grant spawns a fresh one, so nothing is left orphaned.
        if (ent.Comp.ActionEntity is { } action)
        {
            _actions.RemoveAction(ent, action);
            QueueDel(action);
        }
        ent.Comp.ActionEntity = null;

        // The vent went mid-burst: the body gets its receiver back now rather than never.
        if (ent.Comp.RestoreReceiverAt != null)
            EnsureComp<RadiationReceiverComponent>(ent);
        ent.Comp.RestoreReceiverAt = null;
    }

    private void OnPurge(Entity<WGMoyoPurgeComponent> ent, ref WGMoyoPurgeActionEvent args)
    {
        if (args.Handled)
            return;

        // Not handled for a dry heave: no cooldown.
        if (TryPurge(ent, reflex: false))
            args.Handled = true;
    }

    /// <summary>Vents the load into the air; false, with a word to the body, when there is under a point to vent.</summary>
    private bool TryPurge(Entity<WGMoyoPurgeComponent> ent, bool reflex)
    {
        var purge = ent.Comp;
        var radiation = _radiation.GetRadiation(ent) * purge.RadiationFraction;
        var poison = _toxin.GetLoad(ent) * purge.PoisonFraction;
        var total = radiation + poison;
        if (total < 1f)
        {
            if (!reflex)
                _popup.PopupEntity(Loc.GetString("wg-moyo-purge-nothing"), ent, ent);
            return false;
        }

        var vented = new DamageSpecifier();
        if (radiation > 0f)
            vented.DamageDict[WolfmedRadiationSystem.Radiation] = FixedPoint2.New(-radiation);
        if (poison > 0f)
            vented.DamageDict[WolfmedToxinSystem.Poison] = FixedPoint2.New(-poison);
        _damageable.ChangeDamage(ent.Owner, vented, ignoreResistances: true, interruptsDoAfters: false);

        // The grid position, not the inside of a locker the Moyo is folded into.
        var coordinates = _transform.GetMoverCoordinates(ent);
        var burst = SpawnAttachedTo(purge.Burst, coordinates);
        var source = EnsureComp<RadiationSourceComponent>(burst);
        source.Intensity = Math.Clamp(total / purge.LoadPerIntensity, purge.MinIntensity, purge.MaxIntensity);
        source.Slope = source.Intensity / MathF.Max(purge.BurstRange, 0.1f);
        EnsureComp<TimedDespawnComponent>(burst).Lifetime = purge.BurstSeconds;

        // A second purge inside the window pushes the receiver's return out rather than letting it lapse mid-burst.
        if (RemComp<RadiationReceiverComponent>(ent) || purge.RestoreReceiverAt != null)
            purge.RestoreReceiverAt = _timing.CurTime + TimeSpan.FromSeconds(purge.BurstSeconds + 0.5);

        var ink = SpawnAttachedTo(purge.Ink, coordinates);
        _smoke.StartSmoke(ink, new Solution(purge.InkReagent, FixedPoint2.New(purge.InkAmount)), purge.InkSeconds,
            purge.InkSpread);

        _audio.PlayPvs(purge.Sound, ent);
        _popup.PopupEntity(Loc.GetString(reflex ? "wg-moyo-purge-reflex" : "wg-moyo-purge-self"), ent, ent,
            PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-moyo-purge-others", ("name", Identity.Entity(ent, EntityManager))), ent,
            Filter.PvsExcept(ent), true, PopupType.MediumCaution);
        var how = reflex ? " by reflex" : "";
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(ent):user} purged {radiation:F0} radiation and {poison:F0} toxin into the air{how}");
        return true;
    }
}
