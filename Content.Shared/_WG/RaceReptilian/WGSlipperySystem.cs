using Content.Shared.IdentityManagement;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceReptilian;

/// <summary>Keeps whoever just lost their hold on a <see cref="WGSlipperyComponent"/> body from pulling it again at once.</summary>
public sealed partial class WGSlipperySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSlipperyComponent, PullAttemptEvent>(OnPullAttempt);
    }

    /// <summary>Whether the body slipped out of this holder's grip a moment ago.</summary>
    public bool Slipped(EntityUid body, EntityUid holder)
    {
        return TryComp<WGSlipperyComponent>(body, out var slippery) &&
               slippery.Holder == holder &&
               _timing.CurTime < slippery.Until;
    }

    private void OnPullAttempt(Entity<WGSlipperyComponent> ent, ref PullAttemptEvent args)
    {
        if (args.Cancelled || args.PulledUid != ent.Owner || !Slipped(ent, args.PullerUid))
            return;

        args.Cancelled = true;
        _popup.PopupClient(Loc.GetString("wg-reptilian-tail-slippery", ("user", Identity.Entity(ent, EntityManager))),
            ent, args.PullerUid, PopupType.SmallCaution);
    }
}
