using Content.Client._WG.PowderToy.Engine;
using NUnit.Framework;

namespace Content.Tests._WG.PowderToy;

/// <summary>
/// The port skips work whose result it already knows. The checksums come from the port before it did, so each shortcut
/// has to end in the same state and the same picture as doing all the work.
/// </summary>
[TestFixture]
[TestOf(typeof(PowderSimulation))]
public sealed class PowderShortcutTest
{
    /// <summary>Level Water, in still, falling and mixed liquids with pistons, warp and a wall in them.</summary>
    [Test]
    [TestCase(0, 0xcc445b7a52c50236UL)]
    [TestCase(1, 0x22405260ffde115aUL)]
    [TestCase(2, 0xdaa73a8dff70b3d9UL)]
    [TestCase(3, 0x89281e09c0e42284UL)]
    public void LevelWaterIsUnchanged(int scene, ulong checksum)
    {
        var sim = MakeEmpty();
        sim.WaterEqualTest = true;
        Fill(sim, 98, 120, 99, 330, Pt.DMND);
        Fill(sim, 400, 120, 401, 330, Pt.DMND);
        Fill(sim, 98, 330, 401, 331, Pt.DMND);
        Fill(sim, 100, 140, 399, 329, Pt.WATR);
        switch (scene)
        {
            case 1:
                Fill(sim, 200, 90, 203, 300, Pt.NONE);
                Fill(sim, 200, 90, 203, 300, Pt.DMND);
                Fill(sim, 100, 140, 199, 220, Pt.NONE);
                break;
            case 2:
                Fill(sim, 100, 120, 399, 139, Pt.OIL);
                Fill(sim, 120, 60, 380, 80, Pt.SAND);
                Fill(sim, 150, 200, 170, 220, Pt.WARP);
                break;
            case 3:
                Fill(sim, 100, 140, 219, 329, Pt.NONE);
                Fill(sim, 216, 140, 219, 329, Pt.DMND);
                Fill(sim, 250, 250, 290, 254, Pt.PSTN);
                Fill(sim, 245, 250, 249, 254, Pt.PSCN);
                for (var c = 70; c < 80; c++)
                {
                    sim.Walls[35 * PowderConfig.XCells + c] = PowderWall.Solid;
                }

                break;
        }

        Run(sim, 24, i =>
        {
            if (scene == 3 && i % 8 == 0)
                Fill(sim, 245, 250, 249, 254, Pt.SPRK);
        });
        Assert.That(sim.Checksum(), Is.EqualTo(checksum));
    }

    /// <summary>
    /// In a large pool with walls in it, Level Water stops counting the gaps inside walls after a while. That changes
    /// which random numbers are drawn, but water has to level out as fast as before.
    /// </summary>
    [Test]
    public void WalledPoolStillLevels()
    {
        var sim = MakeEmpty();
        sim.WaterEqualTest = true;
        Fill(sim, 58, 60, 59, 340, Pt.DMND);
        Fill(sim, 300, 60, 303, 300, Pt.DMND);
        Fill(sim, 540, 60, 541, 340, Pt.DMND);
        Fill(sim, 58, 340, 541, 341, Pt.DMND);
        for (var c = 20; c < 130; c += 3)
        {
            sim.Walls[80 * PowderConfig.XCells + c] = PowderWall.Solid;
        }

        Fill(sim, 60, 100, 299, 339, Pt.WATR);
        Fill(sim, 304, 300, 539, 339, Pt.WATR);
        Fill(sim, 300, 301, 303, 339, Pt.WATR);
        Run(sim, 60);

        var crossed = 0;
        foreach (var part in sim.Parts)
        {
            if (part.Type == Pt.WATR && part.X > 303)
                crossed++;
        }

        // It was 11263 before there was a limit.
        Assert.That(crossed, Is.EqualTo(11263).Within(200));
    }

