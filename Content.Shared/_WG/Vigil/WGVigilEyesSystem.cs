using Content.Shared.Eye.Blinding.Systems;

namespace Content.Shared._WG.Vigil;

/// <summary>Shuts the eyes of someone keeping a vigil by ear.</summary>
public sealed partial class WGVigilEyesSystem : EntitySystem
{
    [Dependency] private BlindableSystem _blindable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGVigilActiveComponent, CanSeeAttemptEvent>(OnCanSee);
        SubscribeLocalEvent<WGVigilActiveComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>Works out again whether someone who began or ended a vigil can see.</summary>
    public void Refresh(EntityUid uid)
    {
        _blindable.UpdateIsBlind(uid);
    }

    private void OnCanSee(Entity<WGVigilActiveComponent> ent, ref CanSeeAttemptEvent args)
    {
        if (ent.Comp.EyesShut && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnShutdown(Entity<WGVigilActiveComponent> ent, ref ComponentShutdown args)
    {
        Refresh(ent);

        var ev = new WGVigilEndedEvent();
        RaiseLocalEvent(ent, ref ev);
    }
}
