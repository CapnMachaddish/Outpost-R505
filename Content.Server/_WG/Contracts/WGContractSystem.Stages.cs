using System.Linq;
using System.Numerics;
using Content.Shared._WG.Contracts;
using Robust.Shared.Map;

namespace Content.Server._WG.Contracts;

/// <summary>Staged contracts: objectives in turn, each with its own site and share; everything reads <see cref="Objective"/>.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>The objective a contract works on now: its own, or for a staged contract, its current stage's.</summary>
    private WGContractObjective Objective(WGContract contract)
    {
        var objective = _proto.Index(contract.Prototype).Objective;
        return objective is WGContractStages { Stages.Count: > 0 } stages
            ? stages.Stages[Math.Clamp(contract.Stage, 0, stages.Stages.Count - 1)].Objective
            : objective;
    }

    /// <summary>Whether a staged contract has a stage after its current one, so finishing this one moves it on.</summary>
    private bool StagesLeft(WGContract contract)
    {
        return _proto.Index(contract.Prototype).Objective is WGContractStages stages && contract.Stage + 1 < stages.Stages.Count;
    }

    /// <summary>The share of the reward a stage pays: its own, or an even split of what the stages with none leave.</summary>
    public static float StageShare(WGContractStages stages, int index)
    {
        if (index < 0 || index >= stages.Stages.Count)
            return 0f;

        if (stages.Stages[index].Pay > 0f)
            return stages.Stages[index].Pay;

        var unset = stages.Stages.Count(s => s.Pay <= 0f);
        var left = Math.Max(0f, 1f - stages.Stages.Sum(s => Math.Max(0f, s.Pay)));
        return unset > 0 ? left / unset : 0f;
    }

    /// <summary>The share of the reward finishing a contract pays now: all of it, or a staged contract's last stage's.</summary>
    private float FinalShare(WGContract contract)
    {
        return _proto.Index(contract.Prototype).Objective is WGContractStages stages ? StageShare(stages, contract.Stage) : 1f;
    }

    /// <summary>Advances a finished stage: pays its share, clears its entities and starts the next. Never called from inside a check.</summary>
    private void NextStage(WGContract contract)
    {
        contract.StageDone = false;
        var proto = _proto.Index(contract.Prototype);
        if (proto.Objective is not WGContractStages stages || contract.Stage + 1 >= stages.Stages.Count
            || contract.Status != WGContractStatus.Active || contract.User is not { } user)
            return;

        var holder = new WGContractHolder(user, contract.Character);
        var amount = (int) Math.Round(contract.Reward * StageShare(stages, contract.Stage) * contract.PayFactor);
        PayOut(contract, holder, proto, amount, final: false);

        // Cleared as a finished job is, so a supply stage's goods are taken in and a deploy stage's buoys stay out.
        contract.Status = WGContractStatus.Completed;
        Cleanup(contract);
        contract.Status = WGContractStatus.Active;
        var lastArea = WorkedArea(contract);
        ResetStage(contract);
        contract.Stage++;
        contract.Searched = TimeSpan.Zero;
        var sameArea = stages.Stages[contract.Stage].SameArea ? lastArea : null;

        // Rolling a stage may add distance pay; the reward was fixed when the offer was posted.
        var reward = contract.Reward;
        var started = false;
        if (contract.StartBoard is { } board && !TerminatingOrDeleted(board))
        {
            _starting = MobOf(holder);
            try
            {
                // Rolled from the station the board stands on, as an offer is; started at the board itself.
                started = (_station.GetOwningStation(board) ?? BoardStation()) is { } station
                          && TryRoll(contract, proto, ContractorHomes(), station)
                          && (sameArea is { } kept ? KeepArea(contract, kept) : RollArea(contract, proto)) && TryStart(contract, board);
            }
            finally
            {
                _starting = null;
            }
        }

        contract.Reward = reward;
        if (!started)
        {
            Log.Warning($"Contract #{contract.Id} {contract.Prototype} could not start stage {contract.Stage + 1}.");
            Void(contract, "wg-contract-reason-stage");
            return;
        }

        contract.Pickup = contract.Items.Select(item => _station.GetOwningStation(item)).FirstOrDefault(station => station != null);
        StartStageDepth(contract);
        _dirty = true;
        Tell(holder, Loc.GetString("wg-contract-stage-next", ("title", Title(contract)), ("stage", contract.Stage + 1),
            ("count", stages.Stages.Count), ("name", Loc.GetString(stages.Stages[contract.Stage].Name))));
        if (CargoSpot(contract, MobOf(holder)) is { } spot)
            Tell(holder, spot);
    }

    /// <summary>The circle a stage was worked in: its posted area, else round its points or site; null for work with no place in space.</summary>
    private static (MapCoordinates Centre, float Radius)? WorkedArea(WGContract contract)
    {
        if (contract.Area is { } area)
            return (area, contract.AreaRadius);

        var points = contract.Points.Count > 0 ? contract.Points : contract.Site is { } site ? new List<MapCoordinates> { site } : null;
        if (points == null)
            return null;

        var middle = points.Aggregate(Vector2.Zero, (sum, p) => sum + p.Position) / points.Count;
        var spread = points.Max(p => (p.Position - middle).Length());
        return (new MapCoordinates(middle, points[0].MapId), Math.Max(spread, AreaMinRadius));
    }

    /// <summary>Sets a stage to be worked in the circle the stage before it was; never fails, as the circle was usable then.</summary>
    private static bool KeepArea(WGContract contract, (MapCoordinates Centre, float Radius) area)
    {
        contract.Area = area.Centre;
        // Wide enough that the work's own clearance from the crew standing in it can be kept.
        contract.AreaRadius = Math.Max(area.Radius, PlayerClearance * 1.5f);
        return true;
    }

    /// <summary>Forgets what the finished stage's objective kept, so the next starts clean.</summary>
    private static void ResetStage(WGContract contract)
    {
        contract.Origin = null;
        contract.Pickup = null;
        contract.Destination = null;
        contract.Count = 1;
        contract.Goods.Clear();
        contract.Encounter = null;
        contract.Wreck = null;
        contract.Site = null;
        contract.SiteBounds = null;
        contract.PlanetGround = null;
        contract.PlanetWorld = null;
        contract.PreferredSite = null;
        contract.Area = null;
        contract.AreaRadius = 0f;
        contract.Delivered = 0;
        contract.EncounterEntity = null;
        contract.WreckGrid = null;
        contract.ExtraWrecks.Clear();
        contract.Stops.Clear();
        contract.ParcelStops.Clear();
        contract.Points.Clear();
        contract.Logged.Clear();
        contract.Targets.Clear();
        contract.Scanned.Clear();
        contract.Spawned.Clear();
        contract.Claimed.Clear();
        contract.Progress = TimeSpan.Zero;
        contract.Started = false;
        contract.NextWave = TimeSpan.Zero;
        contract.Recovered = false;
        contract.Towed = false;
        contract.RaiderTries = 0;
        contract.Pad = null;
        contract.Distance = 0f;
        contract.RivalStation = null;
        contract.ClueCentre = null;
        contract.Quarry = null;
        contract.QuarryWorld = null;
    }

    /// <summary>The stages as the board shows them: each one's name and share of the pay.</summary>
    private void ViewStages(WGContract contract, WGContractPrototype proto, WGContractView view)
    {
        if (proto.Objective is not WGContractStages stages)
            return;

        view.Stage = contract.Stage;
        for (var i = 0; i < stages.Stages.Count; i++)
        {
            view.Stages.Add(new WGContractStageView(Loc.GetString(stages.Stages[i].Name), Percent(StageShare(stages, i))));
        }
    }
}
