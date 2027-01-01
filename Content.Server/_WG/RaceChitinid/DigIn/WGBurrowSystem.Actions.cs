using Content.Shared.Actions;
using Content.Shared.Actions.Events;

namespace Content.Server._WG.RaceChitinid.DigIn;

/// <summary>
/// Which actions work inside a burrow. An action aimed at a spot never does, and one aimed at someone only if they are in
/// there too. An action without a target that counts as an interaction works only if it is on the burrow's list of those
/// that stay on the body, and any other unless it is on the list of those that don't.
/// </summary>
public sealed partial class WGBurrowSystem
{
    private void InitializeActions()
    {
        SubscribeLocalEvent<WorldTargetActionComponent, ActionAttemptEvent>(OnWorldAction);
        SubscribeLocalEvent<EntityWorldTargetActionComponent, ActionAttemptEvent>(OnEntityWorldAction);
        SubscribeLocalEvent<EntityTargetActionComponent, ValidateActionEntityTargetEvent>(OnEntityAction);
        SubscribeLocalEvent<InstantActionComponent, ActionAttemptEvent>(OnInstantAction);
    }

    private void OnWorldAction(Entity<WorldTargetActionComponent> ent, ref ActionAttemptEvent args)
    {
        if (!args.Cancelled && HasComp<WGInBurrowComponent>(args.User))
            args.Cancelled = RefuseAction(args.User);
    }

    private void OnEntityWorldAction(Entity<EntityWorldTargetActionComponent> ent, ref ActionAttemptEvent args)
    {
        if (!args.Cancelled && HasComp<WGInBurrowComponent>(args.User))
            args.Cancelled = RefuseAction(args.User);
    }

    private void OnEntityAction(Entity<EntityTargetActionComponent> ent, ref ValidateActionEntityTargetEvent args)
    {
        if (!args.Cancelled && TryComp<WGInBurrowComponent>(args.User, out var inside) && !IsWithin(args.Target, inside.Burrow))
            args.Cancelled = RefuseAction(args.User);
    }

    private void OnInstantAction(Entity<InstantActionComponent> ent, ref ActionAttemptEvent args)
    {
        if (args.Cancelled || !TryComp<WGInBurrowComponent>(args.User, out var inside) || !TryComp<WGBurrowComponent>(inside.Burrow, out var burrow))
            return;

        var id = MetaData(ent).EntityPrototype?.ID;
        var works = ent.Comp.CheckCanInteract
            ? id != null && burrow.AllowedActions.Contains(id)
            : id == null || !burrow.RefusedActions.Contains(id);
        if (!works)
            args.Cancelled = RefuseAction(args.User);
    }

    private bool RefuseAction(EntityUid user)
    {
        _body.Tell(user, Loc.GetString("wg-chitinid-burrow-no-action"));
        return true;
    }
}
