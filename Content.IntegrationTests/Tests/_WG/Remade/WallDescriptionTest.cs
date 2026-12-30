#nullable enable
using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Remade;

/// <summary>What the descriptions of hull walls say they keep out.</summary>
public sealed class WallDescriptionTest
{
    [Test]
    public async Task WallsKeepTheRemadeOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var prototypes = pair.Server.ProtoMan;
            Assert.That(prototypes.Index<EntityPrototype>("WallPlastitanium").Description, Is.EqualTo("Keeps the air in and the Remade out."));
            Assert.That(prototypes.EnumeratePrototypes<EntityPrototype>().Where(proto => proto.Description.Contains("the chimera out")).Select(proto => proto.ID), Is.Empty);
        });
        await pair.CleanReturnAsync();
    }
}
