using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>Fixed scenes for measuring speed and comparing with the original game.</summary>
public static class PowderScenes
{
    /// <summary>What fills a scene, and how many of every 100 pixels it covers.</summary>
    public static readonly (string Name, int Percent, int[] Types)[] All =
    {
        ("water", 50, new[] { Pt.WATR }),
        ("sand", 50, new[] { Pt.SAND }),
        ("fire", 60, new[] { Pt.WOOD, Pt.OIL, Pt.GAS, Pt.FIRE }),
        ("mixed", 60, new[]
        {
            Pt.DUST, Pt.SAND, Pt.STNE, Pt.SALT, Pt.SNOW, Pt.WATR, Pt.DSTW, Pt.OIL, Pt.LAVA, Pt.GAS, Pt.WTRV,
            Pt.FIRE, Pt.PLSM, Pt.ICEI, Pt.GLAS, Pt.WOOD, Pt.METL, Pt.DMND,
        }),
        ("full", 100, new[]
        {
            Pt.DUST, Pt.SAND, Pt.STNE, Pt.SALT, Pt.SNOW, Pt.WATR, Pt.DSTW, Pt.OIL, Pt.LAVA, Pt.GAS, Pt.WTRV,
            Pt.FIRE, Pt.PLSM, Pt.ICEI, Pt.GLAS, Pt.WOOD, Pt.METL, Pt.DMND,
        }),
        ("light", 15, new[] { Pt.SAND, Pt.WATR, Pt.OIL, Pt.WOOD, Pt.GAS, Pt.METL }),
    };

    /// <summary>Fills the screen with a scene, the same way every time.</summary>
    public static void Load(PowderSimulation sim, int scene)
    {
        var (_, percent, types) = All[scene];
        sim.Clear();
        sim.SetEdgeMode(EdgeSolid);
        sim.AmbientHeat = true;
        sim.Random.Seed(1234);

        var state = 12345u;

        int Roll(int sides)
        {
            state = state * 1103515245 + 12345;
            return (int) ((state >> 16 & 0x7FFF) % (uint) sides);
        }

        for (var y = Cell; y < YRes - Cell; y++)
        {
            for (var x = Cell; x < XRes - Cell; x++)
            {
                var type = types[Roll(types.Length)];
                if (Roll(100) < percent)
                    sim.CreatePart(-1, x, y, type);
            }
        }
    }

    /// <summary>
    /// Mixes every element with sparks, walls, random temperatures and speeds. The variant picks the edge mode, the
    /// direction of gravity and whether water levels out.
    /// </summary>
    public static void LoadEverything(PowderSimulation sim, int variant)
    {
        sim.Clear();
        sim.SetEdgeMode(variant % 3);
        sim.GravityMode = variant % 4;
        sim.CustomGravityX = 0.6f;
        sim.CustomGravityY = -0.5f;
        sim.AmbientHeat = true;
        sim.WaterEqualTest = variant % 2 != 0;
        sim.PrettyPowder = variant % 2 != 0;
        sim.Random.Seed((uint) (1234 + variant));

        var state = (uint) (variant * 104729 + 77);

        int Roll(int sides)
        {
            state = state * 1103515245 + 12345;
            return (int) ((state >> 16 & 0x7FFF) % (uint) sides);
        }

        for (var i = 0; i < 60; i++)
        {
            var wall = Roll(PowderWall.Count);
            var x = 10 + Roll(120);
            var y = 10 + Roll(70);
            if (wall is 0 or 17)
                continue;

            for (var k = 0; k < 6; k++)
            {
                var c = (y + (i % 2 == 0 ? k : 0)) * XCells + x + (i % 2 == 0 ? 0 : k);
                sim.Walls[c] = (byte) wall;
                if (Roll(3) == 0)
                    sim.WallPower[c] = 16;
            }
        }

        for (var y = 40; y < YRes - 40; y++)
        {
            for (var x = 40; x < XRes - 40; x++)
            {
                var type = Roll(200);
                var fill = Roll(100) < 35;
                if (fill && sim.IsElement(type))
                    sim.CreatePart(-1, x, y, type, type == Pt.LIFE ? Roll(GolCount) : 0);
            }
        }

        for (var i = 0; i < sim.Active; i++)
        {
            ref var part = ref sim.Parts[i];
            if (part.Type == 0)
                continue;

            if (Roll(4) == 0)
                part.Temp = Roll(3000);

            if (sim.Elements[part.Type].CtypeDraw != null)
            {
                var ctype = Roll(200);
                if (sim.IsElement(ctype))
                    part.Ctype = ctype;
            }

            if (Roll(10) == 0)
            {
                part.Vx = Roll(21) - 10;
                part.Vy = Roll(21) - 10;
            }

            if (Roll(12) == 0)
                sim.CreatePart(-1, (int) (part.X + 0.5f), (int) (part.Y + 0.5f), Pt.SPRK);
        }
    }
}
