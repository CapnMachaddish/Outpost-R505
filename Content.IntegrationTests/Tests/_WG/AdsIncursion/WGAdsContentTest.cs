#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._Mono.FireControl;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.GameTicking.Presets;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.FireControl;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.AdsIncursion;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.SectorControl;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AdsIncursion;

/// <summary>The ADS campaign content as shipped: one campaign for every vote option, sound ladders and encounters, and the rule in the Contested Sector preset.</summary>
[TestFixture]
public sealed class WGAdsContentTest
{
    private static ProtoId<GamePresetPrototype> WGContestedSectorProto => "WGContestedSector";
    private static readonly ProtoId<VesselPrototype> WGAdsRazorProto = "WGAdsRazor";

    private static bool IsTest(string id)
    {
        return id.StartsWith("WGTest");
    }

    /// <summary>The lobby vote offers presets; each must run exactly one ADS campaign.</summary>
    [Test]
    public async Task EveryVotablePresetHasExactlyOneCampaign()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
            var campaigns = prototypes.EnumeratePrototypes<WGAdsCampaignPrototype>().Where(campaign => !IsTest(campaign.ID)).ToList();
            var presets = prototypes.EnumeratePrototypes<WGEncounterPresetPrototype>().Where(preset => preset.Votable && !IsTest(preset.ID)).ToList();
            Assert.That(presets, Is.Not.Empty);
            foreach (var preset in presets)
            {
                Assert.That(campaigns.Count(campaign => campaign.Preset == preset.ID), Is.EqualTo(1), $"{preset.ID} runs exactly one ADS campaign");
            }

            foreach (var campaign in campaigns)
            {
                Assert.That(prototypes.HasIndex(campaign.Preset), Is.True, $"{campaign.ID} names a real preset");
            }

            var ashfall = prototypes.Index<GamePresetPrototype>(WGContestedSectorProto);
            Assert.That(ashfall.Rules, Does.Contain("WGAdsCampaignRule"), "The Contested Sector preset runs the ADS beside the Reavers.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The lists by tier have a tier each, the ladder climbs, and the faction, encounters, sounds and credits all exist.</summary>
    [Test]
    public async Task EveryCampaignIsWellFormed()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
            var resources = pair.Server.ResolveDependency<IResourceManager>();
            var campaigns = prototypes.EnumeratePrototypes<WGAdsCampaignPrototype>().Where(campaign => !IsTest(campaign.ID)).ToList();
            Assert.That(campaigns, Is.Not.Empty);
            foreach (var campaign in campaigns)
            {
                var id = campaign.ID;
                var faction = prototypes.Index(campaign.Faction);
                Assert.That(faction.Blockades, Is.False, $"{id}: the ADS never blockades a station");
                foreach (var list in new[] { campaign.Sweeps, campaign.Interdicts, campaign.MaxSentinelsByTier, campaign.NodeBounty, campaign.RetakeBounty })
                {
                    Assert.That(list, Has.Count.EqualTo(6), $"{id}: a value for each tier");
                    Assert.That(list, Is.Ordered.Ascending, $"{id}: higher tiers never get less");
                }

                Assert.That(campaign.TierThresholds, Has.Count.EqualTo(5), $"{id}: a threshold for each of tiers 1 to 5");
                Assert.That(campaign.TierThresholds, Is.Ordered.Ascending, $"{id}: the ladder climbs");
                Assert.That(campaign.ChallengeTier, Is.InRange(1, 5), $"{id}");
                Assert.That(campaign.MaxChallenges, Is.GreaterThan(0), $"{id}");
                Assert.That(campaign.MaxNodes, Is.GreaterThan(0), $"{id}");
                Assert.That(campaign.CellsPerNode, Is.GreaterThan(0), $"{id}");

                foreach (var grant in campaign.Credits)
                {
                    Assert.That(prototypes.HasIndex(grant.Entity), Is.True, $"{id}: credit {grant.Entity}");
                    foreach (var company in grant.Companies)
                    {
                        Assert.That(prototypes.HasIndex<CompanyPrototype>(company), Is.True, $"{id}: credit company {company}");
                    }
                }

                foreach (var sound in new[] { campaign.RisingSound, campaign.FallingSound })
                {
                    var path = ((Robust.Shared.Audio.SoundPathSpecifier) sound).Path;
                    Assert.That(resources.ContentFileExists(path), Is.True, $"{id}: {path}");
                }

                foreach (var encounterId in new[] { campaign.Node, campaign.Deployment, campaign.Sentinel, campaign.Sweep, campaign.Interdictor })
                {
                    var encounter = prototypes.Index(encounterId);
                    Assert.That(encounter.Start, Is.EqualTo(WGEncounterStart.Manual), $"{encounterId}: only the campaign starts it");
                    Assert.That(encounter.Ships, Is.Not.Empty, $"{encounterId}");
                    Assert.That(encounter.Ships[0].Key, Is.EqualTo("lead"), $"{encounterId}: the first ship is the lead");
                }

                foreach (var encounterId in new[] { campaign.Sweep, campaign.Interdictor })
                {
                    var wing = prototypes.Index(encounterId).Ships.Single(ship => ship.Key != "lead");
                    Assert.That(wing.Objectives.Single().Kind, Is.EqualTo(WGCrewObjectiveKind.Escort), $"{encounterId}: the fighter flies with its lead");
                    Assert.That(wing.Objectives.Single().Target, Is.EqualTo("lead"), $"{encounterId}");
                    Assert.That(wing.Vessels, Is.EqualTo(new[] { WGAdsRazorProto }), $"{encounterId}");
                }

                Assert.That(prototypes.Index(campaign.Sweep).Lifetime, Is.EqualTo(WGEncounterLifetime.Transient), "A sweep jumps out when home.");
                Assert.That(prototypes.Index(campaign.Node).Lifetime, Is.EqualTo(WGEncounterLifetime.Persistent));
                Assert.That(prototypes.Index(campaign.Interdictor).Lifetime, Is.EqualTo(WGEncounterLifetime.Persistent));
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Razor fighter, edited by hand from the Razor N: pilot and gunner each stand beside their console, both guns come under fire control, its thrusters have power and the scuttle charge is gone.</summary>
    [Test]
    public async Task TheRazorCanFlyAndFight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = default;
        await server.WaitAssertion(() =>
        {
            var path = server.ResolveDependency<IPrototypeManager>().Index(WGAdsRazorProto).ShuttlePath;
            Assert.That(entities.System<MapLoaderSystem>().TryLoadGrid(map.MapId, path, out var loaded, offset: new Vector2(500f, 500f)), Is.True);
            grid = loaded!.Value.Owner;

            var posts = entities.System<WGCrewPlannerSystem>().Plan(grid, 0);
            var helm = Tile<ShuttleConsoleComponent>(entities, grid);
            var gunnery = Tile<FireControlConsoleComponent>(entities, grid);
            Assert.That(Beside(posts, WGCrewPostKind.Helm, helm), Is.True, "The pilot stands beside the helm.");
            Assert.That(Beside(posts, WGCrewPostKind.Gunnery, gunnery), Is.True, "The gunner stands beside the gunnery console.");
            Assert.That(posts.Select(post => post.Coordinates.Position).Distinct().Count(), Is.EqualTo(posts.Count), "Nobody shares a tile.");
            Assert.That(Aboard<HardpointComponent>(entities, grid).All(uid => entities.GetComponent<HardpointComponent>(uid).anchoring != null), Is.True,
                "Each hardpoint holds its gun.");
            Assert.That(Aboard<MetaDataComponent>(entities, grid).Any(uid => entities.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "ScuttleDeviceRazorN"),
                Is.False, "No scuttle charge.");
        });

        // The power net updates receivers every half second, and a slow runner can take a few intervals.
        var ready = false;
        for (var i = 0; i < 20 && !ready; i++)
        {
            await pair.RunTicksSync(20);
            await server.WaitPost(() => ready = Armed(entities, grid) && Powered(entities, grid));
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Armed(entities, grid), Is.True, "Both guns are under fire control.");
            Assert.That(Powered(entities, grid), Is.True, "Every thruster has power.");
        });

