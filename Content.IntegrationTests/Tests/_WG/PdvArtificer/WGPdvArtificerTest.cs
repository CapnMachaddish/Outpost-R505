using System.Linq;
using Content.Shared._WG.RoundSetup;
using Content.Server.Access.Components;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.PdvArtificer;

/// <summary>The PDV Artificer is a PDV job with its engineer loadout, rank ladder and ID.</summary>
[TestFixture]
public sealed class WGPdvArtificerTest
{
    private const string Job = "WGPdvArtificer";

    [Test]
    public async Task ArtificerIsAPdvEngineer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ResolveDependency<IPrototypeManager>();
        var entities = server.ResolveDependency<IEntityManager>();

        await server.WaitAssertion(() =>
        {
            var job = protos.Index<JobPrototype>(Job);
            Assert.That(job.AssignedCompany, Is.EqualTo("PDV"));
            Assert.That(protos.Index<DepartmentPrototype>("Antag").Roles.Select(r => r.Id), Does.Contain(Job));
            Assert.That(WGFactionCrewPolicy.PdvJobs, Does.Contain(Job));
            Assert.That(WGFactionCrewPolicy.Rank(WGCrewFaction.PDV, Job),
                Is.EqualTo(WGFactionCrewPolicy.Rank(WGCrewFaction.PDV, "Pirate")));

            var groups = protos.Index<RoleLoadoutPrototype>("Job" + Job).Groups.Select(g => g.Id).ToList();
            Assert.That(groups, Does.Contain("WGPdvRanksRakhshan"));
            Assert.That(groups, Does.Contain("WGPdvArtificerBelt"));

            var map = entities.System<SharedMapSystem>().CreateMap(out var mapId);
            var card = entities.Spawn("WGPdvArtificerIDCard", new MapCoordinates(0, 0, mapId));
            Assert.That(entities.GetComponent<PresetIdCardComponent>(card).JobName?.Id, Is.EqualTo(Job));
            entities.DeleteEntity(map);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Artificer can be told from a Rakhshan by its HUD icon.</summary>
    [Test]
    public async Task ArtificerHasItsOwnJobIcon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var protos = client.ResolveDependency<IPrototypeManager>();
            var icon = (SpriteSpecifier.Rsi) protos.Index<JobIconPrototype>("JobIconWGPdvArtificer").Icon;
            Assert.That(icon, Is.Not.EqualTo(protos.Index<JobIconPrototype>("JobIconPirate").Icon));

            var sheet = client.ResolveDependency<IResourceCache>()
                .GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / icon.RsiPath);
            Assert.That(sheet.RSI.TryGetState(icon.RsiState, out _), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
