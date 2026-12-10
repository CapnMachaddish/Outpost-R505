#nullable enable
using System.Linq;
using Content.Server._Mono.NPC.HTN.Operators;
using Content.Server.NPC;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>
/// #1887: every helm shares one autopilot operator, so its "arrival already announced" flag let one ship's stop silence
/// another ship's arrival cue. The flag is kept per ship now.
/// </summary>
[TestFixture]
[TestOf(typeof(ShipMoveToOperator))]
public sealed class AutopilotDoneFlagTest
{
    private const string DoneKey = "WgShipSteeringDoneRaised";

    /// <summary>The cue the helm plays on <see cref="SteeringDoneEvent"/> (ShuttleConsoleComponent.AutopilotDoneSound).</summary>
    private const string DoneSound = "autopilot_disengaged";

    [Test]
    public async Task EachShipAnnouncesItsOwnArrival()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var op = new ShipMoveToOperator();
            op.Initialize(entMan.EntitySysManager);

            // Two helms: each SteeringDoneEvent plays the arrival cue at the helm it was raised on.
            var firstHelm = entMan.SpawnEntity("ComputerShuttle", new MapCoordinates(0, 0, map.MapId));
            var secondHelm = entMan.SpawnEntity("ComputerShuttle", new MapCoordinates(20, 0, map.MapId));
            int Cues(EntityUid helm)
            {
                var count = 0;
                var query = entMan.EntityQueryEnumerator<AudioComponent, TransformComponent>();
                while (query.MoveNext(out _, out var audio, out var xform))
                {
                    string file = audio.FileName;
                    if (file.Contains(DoneSound) && xform.ParentUid == helm)
                        count++;
                }

                return count;
            }

            var first = new NPCBlackboard();
            first.SetValue(NPCBlackboard.Owner, firstHelm);
            var second = new NPCBlackboard();
            second.SetValue(NPCBlackboard.Owner, secondHelm);

            op.Startup(first);
            op.Startup(second);
            op.ConditionalShutdown(second);

            Assert.Multiple(() =>
            {
                Assert.That(Cues(secondHelm), Is.EqualTo(1), "The ship that stopped did not announce it.");
                Assert.That(Cues(firstHelm), Is.Zero, "Another ship's stop played this ship's arrival cue.");
                Assert.That(first.TryGetValue<bool>(DoneKey, out var firstDone, entMan) && !firstDone, Is.True,
                    "Another ship's stop counted as this ship's arrival.");
            });

            op.ConditionalShutdown(first);
            // A plan ending after its task already did must not announce the arrival again.
            op.ConditionalShutdown(first);
            op.ConditionalShutdown(second);

            Assert.Multiple(() =>
            {
                Assert.That(Cues(firstHelm), Is.EqualTo(1), "The first ship's arrival was silenced by the second's, or announced twice.");
                Assert.That(Cues(secondHelm), Is.EqualTo(1), "The second ship's arrival was announced twice.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
