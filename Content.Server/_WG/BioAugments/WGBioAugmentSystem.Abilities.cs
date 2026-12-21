using System.Linq;
using System.Numerics;
using Content.Server.Body.Components;
using Content.Shared.Actions;
using Content.Shared.Localizations;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Robust.Shared.Map;
using Robust.Shared.Spawners;
using Content.Shared._WG.BioAugments;

namespace Content.Server._WG.BioAugments;

public sealed partial class WGBioAugmentSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string Molt = "WGChimeraMolt";
    private const string Surge = "WGAdrenalGlands";
    private const string Clot = "WGCoagulantGlands";
    private const string Sense = "WGPulseSense";

    private void InitializeAbilities()
    {
        SubscribeLocalEvent<WGBioHostComponent, WGChimeraMoltEvent>(OnMolt);
        SubscribeLocalEvent<WGBioHostComponent, WGChimeraPounceEvent>(OnPounce);
        SubscribeLocalEvent<WGBioHostComponent, WGChimeraBileEvent>(OnBile);
        SubscribeLocalEvent<WGBioHostComponent, WGChimeraShriekEvent>(OnShriek);
        SubscribeLocalEvent<WGChimeraBileComponent, ProjectileHitEvent>(OnBileHit);
        SubscribeLocalEvent<WGBioHostComponent, MobStateChangedEvent>(OnMoltState);
        SubscribeLocalEvent<WGBioHostComponent, WGBioSurgeEvent>(OnSurge);
        SubscribeLocalEvent<WGBioHostComponent, WGBioClotEvent>(OnClot);
        SubscribeLocalEvent<WGBioHostComponent, WGBioSenseEvent>(OnSense);
        SubscribeLocalEvent<WGBioHostComponent, WGBioSpinesEvent>(OnSpines);
        SubscribeLocalEvent<WGBioHostComponent, WGBioTendrilEvent>(OnTendril);
        SubscribeLocalEvent<WGBioHostComponent, WGBioTransfusionEvent>(OnTransfusion);
        SubscribeLocalEvent<WGBioHostComponent, WGBioAcidEvent>(OnAcid);
        SubscribeLocalEvent<WGBioHostComponent, WGBioShroudEvent>(OnShroud);
        SubscribeLocalEvent<WGBioHostComponent, WGBioBoilEvent>(OnBoil);
        SubscribeLocalEvent<WGBioHostComponent, WGChimeraArmBladeEvent>(OnArmBlade);
        SubscribeLocalEvent<WGBioHostComponent, WGChimeraSnatchEvent>(OnSnatch);
        SubscribeLocalEvent<WGChimeraSnatchComponent, TimedDespawnEvent>(OnSnatchImpact);
        SubscribeLocalEvent<WGBioHostComponent, WGRibRampartEvent>(OnRampart);
        SubscribeLocalEvent<WGBioHostComponent, WGBioRuptureEvent>(OnRupture);
        SubscribeLocalEvent<WGBioRuptureComponent, TimedDespawnEvent>(OnRuptureImpact);
        SubscribeLocalEvent<WGBioHostComponent, ComponentShutdown>(OnHostShutdown);
        SubscribeLocalEvent<WGBioSecretionComponent, ComponentShutdown>(OnSecretionShutdown);
    }

    /// <summary>Keep action entities through dormancy so cooldowns and hotbar slots survive.</summary>
    private void GrantAbilities(EntityUid uid, WGBioHostComponent host)
    {
        foreach (var (id, action) in host.Actions.ToArray())
        {
            if (host.Reserve.Stages.ContainsKey(id) && Exists(action))
                continue;

            QueueDel(action);
            host.Actions.Remove(id);
        }

        foreach (var (id, stage) in host.Reserve.Stages)
        {
            var actions = _proto.Index<WGBioAugmentPrototype>(id).Actions;
            if (actions.Length == 0)
                continue;

            // Target range is read from the prototype on the client.
            var prototype = actions[Math.Min(stage, actions.Length) - 1].Id;
            (TimeSpan Start, TimeSpan End)? cooldown = null;
            if (host.Actions.TryGetValue(id, out var current))
            {
                if (MetaData(current).EntityPrototype?.ID == prototype)
                    continue;

                if (_actions.TryGetActionData(current, out var action))
                    cooldown = action.Cooldown;
                QueueDel(current);
                host.Actions.Remove(id);
            }

            if (_actions.AddAction(uid, prototype) is { } added)
            {
                host.Actions[id] = added;
                if (cooldown is { } delay && delay.End > _time.CurTime)
                    _actions.SetCooldown(added, delay.Start, delay.End);
            }
        }
    }

    private void OnHostShutdown(Entity<WGBioHostComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
        {
            RemComp<WGChimeraAppearanceComponent>(ent);
            if (RemComp<WGChimeraMoltComponent>(ent))
                _speed.RefreshMovementSpeedModifiers(ent);
        }
        QueueDel(ent.Comp.ArmBlade);
        QueueDel(ent.Comp.Pounce);
        QueueDel(ent.Comp.SurgeVisual);
        foreach (var action in ent.Comp.Actions.Values)
            QueueDel(action);
    }

    /// <summary>Empty or suppressed hosts lose access immediately, including a running sprint boost.</summary>
    private void RefreshAbilities(WGBioHostComponent host, WGBioStatusComponent status)
    {
        var enabled = host.Reserve is { Fuel: > 0, DormantTicks: 0 };
        foreach (var action in host.Actions.Values)
            _actions.SetEnabled(action, enabled);
        if (!enabled || Level(host, Sense) == 0)
        {
            host.SenseUntil = TimeSpan.Zero;
            status.Pulses = Array.Empty<WGBioPulse>();
        }
        if (!enabled || host.SurgeUntil <= _time.CurTime || Level(host, Surge) == 0)
        {
            host.SurgeUntil = TimeSpan.Zero;
            QueueDel(host.SurgeVisual);
            host.SurgeVisual = null;
        }
        status.Surge = host.SurgeUntil == TimeSpan.Zero ? 0 : Level(host, Surge);
    }

    private int ActiveStage(Entity<WGBioHostComponent> ent, string mutation) =>
        ent.Comp.Sleeping || ent.Comp.Reserve.Fuel == 0 || !_mobs.IsAlive(ent)
            ? 0 : Level(ent.Comp, mutation);

    /// <summary>Show the activated mutation above the caster for nearby observers.</summary>
    private void ShowCast(EntityUid caster, string power) =>
        SpawnAttachedTo("WGBioCast" + power, new EntityCoordinates(caster, Vector2.Zero));

    /// <summary>Keep enough serum in the host to sustain the form after payment.</summary>
    private void OnMolt(Entity<WGBioHostComponent> ent, ref WGChimeraMoltEvent args)
    {
        const int cost = 10;
        if (args.Handled || ActiveStage(ent, Molt) == 0 || ent.Comp.MoltUntil > _time.CurTime ||
            _containers.IsEntityInContainer(ent.Owner))
            return;

        if (ent.Comp.Reserve.Fuel <= cost * WGBioReserve.Units)
        {
            _popup.PopupEntity(Loc.GetString("wg-chimera-molt-low"), ent, ent);
            return;
        }

        if (Spend(ent, args, cost, "Molt", Begin, sound: "Boil"))
            _popup.PopupEntity(Loc.GetString("wg-chimera-molt-start"), ent, ent);

        bool Begin()
        {
            ent.Comp.MoltUntil = _time.CurTime + TimeSpan.FromSeconds(12);
            return true;
        }
    }

    /// <summary>Collapse immediately on incapacitation, even if the body revives before the next tick.</summary>
    private void OnMoltState(Entity<WGBioHostComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive || ent.Comp.MoltUntil == TimeSpan.Zero && ent.Comp.ArmBlade == null)
            return;

        ent.Comp.MoltUntil = TimeSpan.Zero;
        Refresh(ent, ent.Comp);
    }

    /// <summary>Reconcile the visible form with expiry, suppression, blood loss and live DNA edits.</summary>
    private void RefreshMolt(Entity<WGBioHostComponent> ent)
    {
        var stage = ent.Comp.MoltUntil > _time.CurTime ? ActiveStage(ent, Molt) : 0;
        if (ent.Comp.ArmBlade is { } blade &&
            (!Exists(blade) || ActiveStage(ent, ArmBlade) == 0))
        {
            QueueDel(blade);
            ent.Comp.ArmBlade = null;
        }

        if (stage > 0)
        {
            if (!Exists(ent.Comp.Pounce))
                ent.Comp.Pounce = _actions.AddAction(ent.Owner, "WGActionChimeraPounce");

            var form = EnsureComp<WGChimeraMoltComponent>(ent);
            if (form.Stage != stage)
            {
                form.Stage = stage;
                Dirty(ent, form);
            }
            return;
        }

        ent.Comp.MoltUntil = TimeSpan.Zero;
        if (ent.Comp.Pounce is { } pounce)
        {
            _actions.RemoveAction(pounce);
            QueueDel(pounce);
            ent.Comp.Pounce = null;
        }
        if (RemComp<WGChimeraMoltComponent>(ent) && _mobs.IsAlive(ent))
            _popup.PopupEntity(Loc.GetString("wg-chimera-molt-end"), ent, ent);
    }

    private void OnSurge(Entity<WGBioHostComponent> ent, ref WGBioSurgeEvent args)
    {
        if (args.Handled || ActiveStage(ent, Surge) == 0 || ent.Comp.SurgeUntil > _time.CurTime)
            return;

        args.Handled = true;
        ent.Comp.SurgeUntil = _time.CurTime + TimeSpan.FromSeconds(6);
        ent.Comp.SurgeVisual = SpawnAttachedTo("WGBioRush", new EntityCoordinates(ent, Vector2.Zero));
        ShowCast(ent, "Surge");
        Refresh(ent, ent.Comp);
        _popup.PopupEntity(Loc.GetString("wg-bio-surge-start"), ent, ent);
    }

    private void OnClot(Entity<WGBioHostComponent> ent, ref WGBioClotEvent args)
    {
        var stage = ActiveStage(ent, Clot);
        if (args.Handled || stage == 0)
            return;

        args.Handled = _bleeding.ApplyReagentBleeding(ent, -0.5f * stage);
        if (args.Handled)
            ShowCast(ent, "Clot");
        _popup.PopupEntity(Loc.GetString(args.Handled ? "wg-bio-clot-applied" : "wg-bio-clot-none"), ent, ent);
    }

    private void OnSense(Entity<WGBioHostComponent> ent, ref WGBioSenseEvent args)
    {
        var stage = ActiveStage(ent, Sense);
        if (args.Handled || stage == 0)
            return;

        args.Handled = true;
        ShowCast(ent, "Sense");
        ent.Comp.SenseUntil = _time.CurTime + TimeSpan.FromSeconds(3 + 3 * stage);
        var (count, nearest) = SamplePulses(ent, stage);
        var message = count == 0 ? Loc.GetString("wg-bio-sense-none")
            : nearest.Length() < 0.5f ? Loc.GetString("wg-bio-sense-here", ("count", count))
            : Loc.GetString("wg-bio-sense-found", ("count", count), ("distance", (int) MathF.Round(nearest.Length())),
                ("direction", ContentLocalizationManager.FormatDirection(nearest.GetDir())));
        _popup.PopupEntity(message, ent, ent);
    }

    /// <summary>Sample once per second while active and clear stale marks even when the host falls unconscious.</summary>
    private void UpdateSense(Entity<WGBioHostComponent> ent, TimeSpan now)
    {
        var stage = ActiveStage(ent, Sense);
        if (now >= ent.Comp.SenseUntil || stage == 0)
        {
            ent.Comp.SenseUntil = TimeSpan.Zero;
            var status = Comp<WGBioStatusComponent>(ent);
            status.Pulses = Array.Empty<WGBioPulse>();
            Dirty(ent, status);
            return;
        }

        if (now >= ent.Comp.NextSense)
            SamplePulses(ent, stage);
    }

    private (int Count, Vector2 Nearest) SamplePulses(Entity<WGBioHostComponent> ent, int stage)
    {
        ent.Comp.NextSense = _time.CurTime + TimeSpan.FromSeconds(1);
        var pulses = new List<WGBioPulse>();
        var report = FindPulses(ent, 2 + 4 * stage, pulses);
        var status = Comp<WGBioStatusComponent>(ent);
        if (!status.Pulses.SequenceEqual(pulses))
        {
            status.Pulses = pulses.ToArray();
            Dirty(ent, status);
        }
        return report;
    }

    /// <summary>Locate heartbeats through walls, including patients in critical condition.</summary>
    internal (int Count, Vector2 Nearest) FindPulses(EntityUid uid, float range, List<WGBioPulse>? pulses = null)
    {
        var origin = _transform.GetMapCoordinates(uid);
        var count = 0;
        var nearest = Vector2.Zero;
        var closest = range * range;
        foreach (var target in _lookup.GetEntitiesInRange<MobStateComponent>(origin, range))
        {
            if (target.Owner == uid || !HasComp<BloodstreamComponent>(target.Owner)
                || _mobs.IsDead(target.Owner) || _life.InArrest(target.Owner))
                continue;

            var location = _transform.GetMapCoordinates(target.Owner);
            var offset = location.Position - origin.Position;
            var distance = offset.LengthSquared();
            if (distance > range * range)
                continue;

            pulses?.Add(new WGBioPulse(location, _mobs.IsCritical(target.Owner)));
            count++;
            if (distance <= closest)
            {
                closest = distance;
                nearest = offset;
            }
        }
        return (count, nearest);
    }
}
