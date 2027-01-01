#nullable enable
using Content.Shared._Mono.Blocking.Components;
using Content.Shared._WG.Weapons.Ranged.Components;
using Content.Shared._WG.Weapons.Ranged.Events;
using Content.Shared._WG.Weapons.Ranged.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Prototypes;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>A gun with a shield penalty fires wider beside a raised shield and as usual without one (report 2576).</summary>
[TestFixture]
[TestOf(typeof(WGShieldSpreadSystem))]
public sealed class ShieldSpreadTest
{
    private const string Dignity = "WeaponEnergyShotgunDignity";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: ShieldSpreadTestPistol
  parent: WeaponPistolMk58
  components:
  - type: WGShieldSpread
    multiplier: 3
    addedAim: 10
";

    [TestCase(Dignity)]
    [TestCase("ShieldSpreadTestPistol")]
    public async Task ShieldWidensTheSpread(string gunProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var hands = entities.System<SharedHandsSystem>();

        await server.WaitAssertion(() =>
        {
            var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var gun = entities.SpawnAttachedTo(gunProto, map.GridCoords);
            var penalty = entities.GetComponent<WGShieldSpreadComponent>(gun);
            Assert.That(penalty.Multiplier, Is.GreaterThan(1f));
            Assert.That(hands.TryPickupAnyHand(user, gun), Is.True);
            var (pellets, aim) = Spread();

            var shield = entities.SpawnAttachedTo("RiotShield", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, shield), Is.True);
            var (widePellets, wideAim) = Spread();
            Assert.That(widePellets.Degrees, Is.EqualTo(pellets.Degrees * penalty.Multiplier).Within(0.01));
            Assert.That(wideAim.Degrees, Is.EqualTo(aim.Degrees * penalty.Multiplier + penalty.AddedAim.Degrees).Within(0.01));

            Assert.That(hands.TryDrop(user, shield), Is.True);
            Assert.That(Spread(), Is.EqualTo((pellets, aim)));

            (Angle Pellets, Angle Aim) Spread()
            {
                var fan = new GunGetAmmoSpreadEvent(Angle.FromDegrees(10));
                entities.EventBus.RaiseLocalEvent(gun, ref fan);
                var scatter = new WGGetAimSpreadEvent(Angle.FromDegrees(2));
                entities.EventBus.RaiseLocalEvent(gun, ref scatter);
                return (fan.Spread, scatter.Spread);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The penalty does nothing on a gun that can't fire beside a shield, so one without the exemption is a mistake.</summary>
    [Test]
    public async Task PenaltyNeedsTheExemption()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            foreach (var proto in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.HasComp<WGShieldSpreadComponent>(factory))
                    continue;

                Assert.That(proto.TryComp(out CanShootWithShieldComponent? exempt, factory) && exempt.Enabled, Is.True, proto.ID);
            }
        });

        await pair.CleanReturnAsync();
    }
}
