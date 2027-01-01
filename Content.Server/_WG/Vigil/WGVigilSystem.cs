using System.Linq;
using Content.Server._WG.Numob;
using Content.Server._WG.RMCCore.Deafness;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Explosion;
using Content.Shared._WG.Numob;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.Stealth;
using Content.Shared._WG.Vigil;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Audio;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Eye;
using Content.Shared.Ghost;
using Content.Shared.Localizations;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Vigil;

/// <summary>
/// Runs vigils. Sounds arrive as events other systems raise anyway, and are dropped at once while nobody keeps one.
/// What was sensed is told once a second, blurred, and without saying whose it was.
/// </summary>
public sealed partial class WGVigilSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private DeafnessSystem _deafness = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGVigilEyesSystem _eyes = default!;

    /// <summary>How far a push can shift someone before it counts as a step.</summary>
    private const float StepLength = 0.2f;

    /// <summary>Air thinner than this, in kilopascals, carries no sound.</summary>
    private const float ThinAir = 5f;

    private readonly HashSet<EntityUid> _keeping = new();
    private readonly HashSet<Entity<AmbientSoundComponent>> _machines = new();
    private readonly List<EntityUid> _hearing = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGVigilComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGVigilComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGVigilComponent, WGVigilActionEvent>(OnAction);
        SubscribeLocalEvent<WGVigilComponent, WGVigilDoAfterEvent>(OnKeptStill);
        SubscribeLocalEvent<WGVigilComponent, WGVigilEndedEvent>(OnEnded);

        SubscribeLocalEvent<WGVigilActiveComponent, MoveInputEvent>(OnMoveInput);
        SubscribeLocalEvent<WGVigilActiveComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<WGVigilActiveComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGVigilActiveComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGVigilActiveComponent, DownedEvent>(OnDowned);
        SubscribeLocalEvent<WGVigilActiveComponent, StunnedEvent>(OnStunned);

        SubscribeLocalEvent<MobFootstepEvent>(OnFootstep);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<MobGunHeardEvent>(OnGun);
        SubscribeLocalEvent<ExplosionShockwaveEvent>(OnBlast);
    }

    private void OnMapInit(Entity<WGVigilComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Action is { } action)
            _actions.AddAction(ent, ref ent.Comp.ActionEntity, action);
    }

    private void OnShutdown(Entity<WGVigilComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        Stop(ent, false);
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_keeping.Count == 0)
            return;

        foreach (var uid in _keeping.ToArray())
        {
            if (!TryComp<WGVigilActiveComponent>(uid, out var active) || !TryComp<WGVigilComponent>(uid, out var vigil))
            {
                _keeping.Remove(uid);
                continue;
            }

            if (_timing.CurTime < active.NextTell)
                continue;

            active.NextTell = _timing.CurTime + vigil.Interval;
            SenseMachines((uid, vigil), active);
            Tell((uid, vigil), active);
        }
    }

    private void OnAction(Entity<WGVigilComponent> ent, ref WGVigilActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGVigilActiveComponent>(ent))
            Stop(ent);
        else
            TryStart(ent);
    }

    /// <summary>Has someone go still. The vigil begins once they have been for long enough.</summary>
    public bool TryStart(Entity<WGVigilComponent> ent)
    {
        if (HasComp<WGVigilActiveComponent>(ent))
            return false;

        if (Refusal(ent) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.StillFor, new WGVigilDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            MultiplyDelay = false,
        });
    }

    /// <summary>Ends someone's vigil, if they keep one.</summary>
    public void Stop(EntityUid uid, bool popup = true)
    {
        if (!_keeping.Remove(uid))
            return;

        RemCompDeferred<WGVigilActiveComponent>(uid);
        if (popup)
            _popup.PopupEntity(Loc.GetString("wg-vigil-end"), uid, uid);
    }

    private void OnKeptStill(Entity<WGVigilComponent> ent, ref WGVigilDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || HasComp<WGVigilActiveComponent>(ent))
            return;

        args.Handled = true;
        if (Refusal(ent) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return;
        }

        var active = AddComp<WGVigilActiveComponent>(ent);
        active.EyesShut = ent.Comp.EyesShut;
        active.Spot = Transform(ent).LocalPosition;
        active.NextTell = _timing.CurTime + ent.Comp.Interval;
        Dirty(ent, active);
        _keeping.Add(ent);
        _eyes.Refresh(ent);
        _actions.SetToggled(ent.Comp.ActionEntity, true);
        _popup.PopupEntity(Loc.GetString("wg-vigil-start"), ent, ent);
    }

    /// <summary>Why someone can't keep a vigil now, as a message key, or null when they can.</summary>
    private string? Refusal(Entity<WGVigilComponent> ent)
    {
        if (!_mobs.IsAlive(ent) || _standing.IsDown(ent) || !_blocker.CanInteract(ent, null)
            || TryComp<CuffableComponent>(ent, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-vigil-not-free";

        if (!ent.Comp.ByEar)
            return null;

        if (HasComp<DeafComponent>(ent))
            return "wg-vigil-deaf";

        return CarriesSound(ent) ? null : "wg-vigil-no-air";
    }

    private void OnEnded(Entity<WGVigilComponent> ent, ref WGVigilEndedEvent args)
    {
        _keeping.Remove(ent);
        _actions.SetToggled(ent.Comp.ActionEntity, false);
    }

    private void OnMoveInput(Entity<WGVigilActiveComponent> ent, ref MoveInputEvent args)
    {
        if (args.HasDirectionalMovement)
            Stop(ent);
    }

    private void OnMove(Entity<WGVigilActiveComponent> ent, ref MoveEvent args)
    {
        if (args.ParentChanged || (args.NewPosition.Position - ent.Comp.Spot).LengthSquared() > StepLength * StepLength)
            Stop(ent);
    }

    private void OnDamaged(Entity<WGVigilActiveComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            Stop(ent);
    }

    private void OnMobState(Entity<WGVigilActiveComponent> ent, ref MobStateChangedEvent args)
    {
        Stop(ent);
    }

    private void OnDowned(Entity<WGVigilActiveComponent> ent, ref DownedEvent args)
    {
        Stop(ent);
    }

    private void OnStunned(Entity<WGVigilActiveComponent> ent, ref StunnedEvent args)
    {
        Stop(ent);
    }

    private void OnFootstep(ref MobFootstepEvent args)
    {
        Hear(args.Uid, WGVigilSounds.Running);
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        // Signs and light make no sound.
        if (!args.IsWhisper && args.Language.SpeechOverride.RequireSpeech)
            Hear(args.Source, WGVigilSounds.Voices);
    }

    private void OnGun(ref MobGunHeardEvent args)
    {
        if (_keeping.Count > 0 && !args.Quiet)
            Bang(_transform.GetMapCoordinates(args.Gun), 0f);
    }

    private void OnBlast(ref ExplosionShockwaveEvent args)
    {
        if (_keeping.Count > 0)
            Bang(args.Epicenter, args.Iterations);
    }

    private void Hear(EntityUid source, WGVigilSounds kind)
    {
        if (_keeping.Count == 0)
            return;

        foreach (var uid in _keeping)
        {
            if (TryComp<WGVigilComponent>(uid, out var vigil) && TryComp<WGVigilActiveComponent>(uid, out var active))
                Sense((uid, vigil), active, source, kind);
        }
    }

    /// <summary>Notes one thing for the next telling, if it is close enough and not hidden.</summary>
    private void Sense(Entity<WGVigilComponent> ent, WGVigilActiveComponent active, EntityUid source, WGVigilSounds kind)
    {
        if ((ent.Comp.Senses & kind) == 0 || source == ent.Owner || TerminatingOrDeleted(source))
            return;

        var here = _transform.GetMapCoordinates(ent);
        var there = _transform.GetMapCoordinates(source);
        var away = there.Position - here.Position;
        if (here.MapId != there.MapId || away.LengthSquared() > ent.Comp.Range * ent.Comp.Range || IsHidden(source))
            return;

        if (ent.Comp.ByEar && (!CarriesSound(ent) || !CarriesSound(source)))
            return;

        // Turned with the floor, so a turning ship doesn't smear it.
        var turned = (-_transform.GetWorldRotation(Transform(ent).ParentUid)).RotateVec(away);
        active.Contacts[source] = new WGVigilContact(turned + _random.NextAngle().ToVec() * _random.NextFloat(0f, ent.Comp.Rough), kind);
    }

    private void SenseMachines(Entity<WGVigilComponent> ent, WGVigilActiveComponent active)
    {
        if ((ent.Comp.Senses & WGVigilSounds.Machines) == 0)
            return;

        _machines.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Range, _machines, LookupFlags.Uncontained);
        foreach (var machine in _machines)
        {
            // A body's own noises, such as wings, aren't a machine's.
            if (machine.Comp.Enabled && !active.Contacts.ContainsKey(machine) && !HasComp<MobStateComponent>(machine))
                Sense(ent, active, machine, WGVigilSounds.Machines);
        }
    }

    private void Tell(Entity<WGVigilComponent> ent, WGVigilActiveComponent active)
    {
        if (active.Contacts.Count == 0)
            return;

        // Machines are always there, so they are the first to be left out.
        var contacts = active.Contacts.Values
            .OrderBy(contact => contact.Kind == WGVigilSounds.Machines)
            .ThenBy(contact => contact.Offset.LengthSquared())
            .Take(ent.Comp.Most)
            .ToList();
        active.Contacts.Clear();

        var ev = new WGVigilSensedEvent(contacts);
        RaiseLocalEvent(ent, ref ev);

        switch (ent.Comp.Tell)
        {
            case WGVigilTell.Ripples when TryComp<ActorComponent>(ent, out var actor):
                RaiseNetworkEvent(new WGVigilRipplesEvent { Ripples = contacts }, actor.PlayerSession);
                break;
            case WGVigilTell.Words:
                var nearest = contacts[0];
                var direction = _transform.GetWorldRotation(Transform(ent).ParentUid).RotateVec(nearest.Offset).GetDir();
                _popup.PopupEntity(Loc.GetString("wg-vigil-words", ("kind", nearest.Kind.ToString().ToLowerInvariant()),
                    ("direction", ContentLocalizationManager.FormatDirection(direction))), ent, ent);
                break;
        }
    }

    /// <summary>A gunshot or a blast ends every vigil kept by ear in reach of it, and leaves the listener deaf for a moment.</summary>
    private void Bang(MapCoordinates where, float reach)
    {
        if (!CarriesSound(where))
            return;

        _hearing.Clear();
        foreach (var uid in _keeping)
        {
            if (!TryComp<WGVigilComponent>(uid, out var vigil) || !vigil.ByEar)
                continue;

            var here = _transform.GetMapCoordinates(uid);
            if (here.MapId == where.MapId && (here.Position - where.Position).Length() <= vigil.Range + reach && CarriesSound(uid))
                _hearing.Add(uid);
        }

        foreach (var uid in _hearing)
        {
            Stop(uid);
            if (TryComp<WGVigilComponent>(uid, out var vigil))
                Deafen(uid, vigil.DeafenedFor);
        }
    }

    /// <summary>
    /// The game's own deafness, which ear protection prevents and which leaves any other deafness alone. Most bodies
    /// don't take that effect, so it is allowed for this one call and nothing else can deafen them because of it.
    /// </summary>
    private void Deafen(EntityUid uid, TimeSpan time)
    {
        if (!TryComp<StatusEffectsComponent>(uid, out var status))
            return;

        var lend = !status.AllowedEffects.Contains(_deafness.DeafKey);
        if (lend)
            status.AllowedEffects.Add(_deafness.DeafKey);

        _deafness.TryDeafen(uid, time, true, status);

        if (lend)
            status.AllowedEffects.Remove(_deafness.DeafKey);
    }

    /// <summary>Ghosts, admins out of sight, the phased and the cloaked never show, whatever noise they make.</summary>
    private bool IsHidden(EntityUid uid)
    {
        return HasComp<GhostComponent>(uid)
               || _cloaks.IsCloaked(uid)
               || (MetaData(uid).VisibilityMask & ~(int) (VisibilityFlags.Normal | VisibilityFlags.Subfloor | VisibilityFlags.WGAiUnseen | VisibilityFlags.WGAiFar)) != 0;
    }

    private bool CarriesSound(EntityUid uid) => _atmosphere.GetContainingMixture(uid) is { } air && air.Pressure >= ThinAir;

    private bool CarriesSound(MapCoordinates where)
    {
        EntityUid? grid = null;
        var tile = Vector2i.Zero;
        if (_maps.TryFindGridAt(where, out var found, out var mapGrid))
        {
            grid = found;
            tile = _maps.WorldToTile(found, mapGrid, where.Position);
        }

        EntityUid? map = _maps.GetMapOrInvalid(where.MapId);
        return _atmosphere.GetTileMixture(grid, map, tile) is { } air && air.Pressure >= ThinAir;
    }
}
