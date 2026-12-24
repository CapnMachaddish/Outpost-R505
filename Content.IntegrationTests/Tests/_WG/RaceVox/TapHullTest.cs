#nullable enable
using Content.Server._WG.RaceVox.TapHull;
using Content.Shared.Atmos;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceVox;

/// <summary>A knock tells what is behind a wall, sounds on both sides, and needs a free body straight in front of it.</summary>
[TestFixture]
[TestOf(typeof(WGTapHullSystem))]
public sealed class TapHullTest
{
    [Test]
    public async Task TheEchoTellsAirHeatAndSolid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.AirDeck(pair);

        await server.WaitAssertion(() =>
        {
            var tap = entMan.System<WGTapHullSystem>();
            VoxTestKit.Place(entMan, map, "WallSolid", 2, 1);
            VoxTestKit.Place(entMan, map, "WallSolid", 2, 3);
            VoxTestKit.Place(entMan, map, "WallSolid", 3, 3);
            VoxTestKit.Place(entMan, map, "WallSolid", 7, 1);

            string Behind(int wallX, int wallY)
            {
                var wall = new Vector2i(wallX, wallY);
                return tap.Read(new WGTappedWall((map.Grid.Owner, map.Grid.Comp), wall - new Vector2i(1, 0), wall, wall + new Vector2i(1, 0)));
            }

            var air = Loc.GetString("wg-tap-hull-air");
            Assert.That(Behind(2, 1), Is.EqualTo(air));
            Assert.That(Behind(2, 3), Is.EqualTo(Loc.GetString("wg-tap-hull-solid")));

            VoxTestKit.SetAir(entMan, map, 0f, Atmospherics.MolesCellStandard);
            Assert.That(Behind(2, 1), Is.EqualTo(air), "the echo tells one gas from another");

            VoxTestKit.SetAir(entMan, map, 0f, Atmospherics.MolesCellStandard * 0.3f);
            Assert.That(Behind(2, 1), Is.EqualTo(Loc.GetString("wg-tap-hull-thin")));

            VoxTestKit.SetAir(entMan, map, 0f, Atmospherics.MolesCellStandard, 200f);
            Assert.That(Behind(2, 1), Is.EqualTo(Loc.GetString("wg-tap-hull-cold", ("line", air))));

            VoxTestKit.SetAir(entMan, map, 0f, Atmospherics.MolesCellStandard * 0.6f, 500f);
            Assert.That(Behind(2, 1), Is.EqualTo(Loc.GetString("wg-tap-hull-hot", ("line", air))));

            VoxTestKit.SetAir(entMan, map, 0f, 0f);
            Assert.That(Behind(2, 1), Is.EqualTo(Loc.GetString("wg-tap-hull-no-air")));
            Assert.That(Behind(7, 1), Is.EqualTo(Loc.GetString("wg-tap-hull-space")));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AKnockSoundsOnBothSidesAndNeedsAFreeBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await VoxTestKit.VoxDeck(pair);

        await server.WaitAssertion(() =>
        {
            var tap = entMan.System<WGTapHullSystem>();
            var wall = VoxTestKit.Place(entMan, map, "WallSolid", 2, 1);
            var vox = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 1, 1);
            var crooked = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 1, 2);
            var boxed = VoxTestKit.Place(entMan, map, VoxTestKit.Vox, 2, 2);
            var floor = VoxTestKit.Place(entMan, map, "Table", 1, 0);

            Assert.That(tap.TryTap((crooked, entMan.GetComponent<WGHullTapperComponent>(crooked)), wall), Is.False, "it knocked round a corner");
            Assert.That(tap.TryTap((vox, entMan.GetComponent<WGHullTapperComponent>(vox)), floor), Is.False, "a table counts as a hull");

            var containers = entMan.System<SharedContainerSystem>();
            var crate = VoxTestKit.Place(entMan, map, "Crowbar", 2, 2);
            Assert.That(containers.Insert(boxed, containers.EnsureContainer<Container>(crate, "wg-vox-test")), Is.True);
            Assert.That(tap.TryTap((boxed, entMan.GetComponent<WGHullTapperComponent>(boxed)), wall), Is.False, "it knocked from inside something");

            var sounds = entMan.Count<AudioComponent>();
            Assert.That(tap.TryTap((vox, entMan.GetComponent<WGHullTapperComponent>(vox)), wall), Is.True);
            Assert.That(entMan.Count<AudioComponent>(), Is.EqualTo(sounds + 2), "there should be one knock on each side");
        });
        await pair.CleanReturnAsync();
    }
}
