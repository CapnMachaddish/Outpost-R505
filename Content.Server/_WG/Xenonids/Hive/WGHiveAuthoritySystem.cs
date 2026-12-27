using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Verbs;

namespace Content.Server._WG.Xenonids.Hive;

/// <summary>Local Queen commands and abilities of the event-only Blood Queen.</summary>
public sealed partial class WGHiveAuthoritySystem : EntitySystem
{
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenoComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<WGBloodQueenComponent, WGBloodDrainEvent>(OnDrain);
        SubscribeLocalEvent<WGBloodQueenComponent, WGMassacreEvent>(OnMassacre);
    }

    private void OnVerbs(Entity<XenoComponent> target, ref GetVerbsEvent<Verb> args)
    {
        var queen = args.User;
        if (!args.CanInteract || !args.CanAccess || !CanCommand(queen, target, out var restore))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(restore ? "wg-hive-readmit" : "wg-hive-banish"),
            ConfirmationPopup = true,
            Act = () => SetBanished(queen, target, !restore),
        });
    }

    private bool CanCommand(EntityUid queen, EntityUid target, out bool restore)
    {
        restore = false;
        if (queen == target || !HasComp<XenoComponent>(target) ||
            _hive.GetHive(queen) is not { } hive || hive.Comp.CurrentQueen != queen ||
            !_mobs.IsAlive(queen) || _mobs.IsDead(target) ||
            !_interaction.InRangeUnobstructed(queen, target, 2f))
            return false;

        restore = !_hive.HasHive(target) && TryComp<WGBanishedXenoComponent>(target, out var outcast)
            && outcast.Hive == hive.Owner;
        return restore || _hive.FromSameHive(queen, target);
    }

    /// <summary>Revalidates the Queen and hive when the confirmation is accepted.</summary>
    public bool SetBanished(EntityUid queen, EntityUid target, bool banish)
    {
        if (!CanCommand(queen, target, out var restore) || banish == restore ||
            _hive.GetHive(queen) is not { } hive)
            return false;

        if (banish)
        {
            EnsureComp<WGBanishedXenoComponent>(target).Hive = hive.Owner;
            _hive.SetHive(target, null);
        }
        else
        {
            RemComp<WGBanishedXenoComponent>(target);
            _hive.SetHive(target, hive.Owner);
        }

        _popup.PopupEntity(Loc.GetString(banish ? "wg-hive-cast-out" : "wg-hive-restored"), target, target);
        _log.Add(LogType.Action, LogImpact.High,
            $"Queen {ToPrettyString(queen):user} changed banishment of {ToPrettyString(target):target} in {ToPrettyString(hive.Owner)} to {banish}");
        return true;
    }

    private void OnDrain(Entity<WGBloodQueenComponent> queen, ref WGBloodDrainEvent args)
    {
        if (args.Handled)
            return;
        if (CompOrNull<PullerComponent>(queen)?.Pulling != args.Target || !_xeno.IsHostCandidate(args.Target))
        {
            _popup.PopupEntity(Loc.GetString("wg-blood-grab"), queen, queen);
            return;
        }

        if (!_plasma.TryRemovePlasmaPopup(queen.Owner, 50, predicted: false))
            return;
        var dealt = _damage.TryChangeDamage(args.Target, new DamageSpecifier { DamageDict = { ["Slash"] = 20 } }, origin: queen.Owner);
        if (dealt != null && dealt.GetTotal() > 0)
            _xeno.HealDamage(queen.Owner, dealt.GetTotal() / 2);
        args.Handled = true;
    }

    private void OnMassacre(Entity<WGBloodQueenComponent> queen, ref WGMassacreEvent args)
    {
        if (args.Handled || _hive.GetHive(queen.Owner) is not { } hive)
            return;

        var count = 0;
        foreach (var host in _lookup.GetEntitiesInRange<HumanoidAppearanceComponent>(_transform.GetMapCoordinates(queen), 2.5f))
        {
            if (HasComp<XenoComponent>(host) || !_mobs.IsDead(host.Owner) || !HasComp<BodyComponent>(host) ||
                EntityManager.IsQueuedForDeletion(host.Owner) || !_interaction.InRangeUnobstructed(queen.Owner, host.Owner, 2.5f))
                continue;
            if (count == 0 && !_plasma.TryRemovePlasmaPopup(queen.Owner, 300, predicted: false))
                return;
            _body.GibBody(host.Owner);
            if (++count == 3)
                break;
        }

        if (count == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-blood-empty"), queen, queen);
            return;
        }

        _hive.ChangeBurrowedLarva(hive, count);
        args.Handled = true;
    }
}
