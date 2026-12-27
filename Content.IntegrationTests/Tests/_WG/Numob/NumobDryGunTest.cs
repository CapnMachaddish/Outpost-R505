#nullable enable
using System.Collections.Generic;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.NPC;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>A mob notices that its target's gun ran empty, whether or not there was a sound just before.</summary>
[TestFixture]
[TestOf(typeof(MobSensesSystem))]
public sealed class NumobDryGunTest
{
    private const string DryGun = "WGTestNumobDryGun";

    // A gun with nothing to feed it is empty from the first pull of the trigger.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestNumobDryGun
  components:
  - type: Item
  - type: Gun
";

    [TestCase(5, true)]
    [TestCase(25, false)]
    public async Task DryGunIsNoticedWithoutASound(int distance, bool noticed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default, shooter = default, gun = default;

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, distance + 3, 3, gravity: true);
            shooter = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 1, 1));
            gun = entMan.SpawnAttachedTo(DryGun, NumobTestKit.Tile(map, 1, 1));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(shooter, gun, checkActionBlocker: false), Is.True);

            mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1 + distance, 1));
            entMan.GetComponent<HTNComponent>(mob).SleepPlayerCheckRangeOverride = NPCSystem.ManualSleepRange;
            NumobTestKit.Freeze(entMan, timing, mob, shooter);
            Assert.That(entMan.GetComponent<MobSensesComponent>(mob).HearingRange, Is.InRange(6f, 24f),
                "Precondition: one distance is inside the mob's range and the other outside.");

            var bark = entMan.EnsureComponent<MobBarkComponent>(mob);
            bark.Sets = new List<string> { "soldier" };
            bark.Events.Clear();
            bark.HearRange = 0f;
        });
        await pair.RunTicksSync(2);

        // The last sound was made with nobody awake to hear it.
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ActiveNPCComponent>(mob), Is.False, "Precondition: the mob is asleep.");
            var at = entMan.System<SharedTransformSystem>().GetMapCoordinates(shooter);
            entMan.System<MobSensesSystem>().Hear(at, EntityUid.Invalid, 1f, true);
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            entMan.System<NPCSystem>().WakeNPC(mob);
            var barks = entMan.System<MobBarkSystem>();
            var before = barks.Fired(MobBarkKind.TargetDry);
            var comp = entMan.GetComponent<GunComponent>(gun);
            entMan.System<SharedGunSystem>().AttemptShoot(shooter, gun, comp, NumobTestKit.Tile(map, 1 + distance, 1));

            Assert.That(comp.NextFire, Is.GreaterThan(timing.CurTime), "Precondition: the trigger was pulled.");
            Assert.That(barks.Fired(MobBarkKind.TargetDry) - before, Is.EqualTo(noticed ? 1 : 0));
        });

        await pair.CleanReturnAsync();
    }
}
