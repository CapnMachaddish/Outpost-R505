using System.Text;
using Content.Server._WG.Numob;
using Robust.Shared.Timing;

namespace Content.Server.NPC.HTN;

/// <summary>Numob trace lines for planning attempts that end with no plan.</summary>
public sealed partial class HTNSystem
{
    /// <summary>The same empty result is written again after this long.</summary>
    private static readonly TimeSpan WgEmptyRepeat = TimeSpan.FromSeconds(10);

    /// <summary>Rejected branches written per line, at most.</summary>
    private const int WgEmptyMax = 90;

    [Dependency] private IGameTiming _wgTiming = default!;

    private readonly StringBuilder _wgEmpty = new();

    /// <summary>Collects the branches a numob's planning attempt turns down, while tracing is on.</summary>
    private void WgTraceRequest(HTNComponent comp, HTNPlanJob job)
    {
        if (_wgNumob.Tracing
            && comp.Blackboard.TryGetValue<EntityUid>(NPCBlackboard.Owner, out var owner, EntityManager)
            && HasComp<NumobComponent>(owner))
            job.WgRejections ??= new();
    }

    /// <summary>Writes the branches an attempt turned down when it found no plan, on a change or a repeat.</summary>
    private void WgTraceEmpty(EntityUid uid, HTNPlanJob job)
    {
        if (!_wgNumob.Tracing || job.WgRejections is not { } rejected || !TryComp<NumobComponent>(uid, out var ai))
            return;

        _wgEmpty.Clear();
        var count = 0;
        foreach (var ((compound, branch), condition) in rejected)
        {
            if (count++ == WgEmptyMax)
            {
                _wgEmpty.Append(" ...");
                break;
            }

            _wgEmpty.Append(' ').Append(WgShort(compound)).Append('#').Append(branch + 1).Append(':').Append(condition);
        }

        var text = _wgEmpty.ToString();
        var now = _wgTiming.CurTime;
        if (text == ai.EmptyPlanTrace && now < ai.EmptyPlanTraceAt + WgEmptyRepeat)
            return;

        ai.EmptyPlanTrace = text;
        ai.EmptyPlanTraceAt = now;
        _wgNumob.TraceNote(uid, "plan", $"none, passed over{text}");
    }

    private static string WgShort(string compound)
    {
        var name = compound.StartsWith("WGNumob") ? compound[7..] : compound;
        return name.EndsWith("Compound") ? name[..^8] : name;
    }
}