    /// <summary>Many kinds of Game of Life beside each other, over the edges of the screen and under stasis walls.</summary>
    [Test]
    [TestCase(1, 0xf410be5aea6fd570UL)]
    [TestCase(2, 0x530ee710c66da8e9UL)]
    [TestCase(PowderConfig.GolCount, 0x284237c1d1f4cd30UL)]
    public void LifeIsUnchanged(int kinds, ulong checksum)
    {
        var sim = MakeEmpty();
        sim.SetEdgeMode(2);
        for (var y = PowderConfig.Cell; y < PowderConfig.YRes - PowderConfig.Cell; y++)
        {
            for (var x = PowderConfig.Cell; x < PowderConfig.XRes - PowderConfig.Cell; x++)
            {
                if (sim.Random.Chance(1, 3))
                    sim.CreatePart(-1, x, y, Pt.LIFE, sim.Random.Between(0, kinds - 1));
                else if (sim.Random.Chance(1, 60))
                    sim.CreatePart(-1, x, y, Pt.DMND);
            }
        }

        for (var c = 30; c < 60; c++)
        {
            sim.Walls[40 * PowderConfig.XCells + c] = PowderWall.Stasis;
        }

        Run(sim, 40);
        Assert.That(sim.Checksum(), Is.EqualTo(checksum));
    }

    /// <summary>Liquids that look for a gap along each direction of gravity, with Newtonian gravity on.</summary>
    [Test]
    [TestCase(0, 0xa49cecdb7465746bUL)]
    [TestCase(1, 0x0adeea0f19b43b38UL)]
    [TestCase(2, 0xfa6828c2c528866eUL)]
    [TestCase(3, 0x396343fc2140f803UL)]
    public void LiquidsUnderGravityAreUnchanged(int mode, ulong checksum)
    {
        var sim = MakeEmpty();
        sim.GravityMode = mode;
        sim.CustomGravityX = 0.4f;
        sim.CustomGravityY = 0.7f;
        sim.SetNewtonianGravity(true);
        Fill(sim, 150, 150, 350, 300, Pt.WATR);
        Fill(sim, 200, 100, 300, 140, Pt.OIL);
        Fill(sim, 400, 100, 408, 108, Pt.NBHL);
        Run(sim, 30);
        Assert.That(sim.Checksum(), Is.EqualTo(checksum));
    }

    /// <summary>Six frames in a row of the views that blend the most.</summary>
    [Test]
    [TestCase(PowderView.Fire, 0xca079b8a1af940c9UL)]
    [TestCase(PowderView.Blob, 0x2591423042a09730UL)]
    [TestCase(PowderView.Fancy, 0x3d473ecb054552cfUL)]
    [TestCase(PowderView.Heat, 0xf32cf6b451c95355UL)]
    [TestCase(PowderView.Persistent, 0x4b20956c7f71fa6eUL)]
    public void PicturesAreUnchanged(PowderView view, ulong checksum)
    {
        var sim = new PowderSimulation();
        PowderScenes.LoadEverything(sim, 1);
        var renderer = new PowderRenderer { View = view };
        var hash = 14695981039346656037UL;
        Run(sim, 6, _ =>
        {
            renderer.Render(sim);
            foreach (var pixel in renderer.Pixels)
            {
                hash = (hash ^ pixel.PackedValue) * 1099511628211UL;
            }
        });
        Assert.That(hash, Is.EqualTo(checksum));
    }

    private static PowderSimulation MakeEmpty()
    {
        var sim = new PowderSimulation();
        sim.SetEdgeMode(1);
        sim.Random.Seed(1234);
        return sim;
    }

    private static void Fill(PowderSimulation sim, int left, int top, int right, int bottom, int type)
    {
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                if (type != Pt.NONE)
                    sim.CreatePart(-1, x, y, type);
                else if (sim.Map[y * PowderConfig.XRes + x] is var entry and not 0)
                    sim.KillPart(PowderConfig.Id(entry));
            }
        }
    }

    private static void Run(PowderSimulation sim, int ticks, System.Action<int> each = null)
    {
        for (var i = 0; i < ticks; i++)
        {
            each?.Invoke(i);
            sim.Tick();
        }
    }
}