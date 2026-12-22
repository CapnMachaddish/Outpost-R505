#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.MedicalAlerts;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Players;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.MedicalAlerts;

/// <summary>
/// A tracking implant calls again for a dead player, holds off while they are being seen to, and stops once the player
/// has left the body.
/// </summary>
[TestFixture]
[TestOf(typeof(WGRattleRepeatSystem))]
public sealed class WGRattleRepeatTest : GameTest
{
    private const string Implant = "WGTestRattleImplant";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestRattleImplant
  parent: MedicalTrackingImplant
  components:
  - type: WGRattleRepeat
    interval: 1
";

    [Test]
    public async Task CallsAgainUntilSomeoneComes()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        var minds = SEntMan.System<SharedMindSystem>();
        EntityUid body = default;
        EntityUid implant = default;

        await Server.WaitPost(() =>
        {
            minds.WipeMind(ServerSession!.ContentData()?.Mind);
            body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, body);
            implant = SEntMan.Spawn(Implant, MapCoordinates.Nullspace);
            SEntMan.System<SharedSubdermalImplantSystem>().ForceImplant(body, implant, SEntMan.GetComponent<SubdermalImplantComponent>(implant));
        });
        await RunTicksSync(5);

        var repeat = SEntMan.GetComponent<WGRattleRepeatComponent>(implant);
        Assert.That(repeat.Left, Is.Zero, "a living wearer has nothing to repeat.");

        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead));
        Assert.That(repeat.Left, Is.EqualTo(3));

        await RunSeconds(7);
        Assert.That(repeat.Left, Is.LessThan(3), "the call was not repeated.");

        // Someone is dragging them off.
        EntityUid rescuer = default;
        await Server.WaitAssertion(() =>
        {
            rescuer = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(SEntMan.System<PullingSystem>().TryStartPull(rescuer, body), Is.True, "Precondition: the pull did not start.");
        });
        var left = repeat.Left;
        await RunSeconds(6);
        Assert.That(repeat.Left, Is.EqualTo(left), "the call was repeated for a body someone has with them.");

        // The player takes another body.
        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(rescuer);
            minds.WipeMind(ServerSession!.ContentData()?.Mind);
        });
        await RunSeconds(6);
        Assert.That(repeat.Left, Is.Zero, "the call goes on for a body its player has left.");
    }
}
