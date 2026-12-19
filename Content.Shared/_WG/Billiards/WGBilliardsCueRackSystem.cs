using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Billiards;

/// <summary>A billiards table's rack of cues, taken and put back from the right-click menu.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGBilliardsCueRackComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Cues = 8;

    [DataField]
    public int Capacity = 8;

    [DataField]
    public EntProtoId Cue = "WGBilliardsCue";
}

/// <summary>
/// Hands out cues from a table's rack and takes them back. Every piece of a multi-piece table reaches the rack of the
/// piece holding the game.
/// </summary>
public sealed partial class WGBilliardsCueRackSystem : EntitySystem
{
    [Dependency] private SharedBilliardsTableSystem _billiards = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private INetManager _net = default!;

    private static readonly SpriteSpecifier CueIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/_WG/Billiards/billiards_cue.rsi"), "icon");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGBilliardsCueRackComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGBilliardsCueRackComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>
    /// The rack a player reaches from this piece: its own, or on a multi-piece table, the root's. An oversized cluster
    /// holds no game, so it has no rack either.
    /// </summary>
    public Entity<WGBilliardsCueRackComponent>? GetRack(EntityUid uid)
    {
        var target = uid;
        if (TryComp(uid, out WGBilliardsTableComponent? table) && !_billiards.TryGetRoot((uid, table), out target))
            return null;

        if (TryComp(target, out WGBilliardsCueRackComponent? rack))
            return (target, rack);

        return null;
    }

    public bool TryTakeCue(Entity<WGBilliardsCueRackComponent> rack, EntityUid user)
    {
        if (rack.Comp.Cues <= 0 || !_hands.TryGetEmptyHand(user, out _))
            return false;

        if (_net.IsServer)
        {
            // Some hands refuse a cue, such as a xeno's; then the rack keeps it.
            var cue = SpawnAtPosition(rack.Comp.Cue, Transform(user).Coordinates);
            if (!_hands.TryPickupAnyHand(user, cue))
            {
                Del(cue);
                return false;
            }
        }

        rack.Comp.Cues--;
        Dirty(rack);
        return true;
    }

    public bool TryReturnCue(Entity<WGBilliardsCueRackComponent> rack, EntityUid cue)
    {
        if (rack.Comp.Cues >= rack.Comp.Capacity
            || !HasComp<WGBilliardsCueComponent>(cue)
            || TerminatingOrDeleted(cue)
            || EntityManager.IsQueuedForDeletion(cue))
        {
            return false;
        }

        rack.Comp.Cues++;
        Dirty(rack);

        if (_net.IsServer)
            QueueDel(cue);

        return true;
    }

    private void OnGetVerbs(Entity<WGBilliardsCueRackComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || GetRack(ent) is not { } rack)
            return;

        var user = args.User;
        if (_hands.GetActiveItem(user) is { } held && HasComp<WGBilliardsCueComponent>(held))
        {
            var full = rack.Comp.Cues >= rack.Comp.Capacity;
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("wg-billiards-verb-return-cue"),
                Icon = CueIcon,
                Disabled = full,
                Message = full ? Loc.GetString("wg-billiards-verb-rack-full") : null,
                Act = () => TryReturnCue(rack, held),
            });
        }

        var empty = rack.Comp.Cues <= 0;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-billiards-verb-take-cue"),
            Icon = CueIcon,
            Disabled = empty,
            Message = empty ? Loc.GetString("wg-billiards-verb-rack-empty") : null,
            Act = () => TryTakeCue(rack, user),
        });
    }

    private void OnExamined(Entity<WGBilliardsCueRackComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || GetRack(ent) is not { } rack)
            return;

        args.PushMarkup(Loc.GetString("wg-billiards-examine-cues", ("count", rack.Comp.Cues)));
    }
}
