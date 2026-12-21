#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.Carcinoma;
using Content.Server._WG.Fauna;
using Content.Server._WG.Numob;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.CavernEncounters;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Carcinoma;

/// <summary>Exercise the wandering predators away from any heart or extraction wave.</summary>
[TestFixture]
public sealed class ApexPredatorTest
{
    /// <summary>Each den is unique to the Gut and awards one saleable specimen.</summary>
    [TestCase("WGButcherDen", "WGGutButcher", "WGButcherHook", 18000)]
    [TestCase("WGChoirDen", "WGGutChoir", "WGChoirTongue", 15000)]
    [TestCase("WGBurrowerDen", "WGGutBurrower", "WGBurrowerTooth", 16000)]
    public async Task DenAndSpecimen(string den, string id, string specimen, int price)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid hunter = default;
        await server.WaitAssertion(() =>
        {
            var tables = server.ProtoMan.EnumeratePrototypes<WGCavernEncounterTablePrototype>()
                .Where(table => table.Encounters.ContainsKey(den)).ToArray();
            Assert.That(tables.Single().Surface.Id, Is.EqualTo("WGSurfaceCarcinoma"));
            Assert.That(tables.Single().Limits[den], Is.EqualTo(1));
            var entry = server.ProtoMan.Index<WGCavernEncounterPrototype>(den).Entries.Single();
            Assert.That(entry.Ids.Single().Id, Is.EqualTo(id));
            Assert.That(entry.Max, Is.EqualTo(1));
            NumobTestKit.Floor(pair, map, 10, 10, gravity: true);
            hunter = NumobTestKit.Mob(em, id, NumobTestKit.Tile(map, 5, 5));
            Assert.That(em.GetComponent<MobPatrolComponent>(hunter).Roam);
            Assert.That(em.GetComponent<MobSensesComponent>(hunter).IsolatedWeight, Is.Positive);
            Assert.That(em.HasComponent<WGHeartDefenderComponent>(hunter), Is.False);
            server.System<MobStateSystem>().ChangeMobState(hunter, MobState.Dead);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(hunter));
            var count = 0;
            var query = em.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID != specimen)
                    continue;
                Assert.That(server.System<PricingSystem>().GetPrice(uid), Is.GreaterThanOrEqualTo(price));
                count++;
            }
            Assert.That(count, Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The call has a two-second kill window and cannot repeat on further damage.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ChoirCall(bool interrupt)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid choir = default;
        int Leeches() => em.EntityQuery<MetaDataComponent>().Count(meta => meta.EntityPrototype?.ID == "WGMobCavernBloodLeech");
        void Hit(int amount) => server.System<DamageableSystem>().TryChangeDamage(choir,
            new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), amount), true);
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 12, gravity: true);
            choir = NumobTestKit.Mob(em, "WGGutChoir", NumobTestKit.Tile(map, 6, 6));
            var call = em.GetComponent<WGApexPredatorComponent>(choir);
            Hit(100);
            Assert.That(call.AnswerAt, Is.Null);
            Hit(40);
            Assert.That(call.AnswerAt, Is.Not.Null);
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Leeches(), Is.Zero);
            if (interrupt)
                Hit(160);
        });
        await pair.RunSeconds(0.75f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Leeches(), Is.EqualTo(interrupt ? 0 : 3));
            if (interrupt)
                return;
            Hit(10);
            Assert.That(em.GetComponent<WGApexPredatorComponent>(choir).AnswerAt, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Run the actual targeted actions on a floor with gravity and a stationary victim.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task Ambush(bool charge)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var previous = pair.Player!.AttachedEntity;
        EntityUid hunter = default, victim = default;
        float Wound() => em.GetComponent<DamageableComponent>(victim)
            .Damage.DamageDict.GetValueOrDefault(charge ? "Slash" : "Piercing").Float();
        await server.WaitPost(() => NumobTestKit.Floor(pair, map, 24, 16, gravity: true));
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            NumobTestKit.FillAir(pair, map);
            victim = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 14, 8));
            server.PlayerMan.SetAttachedEntity(pair.Player, victim);
            hunter = NumobTestKit.Mob(em, charge ? "WGGutButcher" : "WGGutBurrower",
                NumobTestKit.Tile(map, 9, 8), awake: true);
            Assert.That(server.System<FaunaAbilitiesSystem>().TryAbility(hunter, victim, null));
            if (charge)
                Assert.That(em.GetComponent<FaunaChargeComponent>(hunter).PendingTarget, Is.EqualTo(victim));
            else
                Assert.That(em.GetComponent<FaunaDigAmbushComponent>(hunter).HoleEntity, Is.Not.Null);
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() => Assert.That(Wound(), Is.Zero));
        await pair.RunSeconds(1.6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Wound(), Is.Positive);
            var position = em.GetComponent<TransformComponent>(hunter).Coordinates;
            Assert.That(position.EntityId, Is.EqualTo(map.Grid.Owner));
            if (charge)
            {
                var dragged = em.GetComponent<TransformComponent>(victim).Coordinates.X;
                Assert.That(dragged, Is.LessThan(13f));
                Assert.That(position.X, Is.LessThan(13f).And.EqualTo(dragged).Within(1.5f));
            }
            else
            {
                Assert.That(em.GetComponent<FaunaDigAmbushComponent>(hunter).HoleEntity, Is.Null);
                Assert.That(position.X, Is.GreaterThan(12f));
            }
            server.PlayerMan.SetAttachedEntity(pair.Player, previous);
        });
        await pair.CleanReturnAsync();
    }
}
