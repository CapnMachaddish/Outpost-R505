#nullable enable
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.AsteroidMining;

/// <summary>
/// Asteroid rocks take Structural damage, nearly all of a ship gun's damage, so an M25 mining pulsar can shatter one.
/// Rocks used to be Inorganic, which drops Structural entirely.
/// </summary>
[TestFixture]
public sealed class WGAsteroidRockDamageTest
{
    [Test]
    public async Task RocksTakeStructuralDamage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var rock = entMan.SpawnAttachedTo("WGAsteroidRockSmall", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var structural = server.ProtoMan.Index<DamageTypePrototype>("Structural");
            entMan.System<DamageableSystem>().TryChangeDamage(rock, new DamageSpecifier(structural, FixedPoint2.New(100)));

            // Metallic halves Structural.
            Assert.That(entMan.GetComponent<DamageableComponent>(rock).TotalDamage, Is.EqualTo(FixedPoint2.New(50)),
                "A rock dropped the Structural damage a ship gun deals.");
            entMan.DeleteEntity(rock);
        });

        await pair.CleanReturnAsync();
    }
}
