using System.Linq;
using Content.Server.Actions;
using Content.Shared._Mono.Claws;
using Content.Shared._Mono.Claws.Components;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>
/// Lets claws of medium length and up do the work of a knife or scalpel. An action holds them out in
/// an empty hand as an item, so whatever takes a knife takes them, and puts them away again.
/// </summary>
public sealed partial class WGClawBladeSystem : EntitySystem
{
    private static readonly EntProtoId Action = "WGActionClawBlade";
    private static readonly EntProtoId Blade = "WGClawBlade";

    /// <summary>The stages that cut like a knife: those an examine calls medium-sized, long or abnormally long.</summary>
    private static readonly ProtoId<ClawPrototype>[] CuttingStages = ["ReptilianMediumClaws", "ReptilianBigClaws", "ReptilianHugeClaws"];

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);

    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private TimeSpan _nextCheck;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGClawBladeHostComponent, WGClawBladeActionEvent>(OnAction);
        SubscribeLocalEvent<WGClawBladeHostComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>Claws grow, get clipped and come out without an event, so their length is looked at once a second.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckEvery;
        var grown = EntityQueryEnumerator<ClawsComponent>();
        while (grown.MoveNext(out var uid, out var claws))
        {
            if (CanCut(claws) && !HasComp<WGClawBladeHostComponent>(uid))
                _actions.AddAction(uid, ref AddComp<WGClawBladeHostComponent>(uid).ActionEntity, Action);
        }

        var hosts = EntityQueryEnumerator<WGClawBladeHostComponent>();
        while (hosts.MoveNext(out var uid, out _))
        {
            if (!TryComp<ClawsComponent>(uid, out var claws) || !CanCut(claws))
                RemCompDeferred<WGClawBladeHostComponent>(uid);
        }
    }

    /// <summary>Whether claws are long enough to work as a knife.</summary>
    public static bool CanCut(ClawsComponent claws) => CuttingStages.Contains(claws.ClawStage);

    private void OnAction(Entity<WGClawBladeHostComponent> ent, ref WGClawBladeActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryToggle(ent);
    }

    /// <summary>Holds the claws out in an empty hand, or puts them away. Fails with a popup when both hands are full.</summary>
    public bool TryToggle(Entity<WGClawBladeHostComponent> ent)
    {
        if (ent.Comp.Blade is { } held && !TerminatingOrDeleted(held))
        {
            PutAway(ent);
            return true;
        }

        if (_hands.TryGetEmptyHand(ent, out var hand))
        {
            var blade = SpawnAttachedTo(Blade, Transform(ent).Coordinates);
            if (_hands.TryPickup(ent, blade, hand, animate: false))
            {
                ent.Comp.Blade = blade;
                return true;
            }

            Del(blade);
        }

        _popup.PopupEntity(Loc.GetString("wg-claw-blade-no-hand"), ent, ent);
        return false;
    }

    private void OnShutdown(Entity<WGClawBladeHostComponent> ent, ref ComponentShutdown args)
    {
        PutAway(ent);
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void PutAway(Entity<WGClawBladeHostComponent> ent)
    {
        if (ent.Comp.Blade is { } blade && !TerminatingOrDeleted(blade))
            QueueDel(blade);

        ent.Comp.Blade = null;
    }
}
