using Content.Server.Atmos.EntitySystems;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.FixedPoint;
using Content.Shared.Tools.Components;
using Robust.Server.GameObjects;

using SharedToolSystem = Content.Shared.Tools.Systems.SharedToolSystem;

namespace Content.Server.Tools;

public sealed partial class ToolSystem : SharedToolSystem
{
    [Dependency] private AtmosphereSystem _atmosphereSystem = default!;
    [Dependency] private TransformSystem _transformSystem = default!;

    // WOLFGATE(Performance): the time and ticks since the welders were last walked
    private float _wgElapsed;
    private int _wgTicks;

    public override void TurnOn(Entity<WelderComponent> entity, EntityUid? user)
    {
        base.TurnOn(entity, user);
        var xform = Transform(entity);
        if (xform.GridUid is { } gridUid)
        {
            var position = _transformSystem.GetGridOrMapTilePosition(entity.Owner, xform);
            _atmosphereSystem.HotspotExpose(gridUid, position, 700, 50, entity.Owner, true);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateWelders(frameTime);
    }

    //todo move to shared once you can remove reagents from shared without it freaking out.
    private void UpdateWelders(float frameTime)
    {
        // WOLFGATE(Performance) START: every third tick, with the time since the last, as nearly every welder is off
        _wgElapsed += frameTime;
        if (++_wgTicks < 3)
            return;

        frameTime = _wgElapsed;
        _wgElapsed = 0f;
        _wgTicks = 0;

        // The solutions are looked up only for a lit one.
        // var query = EntityQueryEnumerator<WelderComponent, SolutionContainerManagerComponent>();
        // while (query.MoveNext(out var uid, out var welder, out var solutionContainer))
        var query = EntityQueryEnumerator<WelderComponent>();
        while (query.MoveNext(out var uid, out var welder))
        {
            if (!welder.Enabled || !TryComp(uid, out SolutionContainerManagerComponent? solutionContainer))
                continue;
            // WOLFGATE END

            welder.WelderTimer += frameTime;

            if (welder.WelderTimer < welder.WelderUpdateTimer)
                continue;

            if (!SolutionContainerSystem.TryGetSolution((uid, solutionContainer), welder.FuelSolutionName, out var solutionComp, out var solution))
                continue;

            // WOLFGATE(Performance): only what leaves the timer below, or the rest is charged again next time
            SolutionContainerSystem.RemoveReagent(solutionComp.Value, welder.FuelReagent, welder.FuelConsumption * welder.WelderUpdateTimer);

            if (solution.GetTotalPrototypeQuantity(welder.FuelReagent) <= FixedPoint2.Zero)
            {
                ItemToggle.Toggle(uid, predicted: false);
            }

            Dirty(uid, welder);
            welder.WelderTimer -= welder.WelderUpdateTimer;
        }
    }
}

