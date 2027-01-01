using Content.Server.Mind;
using Content.Shared._Goobstation.Weapons.AmmoSelector;
using Content.Shared._WG.Weapons;
using Content.Shared.Electrocution;
using Content.Shared.Emag.Systems;
using Content.Shared.Roles;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>Checks the DT-12 lock on both trigger pulls and selector messages.</summary>
[TestFixture]
public sealed class LawbringerSecurityTest
{
    /// <summary>The cooldown suppresses punishment only. An emag unlocks just the targeted gun.</summary>
    [Test]
    public async Task UnauthorizedUseAndEmag()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var user = entities.SpawnAtPosition("MobHuman", map.GridCoords);
            var gun = entities.SpawnAtPosition("WeaponEnergyGunLawbringer", map.GridCoords);
            var other = entities.SpawnAtPosition("WeaponEnergyGunLawbringer", map.GridCoords);
            var emag = entities.SpawnAtPosition("EmagUnlimited", map.GridCoords);
            var security = entities.GetComponent<WGLawbringerSecurityComponent>(gun);

            bool Blocked(EntityUid pistol)
            {
                var shot = new AttemptShootEvent(user, null);
                entities.EventBus.RaiseLocalEvent(pistol, ref shot);
                return shot.Cancelled;
            }

            bool SelectorBlocked()
            {
                var message = new BoundUserInterfaceMessageAttempt(user, gun, AmmoSelectorUiKey.Key,
                    new AmmoSelectedMessage("BulletEnergyGunExecute"));
                entities.EventBus.RaiseLocalEvent(gun, ref message);
                return message.Cancelled;
            }

            Assert.That(SelectorBlocked(), Is.True);
            Assert.That(Blocked(gun), Is.True);
            Assert.That(entities.HasComponent<ElectrocutedComponent>(user), Is.True);
            Assert.That(security.NextShock, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(Blocked(gun), Is.True);
            Assert.That(entities.System<EmagSystem>().TryEmagEffect((emag, null), user, gun), Is.True);
            Assert.That(Blocked(gun), Is.False);
            Assert.That(SelectorBlocked(), Is.False);
            Assert.That(Blocked(other), Is.True);

            var minds = entities.System<MindSystem>();
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind.Owner, user);
            entities.System<SharedRoleSystem>().MindAddJobRole(mind.Owner, silent: true, jobPrototype: "SecurityGuard");
            Assert.That(Blocked(other), Is.True, "A Judge mind alone cannot authorize a different body.");
            entities.EnsureComponent<WGLawbringerBiometricsComponent>(user);
            Assert.That(Blocked(other), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
