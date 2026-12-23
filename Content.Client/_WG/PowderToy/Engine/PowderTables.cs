// Ported from The Powder Toy (GPL-3.0), src/simulation: PIPE.h, PLNT.h, PRTI.h, orbitalparts.h and SimulationData.cpp.
// See LICENSE.txt.

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>Constants and tables that several elements share.</summary>
public static class PowderTables
{
    // Bits of a pipe's tmp: 0x100 is a pipe one pixel wide, 0x200 and 0x1C00 its direction forwards, 0x2000 and
    // 0x1C000 its direction in reverse.
    public const int PflagCanConduct = 0x00000001;
    public const int PflagParticleDeco = 0x00000002;
    public const int PflagNormalspeed = 0x00010000;
    public const int PflagInitializing = 0x00020000;
    public const int PflagColorRed = 0x00040000;
    public const int PflagColorGreen = 0x00080000;
    public const int PflagColorBlue = 0x000C0000;
    public const int PflagColors = 0x000C0000;

    // Where a growing plant keeps its genes in ctype.
    public const int PlntPhase = 1;
    public const int PlntDir = 3;
    public const int PlntColour = 6;
    public const int PlntLife = 12;
    public const int PlntTotalTmp = 15;

    /// <summary>The eight neighbours of a pipe.</summary>
    public static readonly Vec2i[] PipeOffsets =
    {
        new(-1, -1), new(-1, 0), new(-1, 1), new(0, -1), new(0, 1), new(1, -1), new(1, 0), new(1, 1),
    };

    /// <summary>The eight directions counterclockwise from the top.</summary>
    public static readonly Vec2i[] Directions =
    {
        new(0, -1), new(-1, -1), new(-1, 0), new(-1, 1), new(0, 1), new(1, 1), new(1, 0), new(1, -1),
    };

    public static readonly int[] PortalX = { -1, 0, 1, 1, 1, 0, -1, -1 };
    public static readonly int[] PortalY = { -1, -1, -1, 0, 1, 1, 1, 0 };

    /// <summary>
    /// Built-in Game of Life rules. Bits 0 to 8 say with how many neighbours a cell stays, 9 to 16 with how many (from
    /// 1) one is born, and 17 to 20 how many states it has beyond two.
    /// </summary>
    public static readonly (string Name, int Rule, uint Colour, uint Colour2)[] GolRules =
    {
        ("GOL", 0x0080C, 0x0CAC00, 0x0CAC00),
        ("HLIF", 0x0480C, 0xFF0000, 0xFF0000),
        ("ASIM", 0x038F0, 0x0000FF, 0x0000FF),
        ("2X2", 0x04826, 0xFFFF00, 0xFFFF00),
        ("DANI", 0x1C9D8, 0x00FFFF, 0x00FFFF),
        ("AMOE", 0x0A92A, 0xFF00FF, 0xFF00FF),
        ("MOVE", 0x14834, 0xFFFFFF, 0xFFFFFF),
        ("PGOL", 0x0A90C, 0xE05010, 0xE05010),
        ("DMOE", 0x1E9E0, 0x500000, 0x500000),
        ("3-4", 0x01818, 0x500050, 0x500050),
        ("LLIF", 0x03820, 0x505050, 0x505050),
        ("STAN", 0x1C9EC, 0x5000FF, 0x5000FF),
        ("SEED", 0x00400, 0xFBEC7D, 0xFBEC7D),
        ("MAZE", 0x0083E, 0xA8E4A0, 0xA8E4A0),
        ("COAG", 0x189EC, 0x9ACD32, 0x9ACD32),
        ("WALL", 0x1F03C, 0x0047AB, 0x0047AB),
        ("GNAR", 0x00202, 0xE5B73B, 0xE5B73B),
        ("REPL", 0x0AAAA, 0x259588, 0x259588),
        ("MYST", 0x139E1, 0x0C3C00, 0x0C3C00),
        ("LOTE", 0x48938, 0xFF0000, 0xFFFF00),
        ("FRG2", 0x20816, 0x006432, 0x00FF5A),
        ("STAR", 0x98478, 0x000040, 0x0000E6),
        ("FROG", 0x21806, 0x006400, 0x00FF00),
        ("BRAN", 0x25440, 0xFFFF00, 0x969600),
    };

    /// <summary>Each wall's colour, its glow when powered, and the pattern it is drawn in.</summary>
    public static readonly (uint Colour, uint Glow, int Style)[] WallLooks =
    {
        (0x808080, 0x000000, 0),
        (0xC0C0C0, 0x101010, 0),
        (0x808080, 0x808080, 0),
        (0xFF8080, 0xFF2008, 1),
        (0x808080, 0x000000, 0),
        (0x8080FF, 0x000000, 1),
        (0xC0C0C0, 0x101010, 2),
        (0x808080, 0x000000, 1),
        (0x808080, 0x000000, 3),
        (0x3C3C3C, 0x000000, 1),
        (0x575757, 0x000000, 1),
        (0xFFFF22, 0x101010, 2),
        (0x242424, 0x101010, 0),
        (0x579777, 0x000000, 1),
        (0xFFEE00, 0xAA9900, 4),
        (0xFFAA00, 0xAA5500, 4),
        (0xDCDCDC, 0x000000, 1),
        (0x808080, 0x000000, 0),
        (0x800080, 0x000000, 0),
    };

    /// <summary>Unpacks the distances and angles of the four sparks around a portal.</summary>
    public static void GetOrbits(int block1, int block2, int[] distances, int[] angles)
    {
        for (var i = 0; i < 4; i++)
        {
            distances[i] = block1 >> i * 8 & 0xFF;
            angles[i] = block2 >> i * 8 & 0xFF;
        }
    }

    public static void SetOrbits(ref int block1, ref int block2, int[] distances, int[] angles)
    {
        block1 = 0;
        block2 = 0;
        for (var i = 0; i < 4; i++)
        {
            block1 |= (distances[i] & 0xFF) << i * 8;
            block2 |= (angles[i] & 0xFF) << i * 8;
        }
    }
}
