#nullable enable
using Content.Server._WG.Numob;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// The group registry: two mobs of one faction on one grid share a group and a squad, and a mob whose faction changes
/// moves to its new group's squad once the registry looks again.
/// </summary>
[TestFixture]
[TestOf(typeof(MobGroupSystem))]
public sealed class NumobGroupTest
{
    [Test]
    public async Task FactionChangeMovesGroupTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid first = default, second = default;
        MobGroupKey key = default;

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 10, 10);
            first = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 1, 1));
            second = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 3, 1));
            var groups = entMan.System<MobGroupSystem>();
            Assert.That(groups.TryGetKey(first, out key), Is.True, "a mercenary is in no group");
            Assert.That(groups.TryGetKey(second, out var other), Is.True);
            Assert.That(other, Is.EqualTo(key), "two mercenaries on one grid are in different groups");
            Assert.That(key.Grid, Is.EqualTo(map.Grid.Owner), "the group is not the grid the mobs serve");
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            var squads = entMan.System<MobSquadSystem>();
            Assert.That(squads.TryGetGroup(first, out var squad), Is.True, "the mercenary joined no squad");
            Assert.That(squad!.Members, Does.Contain(second), "one group's mobs side by side are in different squads");

            var factions = entMan.System<NpcFactionSystem>();
            factions.ClearFactions(second);
            factions.AddFaction(second, "Syndicate");
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            var groups = entMan.System<MobGroupSystem>();
            var squads = entMan.System<MobSquadSystem>();
            Assert.That(groups.TryGetKey(second, out var moved), Is.True);
            Assert.That(moved, Is.Not.EqualTo(key), "the registry kept the old faction's group");
            Assert.That(moved.Name, Is.EqualTo("Syndicate"));
            Assert.That(groups.Members(key), Does.Not.Contain(second), "the old group still lists the mob");
            Assert.That(squads.TryGetGroup(first, out var old), Is.True);
            Assert.That(old!.Members, Does.Not.Contain(second), "the mob stayed in its old faction's squad");
            Assert.That(squads.TryGetGroup(second, out var fresh), Is.True, "the mob joined no squad of its new group");
            Assert.That(fresh!.Key, Is.EqualTo(moved));
        });

        await pair.CleanReturnAsync();
    }
}
