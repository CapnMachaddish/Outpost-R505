// Ported from The Powder Toy (GPL-3.0), src/simulation/Particle.h, Element.h and ElementGraphics.h. See LICENSE.txt.

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>One particle. A free slot has type 0 and keeps the next free slot in <see cref="Life"/>.</summary>
public struct Particle
{
    public int Type;
    public int Life;
    public int Ctype;
    public float X;
    public float Y;
    public float Vx;
    public float Vy;
    public float Temp;
    public int Tmp3;
    public int Tmp4;
    public int Flags;
    public int Tmp;
    public int Tmp2;

    /// <summary>Paint over the particle: alpha, red, green, blue.</summary>
    public uint Dcolour;
}

/// <summary>How one particle is drawn; an element's draw function adjusts it.</summary>
public struct ParticleLook
{
    public uint Mode;
    public int Alpha;
    public int Red;
    public int Green;
    public int Blue;
    public int FireAlpha;
    public int FireRed;
    public int FireGreen;
    public int FireBlue;
}

/// <summary>Pixel modes of <see cref="ParticleLook"/>.</summary>
public static class PixelMode
{
    public const uint All = 0xFFF;
    public const uint None = 0x0;
    public const uint Flat = 0x1;
    public const uint Blob = 0x2;
    public const uint Blur = 0x4;
    public const uint Glow = 0x8;
    public const uint Spark = 0x10;
    public const uint Flare = 0x20;
    public const uint Lflare = 0x40;
    public const uint Add = 0x80;
    public const uint Blend = 0x100;
    public const uint Stickman = 0x200;
    public const uint NoDecoration = 0x1000;
    public const uint DecorateFire = 0x2000;
    public const uint Fire = 0xFF0000;
    public const uint FireAdd = 0x10000;
    public const uint FireBlend = 0x20000;
    public const uint FireSpark = 0x40000;
    public const uint GravityIn = 0x1000000;
    public const uint GravityOut = 0x2000000;
    public const uint Lines = 0x4000000;
    public const uint DebugLines = 0x8000000;

    /// <summary>What the original draws by default: flat pixels, fire and effects, without blur and glow.</summary>
    public const uint Default = Flat | Add | Blend | FireAdd | FireBlend | NoDecoration | DecorateFire | 0xC000 |
                                Stickman | Spark | Flare | Lflare | 0xFF000000;
}

/// <summary>Runs for each particle every tick. Returns true if the particle is gone or must not move.</summary>
public delegate bool ParticleUpdate(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt);

public delegate void ParticleDraw(PowderRenderer ren, ref Particle particle, int nx, int ny, ref ParticleLook look);

public delegate void ParticleCreate(PowderSimulation sim, int i, int x, int y, int t, int v);

public delegate bool ParticleCreateAllowed(PowderSimulation sim, int i, int x, int y, int t);

public delegate void ParticleChangeType(PowderSimulation sim, int i, int x, int y, int from, int to);

/// <summary>Runs when another element is painted onto this one. Returns whether it took it.</summary>
public delegate bool ParticleCtypeDraw(PowderSimulation sim, int i, int t, int v);

/// <summary>An element's properties.</summary>
public sealed class PowderElement
{
    /// <summary>The code shown on its button.</summary>
    public string Name = string.Empty;

    /// <summary>What its description's locale key ends in.</summary>
    public string Key = string.Empty;

    public uint Colour = 0xFF00FF;
    public PowderMenu MenuSection;
    public bool MenuVisible;
    public bool Enabled;

    public float Advection;
    public float AirDrag;
    public float AirLoss = 1.0f;
    public float Loss = 1.0f;
    public float Collision;
    public float Gravity;
    public float NewtonianGravity = 1.0f;
    public float Diffusion;
    public float HotAir;
    public int Falldown;
    public int Flammable;
    public int Explosive;
    public int Meltable;
    public int Hardness = 30;

    /// <summary>Wavelengths a photon keeps when it bounces off.</summary>
    public uint PhotonReflectWavelengths = 0x3FFFFFFF;

    public int Weight = 50;
    public int HeatConduct = 128;
    public float HeatCapacity = 1.0f;
    public uint Properties = Props.Solid;

    /// <summary>Bits for the particle fields that can hold an element number.</summary>
    public uint CarriesTypeIn;

    public float LowPressure = PowderConfig.NoLowPressure;
    public int LowPressureTransition = PowderConfig.NoTransition;
    public float HighPressure = PowderConfig.NoHighPressure;
    public int HighPressureTransition = PowderConfig.NoTransition;
    public float LowTemperature = PowderConfig.NoLowTemp;
    public int LowTemperatureTransition = PowderConfig.NoTransition;
    public float HighTemperature = PowderConfig.NoHighTemp;
    public int HighTemperatureTransition = PowderConfig.NoTransition;

    /// <summary>What a new particle starts with.</summary>
    public Particle Default = new() { Temp = PowderConfig.RoomTemp + 273.15f };

    public ParticleUpdate? Update;
    public ParticleDraw? Graphics;
    public ParticleCreate? Create;
    public ParticleCreateAllowed? CreateAllowed;
    public ParticleChangeType? ChangeType;
    public ParticleCtypeDraw? CtypeDraw;
}