        // The APCs carry the ship until its substation has ramped up; too small, they run flat a few seconds in.
        for (var i = 0; i < 30; i++)
        {
            await pair.RunTicksSync(15);
            await server.WaitAssertion(() =>
                Assert.That(Powered(entities, grid), Is.True, $"The thrusters lost power {(i + 1) * 0.5f} s after they had it."));
        }

        await server.WaitPost(() => entities.DeleteEntity(grid));
        await pair.CleanReturnAsync();
    }

    /// <summary>The turrets inside the system's hulls are on its side: Syndicate and silicon ones shot its own units.</summary>
    [Test]
    public async Task TheTurretsAboardAreOnItsSide()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var loader = entities.System<MapLoaderSystem>();
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var side = new ProtoId<NpcFactionPrototype>[] { "WGAds" };
            var offset = 500f;
            foreach (var id in new[] { "WGAdsWyvern", "WGAdsZenith", "WGAdsWyrm" })
            {
                var path = prototypes.Index<VesselPrototype>(id).ShuttlePath;
                Assert.That(loader.TryLoadGrid(map.MapId, path, out var loaded, offset: new Vector2(offset, offset)), Is.True);
                var grid = loaded!.Value.Owner;
                offset += 500f;

                var turrets = Aboard<NpcFactionMemberComponent>(entities, grid).Where(uid => entities.HasComponent<GunComponent>(uid)).ToList();
                Assert.That(turrets, Is.Not.Empty, $"{id} has no turrets aboard.");
                foreach (var turret in turrets)
                {
                    Assert.That(entities.GetComponent<NpcFactionMemberComponent>(turret).Factions, Is.EquivalentTo(side),
                        $"{entities.ToPrettyString(turret)} on {id}");
                }

                entities.DeleteEntity(grid);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static List<EntityUid> Aboard<T>(IEntityManager entities, EntityUid grid) where T : IComponent
    {
        var found = new List<EntityUid>();
        var query = entities.AllEntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid && uid != grid)
                found.Add(uid);
        }

        return found;
    }

    private static Vector2 Tile<T>(IEntityManager entities, EntityUid grid) where T : IComponent
    {
        return entities.GetComponent<TransformComponent>(Aboard<T>(entities, grid).Single()).LocalPosition;
    }

    private static bool Beside(List<WGCrewPost> posts, WGCrewPostKind kind, Vector2 console)
    {
        return Vector2.Distance(posts.Single(post => post.Kind == kind).Coordinates.Position, console) < 1.1f;
    }

    private static bool Armed(IEntityManager entities, EntityUid grid)
    {
        var guns = Aboard<FireControllableComponent>(entities, grid);
        return guns.Count == 2 && guns.All(gun => entities.GetComponent<FireControllableComponent>(gun).ControllingServer != null);
    }

    private static bool Powered(IEntityManager entities, EntityUid grid)
    {
        // Sixteen engines and two gyroscopes, which are thrusters too.
        var thrusters = Aboard<ThrusterComponent>(entities, grid);
        return thrusters.Count == 18 && thrusters.All(uid => entities.GetComponent<ApcPowerReceiverComponent>(uid).Powered);
    }
}
