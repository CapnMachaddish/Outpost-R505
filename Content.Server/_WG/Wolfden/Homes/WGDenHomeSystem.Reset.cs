using System.Linq;
using Content.Server._WG.Shapes;
using Content.Server._WG.Shards;
using Content.Server.EUI;
using Content.Shared._WG.Wolfden;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Wolfden.Homes;

/// <summary>
/// The land around a home is made anew after some hours, when somebody comes home. They choose what it is to be like. The
/// core stays as it is.
/// </summary>
public sealed partial class WGDenHomeSystem
{
    [Dependency] private EuiManager _euis = default!;

    /// <summary>Homes whose next land somebody is choosing now, and those for which they have.</summary>
    private readonly Dictionary<WGShard, WGDenLandEui> _asking = new();
    private readonly Dictionary<WGShard, string> _chosen = new();

    private DateTime NextDue()
    {
        var hours = _cfg.GetCVar(WGDenCVars.ResetHours);
        return hours <= 0 ? DateTime.MaxValue : DateTime.UtcNow.AddHours(hours);
    }

    /// <summary>Whether somebody is being asked what the next land of a home is to be like.</summary>
    public bool IsAsking(WGShard shard) => _asking.ContainsKey(shard);

    /// <summary>What the next land of a home is to be like. Null leaves it to chance.</summary>
    public void Choose(WGShard shard, ProtoId<WGLandShapePrototype>? shape)
    {
        if (!_asking.Remove(shard))
            return;

        var shapes = Shapes();
        _chosen[shard] = shapes.Find(one => one.ID == shape?.Id)?.ID ?? _random.Pick(shapes).ID;
    }

    /// <summary>Whether a home can't be entered yet because its land is due, with the question or the work under way.</summary>
    private bool MakeAnewIfDue(WGShard shard, ICommonSession player)
    {
        if (!TryGetHome(shard, out var home) || _cfg.GetCVar(WGDenCVars.ResetHours) <= 0)
            return false;

        // It was made or renewed while resets were off. Its time begins now.
        if (home.Due == DateTime.MaxValue)
            _shards.SetNote(shard, (home with { Due = NextDue() }).Write());

        // One that is broken doesn't get ready by waiting, and whoever comes home is told so.
        if (home.Due > DateTime.UtcNow || shard is { State: WGShardState.Stored, Fault: not null })
            return false;

        // Whoever is there already has the land as it is until they have left.
        if (shard.Map is not { } map || shard.State != WGShardState.Awake || _shards.IsInhabited(map))
            return shard.State != WGShardState.Awake;

        if (_chosen.TryGetValue(shard, out var shape))
        {
            var (number, due) = (home.Resets + 1, NextDue());
            if (_shards.Renew(shard, number, note => ((WGDenHome.Read(note) ?? home) with { Shape = shape, Resets = number, Due = due }).Write()))
                _chosen.Remove(shard);
            return true;
        }

        if (_asking.TryGetValue(shard, out var open) && !open.IsShutDown)
            return true;

        var eui = new WGDenLandEui(Shapes().ConvertAll(one => (one.ID, one.Name.Id)), picked => Choose(shard, picked));
        _asking[shard] = eui;
        _euis.OpenEui(eui, player);
        return true;
    }
}
