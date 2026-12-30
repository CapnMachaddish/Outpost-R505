using Content.Shared._Goobstation.Weapons.AmmoSelector;
using Content.Shared._WG.Weapons;
using Content.Shared.Emag.Systems;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Client._WG.Weapons;

/// <summary>Predict Lawbringer use for authorized players.</summary>
public sealed partial class WGLawbringerPredictionSystem : EntitySystem
{
    [Dependency] private EmagSystem _emag = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLawbringerSecurityComponent, AttemptShootEvent>(OnShoot);
        SubscribeLocalEvent<WGLawbringerSecurityComponent, ActivatableUIOpenAttemptEvent>(OnOpen);
        SubscribeLocalEvent<WGLawbringerSecurityComponent, BoundUserInterfaceMessageAttempt>(OnMessage);
    }

    private void OnOpen(Entity<WGLawbringerSecurityComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!CanPredict(ent.Owner, args.User))
            args.Cancel();
    }

    private void OnMessage(Entity<WGLawbringerSecurityComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Message is AmmoSelectedMessage && !CanPredict(ent.Owner, args.Actor))
            args.Cancel();
    }

    private bool CanPredict(EntityUid gun, EntityUid user) =>
        _emag.CheckFlag(gun, EmagType.Interaction) ||
        (TryComp<WGLawbringerBiometricsComponent>(user, out var credentials) && credentials.CanPredict);

    private void OnShoot(Entity<WGLawbringerSecurityComponent> ent, ref AttemptShootEvent args)
    {
        if (!CanPredict(ent.Owner, args.User))
            args.Cancelled = true;
    }
}
