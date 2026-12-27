#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server._NF.GameRule;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Ghost;
using Content.Server._WG.TradeGoods.Components;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.Lattice;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>Places sort themselves into the sections of the ghost menu's Places tab, and hidden ones stay with the admins.</summary>
[TestFixture]
[TestOf(typeof(GhostOrbitSystem))]
public sealed class GhostPlacesTest
{
    /// <summary>One place of each kind, in the order the tab has them, and a hidden one.</summary>
    private static readonly string[] Names = { "Central", "Free Port", "Navy Yard", "Anchor", "Node", "World", "Outpost", "Hideout" };

    [Test]
    public async Task PlacesSortThemselves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();

        var maps = new Dictionary<string, (EntityUid Grid, EntityUid Map)>();
        foreach (var name in Names)
        {
            var map = await pair.CreateTestMap();
            maps[name] = (map.Grid.Owner, map.MapUid);
        }

        await server.WaitAssertion(() =>
        {
            var metadata = entities.System<MetaDataSystem>();
            foreach (var (name, (grid, _)) in maps)
                metadata.SetEntityName(grid, name);

            void Mark(string name, string id) => entities.EnsureComponent<WGTradeStationComponent>(maps[name].Grid).Id = id;
            Mark("Central", "Frontier");
            Mark("Free Port", "USSPCamelot");
            Mark("Navy Yard", "SomewhereNew");
            Mark("Node", "ZetaNode");
            Mark("Outpost", "Tinnia");
            Mark("Hideout", "NorthPole");
            entities.EnsureComponent<CompanyComponent>(maps["Navy Yard"].Grid).CompanyName = "TSF";
            entities.EnsureComponent<WGLatticeAnchorStationComponent>(maps["Anchor"].Grid);
            metadata.SetEntityName(entities.SpawnAttachedTo("PlanetEntity", new EntityCoordinates(maps["World"].Map, 200f, 200f)), "World");

            var places = Places(isAdmin: false);
            string? Section(string name) => places.Single(place => place.Name == name).Section?.Id;
            Assert.Multiple(() =>
            {
                Assert.That(Section("Central"), Is.EqualTo("WGGhostPlacesCaelestinus"));
                Assert.That(Section("Free Port"), Is.EqualTo("WGGhostPlacesFactions"));
                Assert.That(places.Single(place => place.Name == "Free Port").FactionTag, Is.EqualTo("USSP"), "The Union's port is the Union's, whoever rents there.");
                Assert.That(Section("Navy Yard"), Is.EqualTo("WGGhostPlacesFactions"), "A new station of a faction needs no entry anywhere.");
                Assert.That(Section("Anchor"), Is.EqualTo("WGGhostPlacesAnchors"));
                Assert.That(Section("Node"), Is.EqualTo("WGGhostPlacesAnchors"));
                Assert.That(Section("World"), Is.EqualTo("WGGhostPlacesPlanets"));
                Assert.That(Section("Outpost"), Is.EqualTo("WGGhostPlacesStations"));
                Assert.That(places.Any(place => place.Name == "Hideout"), Is.False, "A hidden point of interest is given away.");
            });

            var hidden = Places(isAdmin: true).Single(place => place.Name == "Hideout");
            Assert.That(hidden.AdminOnly, Is.True, "An admin sees it, and that others don't.");

            var order = server.ProtoMan.EnumeratePrototypes<WGGhostPlacesPrototype>().OrderBy(section => section.Order).Select(section => section.ID).ToList();
            Assert.That(Names.Take(7).Select(name => order.IndexOf(Section(name)!)), Is.Ordered, "The sections are out of order.");

            // Its core was never built, so the Lattice should not go on with it.
            entities.RemoveComponent<WGLatticeAnchorStationComponent>(maps["Anchor"].Grid);
        });

        await pair.CleanReturnAsync();
        return;

        List<GhostOrbitTarget> Places(bool isAdmin)
        {
            return orbit.BuildTargets(EntityUid.Invalid, isAdmin).Where(target => target.Category == GhostOrbitCategory.Place).ToList();
        }
    }

    /// <summary>What the menu is told of one place is what the list has of it: nothing, when the list leaves it out.</summary>
    [Test]
    public async Task ASingleAnswerFollowsTheList()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var orbit = server.System<GhostOrbitSystem>();
        var grids = new List<EntityUid>();
        for (var i = 0; i < 5; i++)
            grids.Add((await pair.CreateTestMap()).Grid.Owner);

        await server.WaitAssertion(() =>
        {
            var (open, bare, kept, cloaked, hidden) = (grids[0], grids[1], grids[2], grids[3], grids[4]);
            foreach (var grid in grids)
            {
                entities.System<MetaDataSystem>().SetEntityName(grid, $"Hull {grid}");
                if (grid != bare)
                    entities.EnsureComponent<WGTradeStationComponent>(grid).Id = grid == hidden ? "NorthPole" : "SomewhereNew";
            }

            var encounter = entities.Spawn(null, MapCoordinates.Nullspace);
            entities.EnsureComponent<WGEncounterComponent>(encounter).Hidden = true;
            entities.EnsureComponent<WGEncounterGridComponent>(kept).Encounter = encounter;
            entities.System<SharedShuttleSystem>().AddIFFFlag(cloaked, IFFFlags.Hide);

            foreach (var isAdmin in new[] { false, true })
            {
                var listed = orbit.BuildTargets(EntityUid.Invalid, isAdmin).Select(target => target.Entity).ToHashSet();
                foreach (var grid in grids)
                {
                    var expected = grid == open || isAdmin && grid != bare;
                    Assert.That(listed.Contains(entities.GetNetEntity(grid)), Is.EqualTo(expected), $"The list, grid {grids.IndexOf(grid)}, admin {isAdmin}.");
                    Assert.That(orbit.BuildTarget(grid, isAdmin) != null, Is.EqualTo(expected), $"The answer, grid {grids.IndexOf(grid)}, admin {isAdmin}.");
                }
            }

            entities.RemoveComponent<WGEncounterGridComponent>(kept);
            entities.DeleteEntity(encounter);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every station a section names exists, and every kind of place has one section.</summary>
    [Test]
    public async Task SectionsNameRealPlaces()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var prototypes = server.ProtoMan;
            var sections = prototypes.EnumeratePrototypes<WGGhostPlacesPrototype>().ToList();
            Assert.Multiple(() =>
            {
                foreach (var id in sections.SelectMany(section => section.Stations.Concat(section.Companies.Keys)))
                    Assert.That(prototypes.HasIndex<PointOfInterestPrototype>(id) || prototypes.HasIndex<GameMapPrototype>(id), Is.True, $"There is no {id}.");

                foreach (var company in sections.SelectMany(section => section.Companies.Values))
                    Assert.That(prototypes.HasIndex<CompanyPrototype>(company), Is.True, $"There is no company {company}.");

                foreach (var kind in Enum.GetValues<WGGhostPlaceKind>())
                    Assert.That(sections.Count(section => section.Kind == kind), Is.EqualTo(1), $"{kind} needs one section.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
