using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Performance;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>What NPCs find when they look around, from the filed faction members and the remembered empty searches.</summary>
[TestFixture]
[TestOf(typeof(NpcFactionSystem))]
public sealed class WGNpcSearchTest
{
    private const float Range = 10f;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGNpcSearchMember
  components:
  - type: Physics
    bodyType: Dynamic
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
          radius: 0.5
        density: 10
        mask:
        - ItemMask
  - type: NpcFactionMember
    factions:
    - SimpleHostile

- type: utilityQuery
  id: WGNpcSearchCrayons
  query:
  - !type:ComponentQuery
    components:
    - type: Crayon
";

    [Test]
    public async Task FiledMembersAreFoundWhereTheyStand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var factions = server.System<NpcFactionSystem>();
        var lookup = server.System<EntityLookupSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var containers = server.System<SharedContainerSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        EntityUid seeker = default, near = default, edge = default, far = default;

        EntityUid Spawn(float x) => entMan.SpawnAttachedTo("WGNpcSearchMember", new EntityCoordinates(grid, x, 0.5f));

        HashSet<EntityUid> Found()
        {
            var found = new HashSet<Entity<NpcFactionMemberComponent>>();
            factions.WgGetNearbyMembers(seeker, Range, found);
            return found.Select(ent => ent.Owner).ToHashSet();
        }

        // A lookup by component skips one whose middle is out of range while few have it, so look everything up.
        HashSet<EntityUid> Engine() => lookup
            .GetEntitiesInRange(xforms.GetMapCoordinates(seeker), Range)
            .Where(entMan.HasComponent<NpcFactionMemberComponent>)
            .ToHashSet();

        await server.WaitAssertion(() =>
        {
            for (var x = -4; x < 40; x++)
            {
                server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid, new Vector2i(x, 0), map.Tile.Tile);
            }

            seeker = Spawn(0.5f);
            near = Spawn(5.5f);
            // Its middle is out of range and its side in it.
            edge = Spawn(10.8f);
            far = Spawn(20.5f);

            Assert.That(Found(), Is.EquivalentTo(new[] { seeker, near, edge }), "Members aren't found in the tick they appear.");
            Assert.That(Found(), Is.EquivalentTo(Engine()));
        });
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(Found(), Is.EquivalentTo(new[] { seeker, near, edge }));
            xforms.SetCoordinates(far, new EntityCoordinates(grid, 7.5f, 0.5f));
            xforms.SetCoordinates(near, new EntityCoordinates(grid, 30.5f, 0.5f));
            Assert.That(Found(), Does.Not.Contain(near), "One that left is still found.");
        });
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(Found(), Is.EquivalentTo(new[] { seeker, edge, far }), "One that came into range isn't found.");
            Assert.That(Found(), Is.EquivalentTo(Engine()));

            // Shut in a box it is out of sight; in the arms of another member it isn't.
            var box = entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, 3.5f, 0.5f));
            Assert.That(containers.Insert(far, containers.EnsureContainer<Container>(box, "test")));
            Assert.That(Found(), Does.Not.Contain(far), "One shut away is found.");

            containers.Remove(far, containers.GetContainer(box, "test"));
            Assert.That(containers.Insert(far, containers.EnsureContainer<Container>(edge, "test")));
            Assert.That(Found(), Does.Contain(far), "One another member carries isn't found.");

            entMan.DeleteEntity(far);
            Assert.That(Found(), Does.Not.Contain(far));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmptySearchIsPutOffAWhile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var utility = server.System<NPCUtilitySystem>();
        var map = await pair.CreateTestMap();
        var blackboard = new NPCBlackboard();
        EntityUid crayon = default;

        EntityUid Search() => utility.GetEntities(blackboard, "WGNpcSearchCrayons").GetHighest();

        await server.WaitAssertion(() =>
        {
            blackboard.SetValue(NPCBlackboard.Owner, entMan.SpawnAttachedTo(null, map.GridCoords));
            Assert.That(Search(), Is.EqualTo(EntityUid.Invalid));

            crayon = entMan.SpawnAttachedTo("CrayonRed", map.GridCoords);
            Assert.That(Search(), Is.EqualTo(EntityUid.Invalid), "An empty search is repeated at once.");
        });
        await pair.RunTicksSync(45);

        await server.WaitAssertion(() =>
        {
            Assert.That(Search(), Is.EqualTo(crayon), "An empty search is never repeated.");
            Assert.That(Search(), Is.EqualTo(crayon), "A search that finds something is put off.");
            entMan.DeleteEntity(crayon);
            Assert.That(Search(), Is.EqualTo(EntityUid.Invalid));

            server.CfgMan.SetCVar(WGNpcSearchCVars.EmptySearchSeconds, 0f);
            Assert.That(Search(), Is.EqualTo(EntityUid.Invalid));
            crayon = entMan.SpawnAttachedTo("CrayonRed", map.GridCoords);
            Assert.That(Search(), Is.EqualTo(crayon), "With the cvar at 0 a search is put off.");
            server.CfgMan.SetCVar(WGNpcSearchCVars.EmptySearchSeconds, WGNpcSearchCVars.EmptySearchSeconds.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }
}
