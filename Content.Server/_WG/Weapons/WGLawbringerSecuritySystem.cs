using Content.Server._WG.Bench;
using Content.Server.Electrocution;
using Content.Shared._Goobstation.Weapons.AmmoSelector;
using Content.Shared._WG.Weapons;
using Content.Shared.Emag.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Weapons;

/// <summary>Handles Lawbringer biometric security.</summary>
public sealed partial class WGLawbringerSecuritySystem : EntitySystem
{
    [Dependency] private WGBenchSystem _bench = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly EntProtoId Sparks = "EffectSparks";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
        SubscribeLocalEvent<WGLawbringerBiometricsComponent, ComponentStartup>(OnBiometricsStartup);
        SubscribeLocalEvent<WGLawbringerBiometricsComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<WGLawbringerBiometricsComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<WGLawbringerSecurityComponent, AttemptShootEvent>(OnShoot);
        SubscribeLocalEvent<WGLawbringerSecurityComponent, ActivatableUIOpenAttemptEvent>(OnOpen);
        SubscribeLocalEvent<WGLawbringerSecurityComponent, BoundUserInterfaceMessageAttempt>(OnMessage);
        SubscribeLocalEvent<WGLawbringerSecurityComponent, GotEmaggedEvent>(OnEmag);
        SubscribeLocalEvent<WGLawbringerSecurityComponent, GotUnEmaggedEvent>(OnDemag);
    }

    /// <summary>Bind biometrics to the body to prevent mind transfer bypasses.</summary>
    private void OnSpawn(PlayerSpawnCompleteEvent args)
    {
        if (args.JobId is { } job && WGBenchSystem.JudgeJobs.Contains(job))
            EnsureComp<WGLawbringerBiometricsComponent>(args.Mob);
    }

    private void OnBiometricsStartup(Entity<WGLawbringerBiometricsComponent> ent, ref ComponentStartup args)
    {
        RefreshOccupant(ent);
    }

    private void OnMindAdded(Entity<WGLawbringerBiometricsComponent> ent, ref MindAddedMessage args)
    {
        RefreshOccupant(ent);
    }

    private void OnMindRemoved(Entity<WGLawbringerBiometricsComponent> ent, ref MindRemovedMessage args)
    {
        RefreshOccupant(ent);
    }

    /// <summary>Refresh the occupant's predicted authorization.</summary>
    private bool RefreshOccupant(Entity<WGLawbringerBiometricsComponent> ent)
    {
        var authorized = _bench.IsJudge(ent.Owner);
        if (ent.Comp.CanPredict != authorized)
        {
            ent.Comp.CanPredict = authorized;
            Dirty(ent);
        }

        return authorized;
    }

    private bool Authorized(EntityUid gun, EntityUid user) =>
        _emag.CheckFlag(gun, EmagType.Interaction) ||
        (TryComp<WGLawbringerBiometricsComponent>(user, out var credentials) && RefreshOccupant((user, credentials)));

    private void OnShoot(Entity<WGLawbringerSecurityComponent> ent, ref AttemptShootEvent args)
    {
        if (args.Cancelled || Authorized(ent.Owner, args.User))
            return;

        args.Cancelled = true;
        if (_timing.CurTime < ent.Comp.NextShock)
            return;

        ent.Comp.NextShock = _timing.CurTime + TimeSpan.FromSeconds(5);
        _audio.PlayPvs(ent.Comp.Warning, ent.Owner);
        _electrocution.TryDoElectrocution(args.User, ent.Owner, 10, TimeSpan.FromSeconds(3), false);
    }

    private void OnOpen(Entity<WGLawbringerSecurityComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!Authorized(ent.Owner, args.User))
            args.Cancel();
    }

    private void OnMessage(Entity<WGLawbringerSecurityComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if ((args.Message is AmmoSelectedMessage ||
             args.Message is OpenBoundInterfaceMessage && args.UiKey is AmmoSelectorUiKey.Key) &&
            !Authorized(ent.Owner, args.Actor))
            args.Cancel();
    }

    private void OnEmag(Entity<WGLawbringerSecurityComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction) || _emag.CheckFlag(ent.Owner, EmagType.Interaction))
            return;

        args.Handled = true;
        ShowSafetyChange(ent.Owner, args.UserUid, Loc.GetString("wg-lawbringer-safety-override"));
    }

    private void OnDemag(Entity<WGLawbringerSecurityComponent> ent, ref GotUnEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction) || !_emag.CheckFlag(ent.Owner, EmagType.Interaction))
            return;

        args.Handled = true;
        ShowSafetyChange(ent.Owner, args.UserUid, Loc.GetString("wg-lawbringer-safety-restored"));
    }

    private void ShowSafetyChange(EntityUid gun, EntityUid user, string message)
    {
        SpawnAtPosition(Sparks, Transform(gun).Coordinates);
        _popup.PopupEntity(message, gun, user, PopupType.Medium);
    }
}
