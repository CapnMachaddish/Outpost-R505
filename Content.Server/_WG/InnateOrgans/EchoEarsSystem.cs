using Content.Server._WG.MeridianTraits;
using Content.Server._WG.Numob;
using Content.Server._WG.RMCCore.Deafness;
using Content.Server._WG.Wolfmed.Body;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Starlight.NullSpace;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared.Actions;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>Echolocation: a click tells its maker where creatures are, and too many shots nearby deafen them.</summary>
public sealed partial class EchoEarsSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private BlurryVisionSystem _blur = default!;
    [Dependency] private DeafnessSystem _deafness = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    private readonly HashSet<Entity<MobStateComponent>> _near = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEchoEarsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGEchoEarsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGEchoEarsComponent, WGEchoActionEvent>(OnEcho);
        SubscribeLocalEvent<WGEchoEarsComponent, GetBlurEvent>(OnGetBlur);
        SubscribeLocalEvent<MobGunHeardEvent>(OnGunHeard);
    }

    private void OnMapInit(Entity<WGEchoEarsComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGEchoEarsComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        Recover(ent);
    }

    private void OnGetBlur(Entity<WGEchoEarsComponent> ent, ref GetBlurEvent args)
    {
        if (ent.Comp.OverloadedUntil != null)
            args.Blur += ent.Comp.OverloadBlur;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGEchoEarsComponent>();
        while (query.MoveNext(out var uid, out var ears))
        {
            if (ears.OverloadedUntil <= _timing.CurTime)
                Recover((uid, ears));
        }
    }

    private void Recover(Entity<WGEchoEarsComponent> ent)
    {
        if (ent.Comp.OverloadedUntil == null)
            return;

        ent.Comp.OverloadedUntil = null;
        // Left alone where something else deafens it too, which lifts its own.
        if (!HasComp<WolfmedMissingEarsComponent>(ent) && !HasComp<WGPermanentDeafComponent>(ent)
            && !_status.HasStatusEffect(ent, "Deaf") && !_status.HasStatusEffect(ent, "Unconscious"))
            RemComp<DeafComponent>(ent);
        _blur.UpdateBlurMagnitude(ent.Owner);
    }

    private void OnEcho(Entity<WGEchoEarsComponent> ent, ref WGEchoActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryClick(ent);
    }

    /// <summary>Clicks and listens, unless they are deaf or in a vacuum. A quiet click is faint, and doesn't say why it can't.</summary>
    public bool TryClick(Entity<WGEchoEarsComponent> ent, bool quiet = false)
    {
        if (ent.Comp.OverloadedUntil != null || HasComp<DeafComponent>(ent))
            return Fail("wg-echo-deaf");

        if ((_atmosphere.GetContainingMixture(ent.Owner)?.Pressure ?? 0f) < ent.Comp.MinPressure)
            return Fail("wg-echo-vacuum");

        var sound = ent.Comp.Sound.Params;
        _audio.PlayPvs(ent.Comp.Sound, ent, quiet ? sound.AddVolume(ent.Comp.QuietVolume).WithMaxDistance(ent.Comp.QuietRange) : sound);
        // Sonar draws what is in the open by itself, so it isn't told who is behind a wall.
        var sonar = HasComp<WGSonarSightComponent>(ent);
        var found = sonar ? new List<NetCoordinates>() : Listen(ent);
        if (!sonar && found.Count == 0)
            _popup.PopupEntity(Loc.GetString("wg-echo-nothing"), ent, ent);

        RaiseNetworkEvent(new WGEchoMessage(GetNetCoordinates(Transform(ent).Coordinates), ent.Comp.Range, found), ent);
        return true;

        bool Fail(string reason)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString(reason), ent, ent, PopupType.SmallCaution);
            return false;
        }
    }

    /// <summary>Where the creatures in range are. One inside something, such as a locker, gives no echo.</summary>
    public List<NetCoordinates> Listen(Entity<WGEchoEarsComponent> ent)
    {
        var found = new List<NetCoordinates>();
        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Range, _near);
        foreach (var mob in _near)
        {
            if (mob.Owner != ent.Owner && !_containers.IsEntityInContainer(mob) && !HasComp<NullSpaceComponent>(mob))
                found.Add(GetNetCoordinates(Transform(mob).Coordinates));
        }

        return found;
    }

    private void OnGunHeard(ref MobGunHeardEvent args)
    {
        if (args.Quiet)
            return;

        MapCoordinates? at = null;
        var query = EntityQueryEnumerator<WGEchoEarsComponent>();
        while (query.MoveNext(out var uid, out var ears))
        {
            at ??= _transform.GetMapCoordinates(args.User);
            if (ears.OverloadedUntil == null
                && at.Value.InRange(_transform.GetMapCoordinates(uid), ears.ShotRange)
                && !_deafness.HasEarProtection(uid))
                Strain((uid, ears));
        }
    }

    /// <summary>Counts one loud shot against the ears, after what wore off since the last.</summary>
    private void Strain(Entity<WGEchoEarsComponent> ent)
    {
        var ears = ent.Comp;
        var now = _timing.CurTime;
        var before = MathF.Max(0f, ears.Strain - (float) (now - ears.LastShot).TotalSeconds * ears.StrainDecay);
        ears.LastShot = now;
        ears.Strain = before + 1f;
        if (ears.Strain < ears.StrainLimit)
        {
            if (before < ears.StrainLimit / 2 && ears.Strain >= ears.StrainLimit / 2)
                _popup.PopupEntity(Loc.GetString("wg-echo-strain"), ent, ent, PopupType.SmallCaution);
            return;
        }

        ears.Strain = 0f;
        ears.OverloadedUntil = now + ears.OverloadTime;
        // Not the Deaf status effect, which players' bodies don't take.
        EnsureComp<DeafComponent>(ent);
        _blur.UpdateBlurMagnitude(ent.Owner);
        _popup.PopupEntity(Loc.GetString("wg-echo-overload"), ent, ent, PopupType.LargeCaution);
    }
}
