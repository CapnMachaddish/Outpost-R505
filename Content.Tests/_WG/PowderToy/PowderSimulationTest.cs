using System;
using System.Linq;
using Content.Client._WG.PowderToy.Engine;
using Content.Shared._WG.PowderToy;
using NUnit.Framework;

namespace Content.Tests._WG.PowderToy;

/// <summary>
/// Checks the port against the original game at commit b3e723a7. The checksums come from the original itself, compiled
/// without fast-math and with function arguments worked out from left to right, an order C++ leaves open.
/// </summary>
[TestFixture]
[TestOf(typeof(PowderSimulation))]
public sealed class PowderSimulationTest
{
    /// <summary>After 20 ticks, every particle and all the air must match the original bit for bit.</summary>
    [Test]
    [TestCase(0, 113608, 0xca6c6c78bc48cfabUL)]
    [TestCase(1, 113608, 0x0f41e98fe379d792UL)]
    [TestCase(2, 136438, 0x10676546f5949671UL)]
    [TestCase(3, 106824, 0x41551ed763417d7dUL)]
    [TestCase(4, 172653, 0xefab3922e46517caUL)]
    [TestCase(5, 33982, 0x6829f0fa611493daUL)]
    public void SceneMatchesOriginal(int scene, int particles, ulong checksum)
    {
        var sim = new PowderSimulation();
        PowderScenes.Load(sim, scene);
        Run(sim, 20);
        AssertState(sim, particles, checksum);
    }

    /// <summary>All 194 elements at once, with sparks and walls, under each edge mode and direction of gravity.</summary>
    [Test]
    [TestCase(0, 69746, 0x81cf79435698b564UL)]
    [TestCase(1, 67503, 0x94dde0b93310999eUL)]
    [TestCase(2, 70647, 0x4a6adf5a156d8e45UL)]
    [TestCase(3, 70169, 0xc70a21a142c65539UL)]
    [TestCase(4, 72718, 0x0b6fdde92bc02defUL)]
    [TestCase(5, 73699, 0xd9decd5da8ad3fe9UL)]
    public void EverythingMatchesOriginal(int variant, int particles, ulong checksum)
    {
        var sim = new PowderSimulation();
        PowderScenes.LoadEverything(sim, variant);
        Run(sim, 30);
        AssertState(sim, particles, checksum);
    }

    /// <summary>Gravity between masses must match adding up every pull by hand.</summary>
    [Test]
    public void NewtonianGravityMatchesDirectSum()
    {
        var masses = new[] { (0, 0, 30f), (152, 95, 30f), (70, 40, -12f), (71, 40, 20f), (20, 90, 5f) };
        var mass = new float[PowderConfig.CellCount];
        foreach (var (x, y, m) in masses)
        {
            mass[y * PowderConfig.XCells + x] = m;
        }

        var forceX = new float[PowderConfig.CellCount];
        var forceY = new float[PowderConfig.CellCount];
        var mask = Enumerable.Repeat(true, PowderConfig.CellCount).ToArray();
        var gravity = new PowderGravity();

        // The first call starts the sum and the second takes it.
        gravity.Exchange(ref forceX, ref forceY, ref mass, mask, true);
        gravity.Exchange(ref forceX, ref forceY, ref mass, mask, false);

        var worst = 0.0;
        for (var c = 0; c < PowderConfig.CellCount; c++)
        {
            var x = 0.0;
            var y = 0.0;
            foreach (var (mx, my, m) in masses)
            {
                var dx = c % PowderConfig.XCells - mx;
                var dy = c / PowderConfig.XCells - my;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance == 0)
                    continue;

                x -= PowderConfig.GravityStrength * m * dx / Math.Pow(distance, 3);
                y -= PowderConfig.GravityStrength * m * dy / Math.Pow(distance, 3);
            }

            worst = Math.Max(worst, Math.Max(Math.Abs(x - forceX[c]), Math.Abs(y - forceY[c])));
        }

