using Content.Shared.Actions;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Flash;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Content.Shared._WG.Photography;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>A blind body that knows what is around it by sound: outlines where a click or a noise reaches, and nothing else.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSonarSightComponent : Component
{
    [DataField]
    public EntProtoId SteadyAction = "WGActionSteadyClicks";

    [DataField]
    public EntityUid? SteadyActionEntity;

    /// <summary>Time between clicks while they click steadily.</summary>
    [DataField]
    public TimeSpan SteadyInterval = TimeSpan.FromSeconds(4);

    /// <summary>Whether they click by themselves.</summary>
    [DataField]
    public bool Steady;

    /// <summary>Whether there is enough air around them to carry sound.</summary>
    [DataField, AutoNetworkedField]
    public bool Air = true;

    [ViewVariables]
    public TimeSpan NextClick;

    [ViewVariables]
    public TimeSpan NextAirCheck;
}

public sealed partial class WGSteadyClicksActionEvent : InstantActionEvent;

/// <summary>What sonar can't do: see, be flashed, or read anything flat.</summary>
public sealed partial class SonarSightSystem : EntitySystem
{
    [Dependency] private BlindableSystem _blindable = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSonarSightComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGSonarSightComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSonarSightComponent, CanSeeAttemptEvent>(OnTrySee);
        SubscribeLocalEvent<WGSonarSightComponent, FlashAttemptEvent>(OnFlash);
        SubscribeLocalEvent<WGSonarSightComponent, UserOpenActivatableUIAttemptEvent>(OnOpenUi);
    }

    private void OnStartup(Entity<WGSonarSightComponent> ent, ref ComponentStartup args)
    {
        _blindable.UpdateIsBlind(ent.Owner);
    }

    private void OnShutdown(Entity<WGSonarSightComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blindable.UpdateIsBlind(ent.Owner);
    }

    private void OnTrySee(Entity<WGSonarSightComponent> ent, ref CanSeeAttemptEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnFlash(Entity<WGSonarSightComponent> ent, ref FlashAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnOpenUi(Entity<WGSonarSightComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        if (!IsFlat(args.Target))
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString("wg-sonar-flat"), ent, ent);
    }

    /// <summary>Whether something is only ink on a surface, which gives no echo.</summary>
    private bool IsFlat(EntityUid target)
    {
        return HasComp<PaperComponent>(target) || HasComp<PhotoComponent>(target)
            || HasComp<PhotoFrameComponent>(target) || HasComp<PhotoGalleryComponent>(target);
    }
}
