#nullable enable
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared._WG.Xenonids.Acid;
using Content.Shared.Damage;
using Content.Shared.Mech.Components;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>Charged spit and contact acid damage a chassis without dissolving it or stacking.</summary>
[TestFixture]
public sealed class XenoMachineAcidTest
{
    [TestCase("MechGygax")]
    [TestCase("VehicleTank")]
    public async Task ChargedSpitExpires(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;
        float start = 0;

        float Integrity() => entities.TryGetComponent<MechComponent>(target, out var mech)
            ? mech.Integrity.Float()
            : entities.GetComponent<HardpointIntegrityComponent>(target).Integrity;

        void Hit(string id)
        {
            var shot = entities.SpawnAttachedTo(id, map.GridCoords);
            var ev = new ProjectileHitEvent(new DamageSpecifier(), target);
            entities.EventBus.RaiseLocalEvent(shot, ref ev);
            entities.DeleteEntity(shot);
        }

        await server.WaitAssertion(() =>
        {
            target = entities.SpawnAttachedTo(prototype, map.GridCoords);
            start = Integrity();
            Hit("XenoSpitProjectile");
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(target), Is.False);
            Hit("XenoChargedSpitProjectile");
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(target));
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(Integrity(), Is.LessThan(start));
            Hit("XenoChargedSpitProjectile");
        });

        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(target), Is.False);
            Assert.That(start - Integrity(), Is.EqualTo(prototype == "MechGygax" ? 25.2f : 36f).Within(0.1f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ContactAcidCanBeCleaned()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mech = default;
        EntityUid visual = default;
        await server.WaitAssertion(() =>
        {
            mech = entities.SpawnAttachedTo("MechGygax", map.GridCoords);
            var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(Vector2.UnitX));
            server.System<SharedXenoAcidSystem>().ApplyAcid("XenoAcidNormal", XenoAcidStrength.Normal,
                mech, 8, 1, TimeSpan.FromSeconds(1));
            Assert.That(entities.HasComponent<TimedCorrodingComponent>(mech), Is.False);
            visual = entities.GetComponent<WGMachineAcidComponent>(mech).Visual;
            var verbs = server.System<SharedVerbSystem>().GetLocalVerbs(mech, user, typeof(Verb));
            var text = server.ResolveDependency<ILocalizationManager>().GetString("wg-xeno-machine-acid-clean");
            verbs.Single(verb => verb.Text == text).Act!.Invoke();
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(mech));
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(mech), Is.False);
            Assert.That(entities.HasComponent<WGMachineAcidComponent>(mech), Is.False);
            Assert.That(entities.Deleted(visual));
        });
        await pair.CleanReturnAsync();
    }
}