        Assert.That(worst, Is.LessThan(1e-4));
    }

    /// <summary>Every view draws every element, from a copy as the session does.</summary>
    [Test]
    public void EveryViewDraws([Values] PowderView view)
    {
        var sim = new PowderSimulation();
        PowderScenes.LoadEverything(sim, 0);
        sim.SetNewtonianGravity(true);
        Run(sim, 5);

        var shown = new PowderSimulation();
        shown.CopyForDrawing(sim);
        var renderer = new PowderRenderer { View = view };
        renderer.Render(shown);

        Assert.That(renderer.Pixels.Count(p => p.R + p.G + p.B > 0), Is.GreaterThan(1000));
    }

    /// <summary>A loaded save has the same particles, walls and options, and saves to the same bytes again.</summary>
    [Test]
    [TestCase(3)]
    [TestCase(5)]
    public void SaveRoundTrips(int scene)
    {
        var sim = new PowderSimulation();
        PowderScenes.Load(sim, scene);
        sim.SetNewtonianGravity(true);
        sim.WaterEqualTest = true;
        Run(sim, 10);

        var bytes = PowderSave.Write(sim);
        var save = PowderSave.Read(bytes);
        Assert.That(save, Is.Not.Null);

        var loaded = new PowderSimulation();
        PowderSave.Load(loaded, save!);
        Assert.Multiple(() =>
        {
            Assert.That(PowderGalleryRules.IsSave(bytes) || bytes.Length > PowderGalleryRules.MaxSaveBytes,
                "The server must know the header.");
            Assert.That(CountTypes(loaded), Is.EqualTo(CountTypes(sim)));
            Assert.That(loaded.Walls, Is.EqualTo(sim.Walls));
            Assert.That(loaded.EdgeMode, Is.EqualTo(sim.EdgeMode));
            Assert.That(loaded.AmbientHeat, Is.EqualTo(sim.AmbientHeat));
            Assert.That(loaded.NewtonianGravity, Is.True);
            Assert.That(loaded.WaterEqualTest, Is.True);
            Assert.That(PowderSave.Write(loaded), Is.EqualTo(bytes));
        });
        Run(loaded, 5);
    }

    /// <summary>Soap in a bubble stays linked to its neighbours, whichever slots they load into.</summary>
    [Test]
    public void SaveKeepsBubblesLinked()
    {
        var sim = new PowderSimulation();
        sim.CreatePart(-1, 300, 100, Pt.DUST);
        var right = sim.CreatePart(-1, 210, 200, Pt.SOAP);
        var left = sim.CreatePart(-1, 200, 200, Pt.SOAP);
        sim.Parts[left].Ctype = 2;
        sim.Parts[left].Tmp = right;
        sim.Parts[right].Ctype = 4;
        sim.Parts[right].Tmp2 = left;

        var loaded = new PowderSimulation();
        PowderSave.Load(loaded, PowderSave.Read(PowderSave.Write(sim))!);
        var soap = Enumerable.Range(0, loaded.Active).Where(i => loaded.Parts[i].Type == Pt.SOAP).ToArray();
        Assert.That(soap, Has.Length.EqualTo(2));
        var from = soap.Single(i => (loaded.Parts[i].Ctype & 2) != 0);
        var to = loaded.Parts[from].Tmp;
        Assert.Multiple(() =>
        {
            Assert.That(loaded.Parts[to].X, Is.EqualTo(210));
            Assert.That(loaded.Parts[to].Tmp2, Is.EqualTo(from));
        });
    }

    /// <summary>Saves come from other players, so a damaged or hostile one is refused or runs, and never throws.</summary>
    [Test]
    public void DamagedSavesAreSafe()
    {
        var sim = new PowderSimulation();
        PowderScenes.LoadEverything(sim, 0);
        Run(sim, 5);
        var good = PowderSave.Write(sim);
        var random = new Random(5);
        Assert.That(PowderSave.Read(Array.Empty<byte>()), Is.Null);
        Assert.That(PowderSave.Read(good.Take(good.Length / 2).ToArray()), Is.Null);
        for (var n = 0; n < 12; n++)
        {
            var save = PowderSave.Read(good)!;
            for (var i = 0; i < save.Parts.Length; i += 1 + random.Next(4))
            {
                save.Parts[i].Type = random.Next(-5, 600);
                save.Parts[i].Ctype = random.Next(int.MinValue, int.MaxValue);
                save.Parts[i].Tmp = random.Next(-600, 600);
                save.Parts[i].Tmp2 = random.Next(int.MinValue, int.MaxValue);
                save.Parts[i].Life = random.Next(-600, 600);
                save.Parts[i].Tmp3 = random.Next(-600, 600);
                save.Parts[i].Tmp4 = random.Next(int.MinValue, int.MaxValue);
                save.Parts[i].Flags = random.Next(16);
            }

            for (var c = random.Next(3); c < save.Walls.Length; c += 1 + random.Next(4))
            {
                save.Walls[c] = random.Next(2) == 0 ? PowderWall.Conductive : (byte) random.Next(PowderWall.Count);
                save.WallPower[c] = (byte) random.Next(17);
            }

            Assert.DoesNotThrow(() =>
            {
                var loaded = new PowderSimulation();
                PowderSave.Load(loaded, save);
                Run(loaded, 5);
            });

            var damaged = (byte[]) good.Clone();
            damaged[random.Next(5, damaged.Length)] ^= 0x55;
            Assert.DoesNotThrow(() =>
            {
                if (PowderSave.Read(damaged) is not { } read)
                    return;

                var loaded = new PowderSimulation();
                PowderSave.Load(loaded, read);
                Run(loaded, 3);
            });
        }
    }

    /// <summary>Powering a wall along the top edge must not look above the screen.</summary>
    [Test]
    public void PoweringTheTopWallIsSafe()
    {
        var sim = new PowderSimulation();
        for (var x = 10; x <= 20; x++)
        {
            sim.Walls[x] = PowderWall.Conductive;
        }

        sim.Walls[PowderConfig.XCells + 15] = PowderWall.Conductive;
        Assert.DoesNotThrow(() => sim.SetEmap(12, 0));
        Assert.That(sim.WallPower[PowderConfig.XCells + 15], Is.EqualTo(16), "The wall below must be powered too.");
    }

    /// <summary>A fighter from a pipe or a store can carry a number that is no fighter's place.</summary>
    [Test]
    public void FighterWithABadNumberIsSafe([Values(200, 100, -1, int.MaxValue)] int number)
    {
        var sim = new PowderSimulation();
        var i = sim.CreatePart(-1, 300, 200, Pt.FIGH);
        sim.Parts[i].Tmp = number;
        Assert.DoesNotThrow(() => Run(sim, 3));
        Assert.That(sim.Parts[i].Type, Is.Not.EqualTo(Pt.FIGH));
    }

    /// <summary>Odds worked out from a hostile save can come to one in nothing.</summary>
    [Test]
    public void SpongeWithNoOddsIsSafe()
    {
        var sim = new PowderSimulation();
        var sponge = sim.CreatePart(-1, 300, 200, Pt.SPNG);
        sim.Parts[sponge].Life = -142163420;
        sim.CreatePart(-1, 301, 200, Pt.WATR);
        Assert.DoesNotThrow(() => Run(sim, 3));
    }

    /// <summary>A tick can be cut short, and the game goes on afterwards.</summary>
    [Test]
    public void RunningTickCanBeStopped()
    {
        var sim = new PowderSimulation();
        PowderScenes.Load(sim, 0);
        var before = sim.Parts.Select(p => (p.X, p.Y)).ToArray();
        sim.Stop = true;
        sim.Tick();
        Assert.That(sim.Parts.Select(p => (p.X, p.Y)), Is.EqualTo(before));

        sim.Stop = false;
        PowderScenes.Load(sim, 0);
        Run(sim, 20);
        AssertState(sim, 113608, 0xca6c6c78bc48cfabUL);
    }

    /// <summary>An empty screen is only idle once nothing on it can change any more.</summary>
    [Test]
    public void OnlyAStillScreenIsIdle()
    {
        var sim = new PowderSimulation();
        sim.Tick();
        Assert.That(sim.IsIdle);

        sim.Air.Pressure[5000] = 10;
        sim.Tick();
        Assert.That(sim.IsIdle, Is.False);

        Array.Clear(sim.Air.Pressure);
        Array.Clear(sim.Air.Vx);
        Array.Clear(sim.Air.Vy);
        sim.CreatePart(-1, 300, 200, Pt.DMND);
        sim.Tick();
        Assert.That(sim.IsIdle, Is.False);

        sim.KillPart(PowderConfig.Id(sim.Map[200 * PowderConfig.XRes + 300]));
        sim.Tick();
        Assert.That(sim.IsIdle);
        sim.Walls[5000] = PowderWall.Fan;
        sim.Tick();
        Assert.That(sim.IsIdle, Is.False);
    }

    /// <summary>Glows built up once for several views must look as if each view had built up its own.</summary>
    [Test]
    public void SharedGlowMatchesFullDrawing([Values(PowderView.Fire, PowderView.Blob, PowderView.Fancy)] PowderView view)
    {
        var sim = new PowderSimulation();
        PowderScenes.Load(sim, 2);
        Run(sim, 10);
        var full = new PowderRenderer { View = view };
        var shared = new PowderRenderer { KeepFire = true };
        for (var pass = 0; pass < 7; pass++)
        {
            full.Render(sim);
            shared.Glow(sim, pass == 0);
        }

        full.Render(sim);
        shared.View = view;
        shared.Render(sim);
        Assert.That(shared.Pixels, Is.EqualTo(full.Pixels));
    }

    private static int[] CountTypes(PowderSimulation sim)
    {
        var counts = new int[PowderConfig.ElementCount];
        for (var i = 0; i < sim.Active; i++)
        {
            counts[sim.Parts[i].Type]++;
        }

        counts[0] = 0;
        return counts;
    }

    private static void Run(PowderSimulation sim, int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            sim.Tick();
        }
    }

    private static void AssertState(PowderSimulation sim, int particles, ulong checksum)
    {
        Assert.Multiple(() =>
        {
            Assert.That(sim.ParticleCount, Is.EqualTo(particles));
            Assert.That(sim.Checksum(), Is.EqualTo(checksum));
        });
    }
}
