using Content.Server.Popups;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;

namespace Content.Server._WG.Numob;

/// <summary>
/// Lets a player give orders to a mob that answers to them, from its verb menu: follow me, hold here, stand down, and
/// carry on. Who a mob answers to is a module's call (<see cref="MobOrderAuthorityEvent"/>), such as a ship crew's to
/// its Boss; nobody by default. The orders are <see cref="MobCommandSystem"/> commands under one issuer, above a
/// director's, so a director's order resumes once the player says carry on.
/// </summary>
public sealed partial class MobOrdersSystem : EntitySystem
{
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;

    /// <summary>The issuer of every player's order, so any player the mob answers to may lift it.</summary>
    public const string OrderIssuer = "numob-order";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NumobComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    /// <summary>Whether the mob takes orders from <paramref name="commander"/>.</summary>
    public bool AnswersTo(EntityUid mob, EntityUid commander)
    {
        if (mob == commander || !_mobState.IsAlive(mob) || !_commands.CanCommand(mob))
            return false;

        var ev = new MobOrderAuthorityEvent(mob, commander);
        RaiseLocalEvent(ref ev);
        return ev.Allowed;
    }

    private void OnGetVerbs(Entity<NumobComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !AnswersTo(ent, args.User))
            return;

        var mob = ent.Owner;
        var user = args.User;
        args.Verbs.Add(Order(mob, user, "numob-order-follow", 3,
            () => MobCommand.Follow(user, issuer: OrderIssuer, priority: MobCommand.Encounter)));
        args.Verbs.Add(Order(mob, user, "numob-order-hold", 2,
            () => MobCommand.Hold(Transform(user).Coordinates, issuer: OrderIssuer, priority: MobCommand.Encounter)));
        args.Verbs.Add(Order(mob, user, "numob-order-stand-down", 1,
            () => MobCommand.StandDown(issuer: OrderIssuer, priority: MobCommand.Encounter)));

        if (_commands.TryGetCommand(mob, out _, out var issuer) && issuer == OrderIssuer)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("numob-order-carry-on"),
                Priority = 0,
                Act = () =>
                {
                    if (!AnswersTo(mob, user))
                        return;

                    _commands.Clear(mob, OrderIssuer);
                    Acknowledge(mob, user);
                },
            });
        }
    }

    private Verb Order(EntityUid mob, EntityUid user, string text, int priority, Func<MobCommand> command)
    {
        return new Verb
        {
            Text = Loc.GetString(text),
            Priority = priority,
            Act = () =>
            {
                if (!AnswersTo(mob, user))
                    return;

                if (_commands.Command(mob, command()))
                    Acknowledge(mob, user);
                else
                    _popup.PopupEntity(Loc.GetString("numob-order-refused", ("mob", Identity.Entity(mob, EntityManager))), mob, user);
            },
        };
    }

    private void Acknowledge(EntityUid mob, EntityUid user)
    {
        _popup.PopupEntity(Loc.GetString("numob-order-acknowledged", ("mob", Identity.Entity(mob, EntityManager))), mob, user);
    }
}
