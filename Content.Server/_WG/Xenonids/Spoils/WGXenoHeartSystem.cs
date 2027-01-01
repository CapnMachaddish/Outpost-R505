using Content.Server.Research.Systems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Research.Components;

namespace Content.Server._WG.Xenonids.Spoils;

/// <summary>Feeds xeno hearts to research servers, halving each repeat of a caste on a ship so a hive can't be farmed for points.</summary>
public sealed partial class WGXenoHeartSystem : EntitySystem
{
    [Dependency] private ResearchSystem _research = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGXenoHeartComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<WGXenoHeartComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !TryComp<ResearchServerComponent>(target, out var server))
            return;

        var (points, repeats) = Feed(ent, (target, server));
        var message = HasComp<WGXenoSampleComponent>(ent)
            ? Loc.GetString("wg-xeno-sample-inserted", ("points", points))
            : repeats == 0
            ? Loc.GetString("wg-xeno-heart-inserted", ("points", points))
            : Loc.GetString("wg-xeno-heart-inserted-repeat", ("points", points), ("times", repeats));
        _popup.PopupEntity(message, target, args.User);
        args.Handled = true;
    }

    /// <summary>Gives a heart to a server and uses it up; the points paid and how many of its caste the server's ship had before.</summary>
    public (int Points, int Repeats) Feed(Entity<WGXenoHeartComponent> heart, Entity<ResearchServerComponent> server)
    {
        var log = EnsureComp<WGXenoHeartLogComponent>(Transform(server).GridUid ?? server.Owner);
        var caste = heart.Comp.Caste ?? MetaData(heart).EntityPrototype?.ID ?? string.Empty;
        var repeats = log.Taken.GetValueOrDefault(caste);
        log.Taken[caste] = repeats + 1;

        var points = heart.Comp.Points >> Math.Min(repeats, 30);
        _research.ModifyServerPoints(server, points, server.Comp);
        QueueDel(heart);
        return (points, repeats);
    }
}

/// <summary>Uses the heart reward ledger with a separate sample category.</summary>
[RegisterComponent]
public sealed partial class WGXenoSampleComponent : Component;
