#nullable enable
using Content.Shared._DV.Weapons.Ranged.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>A holder's poor aim multiplies the spread a gun has in both hands, not the loose spread before the grip.</summary>
[TestFixture]
[TestOf(typeof(PlayerAccuracyModifierComponent))]
public sealed class HeldGunSpreadTest
{
    private const string Rifle = "WeaponRifleMR3CRegistered";

    [Test]
    public async Task OniSpreadIsFourTimesAHumansInBothHands()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            (double Min, double Max, double Increase) Gripped(string holder)
            {
                var user = entMan.SpawnAttachedTo(holder, map.GridCoords);
                var gun = entMan.SpawnAttachedTo(Rifle, map.GridCoords);
                Assert.That(entMan.HasComponent<GunWieldBonusComponent>(gun), Is.True, "Precondition: a grip does nothing for this gun.");
                Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, gun), Is.True);
                Assert.That(entMan.System<SharedWieldableSystem>().TryWield(gun, entMan.GetComponent<WieldableComponent>(gun), user), Is.True);

                var comp = entMan.GetComponent<GunComponent>(gun);
                var min = comp.MinAngleModified;
                var max = comp.MaxAngleModified;
                var increase = comp.AngleIncreaseModified;
                return (min.Degrees, max.Degrees, increase.Degrees);
            }

            var human = Gripped("MobHuman");
            var oni = Gripped("MobOni");
            Assert.That(human.Max, Is.GreaterThan(0), "Precondition: the gun has no spread at all.");
            Assert.Multiple(() =>
            {
                Assert.That(oni.Min, Is.EqualTo(Math.Min(human.Min * 4, 180)).Within(0.01));
                Assert.That(oni.Max, Is.EqualTo(Math.Min(human.Max * 4, 180)).Within(0.01));
                Assert.That(oni.Increase, Is.EqualTo(human.Increase * 4).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
