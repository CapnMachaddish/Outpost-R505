using Content.Server.Popups;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// A player offers a mob what they hold by using it on the mob. Modules answer <see cref="MobOfferEvent"/>: a trader
/// takes payment, a mercenary is hired, a beast eats. Numob answers it for a mob with <see cref="MobTameComponent"/>:
/// it eats food it likes and leaves the feeder be for a while.
/// </summary>
public sealed partial class MobOfferSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NumobComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<MobOfferEvent>(OnOffer);
        SubscribeLocalEvent<MobJudgeHostileEvent>(OnJudge);
    }

    private void OnInteractUsing(Entity<NumobComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent))
            return;

        var ev = new MobOfferEvent(ent, args.User, args.Used);
        RaiseLocalEvent(ref ev);
        args.Handled = ev.Handled;
    }

    private void OnOffer(ref MobOfferEvent args)
    {
        if (args.Handled || !TryComp<MobTameComponent>(args.Mob, out var tame) || !_whitelist.IsValid(tame.Food, args.Item))
            return;

        args.Handled = true;
        tame.Fed[args.Giver] = _timing.CurTime + tame.Spare;
        _aggro.Release(args.Mob, args.Giver, MobSensesSystem.AlertAggro);
        _senses.Forget(args.Mob, args.Giver);
        _popup.PopupEntity(Loc.GetString("numob-offer-eats",
            ("mob", Identity.Entity(args.Mob, EntityManager)),
            ("item", Identity.Entity(args.Item, EntityManager))), args.Mob, args.Giver);
        QueueDel(args.Item);
    }

    /// <summary>A fed mob leaves its feeder be until the time runs out or the feeder hurts it.</summary>
    private void OnJudge(ref MobJudgeHostileEvent args)
    {
        if (args.Verdict == MobVerdict.Ignore || !TryComp<MobTameComponent>(args.Mob, out var tame)
            || !tame.Fed.TryGetValue(args.Target, out var until))
            return;

        var now = _timing.CurTime;
        var senses = CompOrNull<MobSensesComponent>(args.Mob);
        if (now >= until || senses != null && senses.Threat == args.Target && now < senses.ThreatUntil)
        {
            tame.Fed.Remove(args.Target);
            return;
        }

        args.Rule(MobVerdict.Ignore);
    }
}
