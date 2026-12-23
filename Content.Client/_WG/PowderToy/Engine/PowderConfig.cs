// Ported from The Powder Toy (GPL-3.0), src/SimulationConfig.h, ElementDefs.h, SimulationData.h and Misc.h.
// See LICENSE.txt.

using System.Runtime.CompilerServices;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>Sizes, limits and small helpers shared by the simulation.</summary>
public static class PowderConfig
{
    /// <summary>Pixels per cell of the air and wall maps.</summary>
    public const int Cell = 4;
    public const int CellShift = 2;
    public const int XCells = 153;
    public const int YCells = 96;
    public const int CellCount = XCells * YCells;
    public const int XRes = XCells * Cell;
    public const int YRes = YCells * Cell;
    public const int MaxParticles = XRes * YRes;

    public const int MapBits = 9;
    public const int MapMask = (1 << MapBits) - 1;
    public const int ElementCount = 1 << MapBits;

    public const int MoveStep = Cell / 2;
    public const float Cfds = 4.0f / Cell;
    public const float MaxVelocity = 1e4f;

    public const float MaxTemp = 9999;
    public const float MinTemp = 0;
    public const float RoomTemp = 22;
    public const float MaxPressure = 256.0f;
    public const float MinPressure = -256.0f;

    public const float NoLowPressure = MinPressure - 1;
    public const float NoHighPressure = MaxPressure + 1;
    public const float NoLowTemp = MinTemp - 1;
    public const float NoHighTemp = MaxTemp + 1;

    /// <summary>No transition. Transitioning to element 0 kills the particle.</summary>
    public const int NoTransition = -1;

    /// <summary>The transition needs code of its own.</summary>
    public const int SpecialTransition = ElementCount;

    public const int FlagStagnant = 0x1;

    /// <summary>A photon stays put for one tick.</summary>
    public const int FlagSkipmove = 0x2;

    // Older saves use this bit for several things.
    public const int FlagMovable = 0x8;
    public const int FlagPhotdeco = 0x8;
    public const int FlagOldstkm = 0x8;

    public const int XCentre = XRes / 2;
    public const int YCentre = YRes / 2;
    public const float GravityStrength = 0.667300f;

    /// <summary>Wireless and portal channels, one for every 100 degrees.</summary>
    public const int Channels = (int) (MaxTemp - 73) / 100 + 2;

    public const int MaxFighters = 100;

    /// <summary>Built-in Game of Life rules.</summary>
    public const int GolCount = 24;

    // How photons find a surface's direction and bend through glass.
    public const int SurfRange = 10;
    public const int NormalMinEst = 3;
    public const int NormalInterp = 20;
    public const int NormalFrac = 16;
    public const uint Refract = 0x80000000;
    public const float GlassIor = 1.9f;
    public const float GlassDisp = 0.07f;

    // Particle fields, as bits of PowderElement.CarriesTypeIn.
    public const int FieldLife = 1;
    public const int FieldCtype = 2;
    public const int FieldTmp = 9;
    public const int FieldTmp2 = 10;
    public const int FieldTmp3 = 11;
    public const int FieldTmp4 = 12;

    public const int EdgeVoid = 0;
    public const int EdgeSolid = 1;
    public const int EdgeLoop = 2;

    public const int GravVertical = 0;
    public const int GravOff = 1;
    public const int GravRadial = 2;
    public const int GravCustom = 3;

    /// <summary>The element number in a particle map entry.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Typ(int r) => r & MapMask;

    /// <summary>The particle index in a particle map entry.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Id(int r) => r >> MapBits;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MapEntry(int id, int type) => (id << MapBits) | (type & MapMask);

    public static int MapId(int id) => id << MapBits;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool InBounds(int x, int y) => (uint) x < XRes && (uint) y < YRes;

    public static bool InCellBounds(int x, int y) => (uint) x < XCells && (uint) y < YCells;

    /// <summary>Clamps, turning NaN and infinities into the minimum.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Restrict(float value, float min, float max)
    {
        if (!float.IsFinite(value) || value < min)
            return min;

        return value > max ? max : value;
    }
}

/// <summary>Element property flags.</summary>
public static class Props
{
    public const uint Powder = 0x1;
    public const uint Liquid = 0x2;
    public const uint Solid = 0x4;
    public const uint Gas = 0x8;
    public const uint Energy = 0x10;
    public const uint Conducts = 0x20;
    public const uint PhotonPass = 0x40;
    public const uint NeutronPenetrate = 0x80;
    public const uint NeutronAbsorb = 0x100;
    public const uint NeutronPass = 0x200;
    public const uint Deadly = 0x400;
    public const uint HotGlow = 0x800;
    public const uint Life = 0x1000;
    public const uint Radioactive = 0x2000;
    public const uint LifeDec = 0x4000;
    public const uint LifeKill = 0x8000;
    public const uint LifeKillDec = 0x10000;
    public const uint SparkSettle = 0x20000;
    public const uint NoAmbientHeat = 0x40000;
    public const uint NoCtypeDraw = 0x100000;
}

/// <summary>Wall types.</summary>
public static class PowderWall
{
    public const byte None = 0;
    public const byte Conductive = 1;
    public const byte Electric = 2;
    public const byte Detect = 3;
    public const byte Stream = 4;
    public const byte Fan = 5;
    public const byte AllowLiquid = 6;
    public const byte DestroyAll = 7;
    public const byte Solid = 8;
    public const byte AllowAir = 9;
    public const byte AllowPowder = 10;
    public const byte AllowAllElectric = 11;
    public const byte ElectricHole = 12;
    public const byte AllowGas = 13;
    public const byte Gravity = 14;
    public const byte AllowEnergy = 15;
    public const byte BlockAir = 16;
    public const byte Stasis = 18;
    public const int Count = 19;
}

/// <summary>Element menu sections, in the original's order.</summary>
public enum PowderMenu : byte
{
    Wall,
    Elec,
    Powered,
    Sensor,
    Force,
    Explosive,
    Gas,
    Liquid,
    Powders,
    Solids,
    Nuclear,
    Special,
    Life,
    Tool,
}
