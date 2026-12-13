using Content.Server._WG.Performance;
using Content.Server.NPC.Queries;
using Content.Server.NPC.Queries.Queries;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server.NPC.Systems;

/// <summary>
/// Remembers for a moment that an NPC's search for things found nothing it wants. An idle NPC plans twice a second, and
/// each plan searched everything in view for the same food or puddle that wasn't there.
/// </summary>
public sealed partial class NPCUtilitySystem
{
    [Dependency] private IConfigurationManager _wgCfg = default!;
    [Dependency] private IGameTiming _wgTiming = default!;

    private static readonly TimeSpan WgEmptyPrune = TimeSpan.FromSeconds(30);

    private readonly Dictionary<(EntityUid Owner, string Query), TimeSpan> _wgEmptyUntil = new();
    private TimeSpan _wgEmptyFor;
    private TimeSpan _wgNextPrune;

    private void WgInitializeEmptySearch()
    {
        Subs.CVar(_wgCfg, WGNpcSearchCVars.EmptySearchSeconds, value =>
        {
            _wgEmptyFor = TimeSpan.FromSeconds(value);
            _wgEmptyUntil.Clear();
        }, true);
    }

    /// <summary>Whether this NPC ran this search moments ago and found nothing it wants.</summary>
    private bool WgFoundNothing(NPCBlackboard blackboard, UtilityQueryPrototype query)
    {
        return _wgEmptyFor > TimeSpan.Zero
            && _wgEmptyUntil.TryGetValue((blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), query.ID), out var until)
            && _wgTiming.CurTime < until;
    }

    /// <summary>Notes that this NPC's search found nothing it wants.</summary>
    private void WgNoteNothing(NPCBlackboard blackboard, UtilityQueryPrototype query)
    {
        if (_wgEmptyFor <= TimeSpan.Zero || !WgOnlySearchesThings(query))
            return;

        var now = _wgTiming.CurTime;
        if (now >= _wgNextPrune)
        {
            _wgNextPrune = now + WgEmptyPrune;
            foreach (var (key, until) in _wgEmptyUntil)
            {
                if (until <= now)
                    _wgEmptyUntil.Remove(key);
            }
        }

        _wgEmptyUntil[(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), query.ID)] = now + _wgEmptyFor;
    }

    /// <summary>Whether a search is an area lookup by component; hostiles and an NPC's own pockets are always searched.</summary>
    private static bool WgOnlySearchesThings(UtilityQueryPrototype query)
    {
        var searches = false;
        foreach (var part in query.Query)
        {
            switch (part)
            {
                case UtilityQueryFilter:
                    break;
                case ComponentQuery:
                    searches = true;
                    break;
                default:
                    return false;
            }
        }

        return searches;
    }
}
