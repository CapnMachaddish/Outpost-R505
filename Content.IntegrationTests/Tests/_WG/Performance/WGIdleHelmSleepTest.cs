#nullable enable
using System.Numerics;
using Content.Server._Mono.NPC.HTN;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Performance;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>
/// A piloted hull whose pilots all give no input may sleep; any input, or <c>wg.movers.idle_helm_sleep</c> off, keeps
/// it awake as upstream does. An NPC steerer holding still answers with a zero input every tick it isn't due.
/// </summary>
[TestFixture]
[TestOf(typeof(MoverController))]
public sealed class WGIdleHelmSleepTest
{
    /// <summary>ShipSteeringSystem's steering period: a steerer not due this tick answers with its held input.</summary>
    private const int SteeringPeriod = 2;

    [Test]
    public async Task ZeroInputLetsTheHullSleep()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mover = server.System<MoverController>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        try
        {
            await server.WaitAssertion(() =>
            {
                var hull = map.Grid.Owner;
                entMan.EnsureComponent<ShuttleComponent>(hull);
                var piloted = entMan.EnsureComponent<PilotedShuttleComponent>(hull);
                var body = entMan.GetComponent<PhysicsComponent>(hull);

                // A steerer that isn't due this tick, so it answers with its held input instead of steering.
                ShipSteererComponent? steerer = null;
                EntityUid source = default;
                for (var i = 0; i < 16 && steerer == null; i++)
                {
                    source = entMan.SpawnAttachedTo(null, map.GridCoords);
                    if (WGTickSpread.Due(source, timing.CurTick, SteeringPeriod))
                        continue;
                    steerer = entMan.AddComponent<ShipSteererComponent>(source);
                }

                Assert.That(steerer, Is.Not.Null, "No spawned steerer was off its steering tick.");

                bool SleepAllowedAfter(Vector2 strafe)
                {
                    piloted.InputSources.Add(source);
                    steerer!.WGLastInput = new ShuttleInput(strafe, 0f, 0f);
                    mover.UpdateBeforeSolve(false, 1f / 30f);
                    Assert.That(piloted.ActiveSources, Is.EqualTo(1), "The steerer's input wasn't counted.");
                    return body.SleepingAllowed;
                }

                Assert.That(SleepAllowedAfter(Vector2.Zero), Is.True, "A hull with only zero input stayed sleepless.");
                Assert.That(SleepAllowedAfter(new Vector2(1f, 0f)), Is.False, "A hull under thrust may sleep.");

                server.CfgMan.SetCVar(WGPerformanceCVars.IdleHelmSleep, false);
                Assert.That(SleepAllowedAfter(Vector2.Zero), Is.False, "With the cvar off a piloted hull never sleeps.");
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGPerformanceCVars.IdleHelmSleep, true));
        }

        await pair.CleanReturnAsync();
    }
}
