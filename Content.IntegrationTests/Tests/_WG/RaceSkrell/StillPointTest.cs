#nullable enable
using System.Numerics;
using Content.Server._WG.Lattice;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server._WG.RaceSkrell.StillPoint;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceSkrell.StillPoint;
using Content.Shared.Interaction.Events;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A Skrell steadies people in the Coda, halves what they feel while it sits still, and takes Drift for it.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellStillPointSystem))]
public sealed class StillPointTest
{
    [Test]
    public async Task ItHalvesWhatTheOthersFeel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var stills = entMan.System<WGSkrellStillPointSystem>();
        var friend = await server.AddDummySession("friend");

        EntityUid skrell = default, human = default;
        await server.WaitAssertion(() =>
        {
            entMan.System<WGLatticeSystem>().Setup(map.MapUid);
            entMan.EnsureComponent<ShuttleComponent>(map.Grid);
            entMan.System<SharedTransformSystem>().SetWorldPosition(map.Grid.Owner, new Vector2(72000f, 0f));
            skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 3, 1);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            server.PlayerMan.SetAttachedEntity(pair.Player, skrell);
            server.PlayerMan.SetAttachedEntity(friend, human);
            entMan.EnsureComponent<WGDriftComponent>(map.Grid).Drift = 40f;
        });
        await pair.RunSeconds(3f);

        var before = 0f;
        await server.WaitAssertion(() =>
        {
            // The Skrell alone is worth three crewmates: 30% off.
            var ship = entMan.GetComponent<WGDriftComponent>(map.Grid).Drift;
            before = entMan.GetComponent<WGDriftComponent>(human).Felt / ship;
            Assert.That(before, Is.EqualTo(0.7f).Within(0.02f));
            Assert.That(stills.TryHold((skrell, entMan.GetComponent<WGSkrellStillPointComponent>(skrell))), Is.True);
            Assert.That(entMan.HasComponent<WGSkrellHoldingStillComponent>(skrell), Is.True);

            var attack = new AttackAttemptEvent(skrell);
            entMan.EventBus.RaiseLocalEvent(skrell, attack);
            Assert.That(attack.Cancelled, Is.True, "it can fight meanwhile");
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var ship = entMan.GetComponent<WGDriftComponent>(map.Grid).Drift;
            Assert.That(entMan.GetComponent<WGDriftComponent>(human).Felt / ship, Is.EqualTo(before / 2f).Within(0.02f));
            var own = entMan.GetComponent<WGDriftComponent>(skrell).Mind;
            Assert.That(own, Is.GreaterThan(0f), "it costs the Skrell nothing");
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.LessThan(599.5f));

            entMan.System<SharedTransformSystem>().SetCoordinates(skrell, entMan.GetComponent<TransformComponent>(human).Coordinates);
        });
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellHoldingStillComponent>(skrell), Is.False, "it goes on while the Skrell moves");
            var ship = entMan.GetComponent<WGDriftComponent>(map.Grid).Drift;
            Assert.That(entMan.GetComponent<WGDriftComponent>(human).Felt / ship, Is.EqualTo(before).Within(0.02f), "the calm stays");

            entMan.System<WGDriftMindSystem>().Add(skrell, 55f, WGDriftFlavour.Unmooring);
            Assert.That(entMan.System<WGSkrellMindSystem>().CanUse(skrell, WGSkrellPower.StillPoint, out _, out _), Is.True);
            Assert.That(stills.TryHold((skrell, entMan.GetComponent<WGSkrellStillPointComponent>(skrell))), Is.False, "it holds with a full head");
            server.PlayerMan.SetAttachedEntity(friend, null);
            server.PlayerMan.SetAttachedEntity(pair.Player, null);
        });
        await pair.CleanReturnAsync();
    }
}
