// Ported from The Powder Toy (GPL-3.0), src/simulation/Simulation.cpp and SimulationData.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;
using static Content.Client._WG.PowderToy.Engine.PowderTables;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>
/// The particle simulation. It draws the same random numbers and does the same sums in the same order as the original,
/// so both reach the same state from the same start.
/// </summary>
public sealed partial class PowderSimulation
{
    public readonly PowderElement[] Elements = PowderElements.Create();

    /// <summary>
    /// How a moving element meets another, as [moving * ElementCount + target]: 0 bounces, 1 swaps, 2 shares the
    /// pixel, 3 depends on the particle.
    /// </summary>
    public readonly byte[] CanMove = new byte[ElementCount * ElementCount];

    /// <summary>The elements that fire and plasma do something to.</summary>
    public readonly bool[] Burns = new bool[ElementCount];

    public readonly Particle[] Parts = new Particle[MaxParticles];

    /// <summary>Which particle is at each pixel, as made by <see cref="MapEntry"/>, or 0.</summary>
    public readonly int[] Map = new int[MaxParticles];

    /// <summary>The same for energy particles, which share pixels with others.</summary>
    public readonly int[] Photons = new int[MaxParticles];

    public readonly int[] MapCount = new int[MaxParticles];

    // Per cell.
    public readonly byte[] Walls = new byte[CellCount];

    /// <summary>Ticks of electricity left in conductive walls.</summary>
    public readonly byte[] WallPower = new byte[CellCount];

    public readonly float[] FanX = new float[CellCount];
    public readonly float[] FanY = new float[CellCount];
    public float[] GravityMass = new float[CellCount];
    public readonly bool[] GravityMask = new bool[CellCount];
    public float[] GravityX = new float[CellCount];
    public float[] GravityY = new float[CellCount];

    public readonly PowderAir Air;
    public readonly PowderRandom Random = new(614);

    public readonly Stickman Player = new();
    public readonly Stickman Player2 = new();
    public readonly Stickman[] Fighters = new Stickman[MaxFighters];
    public int FighterCount;

    /// <summary>Particles inside portals, by channel, side and place.</summary>
    public readonly Particle[,,] Portals = new Particle[Channels, 8, 80];

    /// <summary>Whether each wireless channel is on, now and next tick.</summary>
    public readonly int[,] Wireless = new int[Channels, 2];

    public readonly int[] ElementTotals = new int[ElementCount];
    public readonly int[] PistonParts = new int[Math.Max(XRes, YRes)];

    /// <summary>Whether air carries heat between particles. Off by default in the original.</summary>
    public bool AmbientHeat;

    /// <summary>Turns heat off, as in the oldest versions.</summary>
    public bool Legacy;

    /// <summary>Whether liquids level out through pipes and U-bends.</summary>
    public bool WaterEqualTest;

    /// <summary>Gives new powders slightly different colours.</summary>
    public bool PrettyPowder;

    public int EdgeMode { get; private set; }
    public int GravityMode;
    public float CustomGravityX;
    public float CustomGravityY;
    public int GolSpeed = 1;

    public int CurrentTick;
    public int EmpDecor;
    public int EmpTriggerCount;
    public bool EtrdCountValid;
    public int EtrdLife0Count;
    public int WirelessTimer;
    public bool PoweredPipeChanged;
    public bool ForceStackingCheck;
    public bool GravWallChanged;

    /// <summary>Slots in use; every particle's index is below this.</summary>
    public int Active { get; private set; }

    public int ParticleCount { get; private set; }

    public bool Full => _free == -1 && Active >= MaxParticles;

    public PowderGravity? Gravity { get; private set; }

    /// <summary>Whether particles with mass pull on others.</summary>
    public bool NewtonianGravity { get; private set; }

    private readonly CoordStack _coords = new();
    private readonly bool[] _visited = new bool[MaxParticles];
    private readonly bool[,] _loveGrid = new bool[XRes / 9, YRes / 9];
    private readonly bool[,] _lolzGrid = new bool[XRes / 9, YRes / 9];

    // Up to five kinds of Game of Life neighbours for each pixel. Made when first needed; it is large.
    private uint[] _golNeighbours = Array.Empty<uint>();
    private uint[] _golOthers = Array.Empty<uint>();
    private readonly List<int> _golDying = new();

    private int _golTimer;
    private int _sandColour;
    private int _brushSandColour;
    private int _sandColourFrame;
    private long _frameCount;
    private bool _recountElements = true;
    private bool _gravityChanged = true;
    private int _free = -1;

    public PowderSimulation()
    {
        Air = new PowderAir(this);
        for (var i = 0; i < Fighters.Length; i++)
        {
            Fighters[i] = new Stickman();
        }

        InitCanMove();
        InitLiquids();
        for (var type = 0; type < ElementCount; type++)
        {
            if ((Elements[type].Properties & Props.Energy) != 0)
                _energyTypes.Add(type);

            Burns[type] = Elements[type].Flammable != 0 || type is Pt.THRM or Pt.COAL or Pt.BCOL;
        }

        Clear();
        UpdateGravityMask();
    }

    public void Clear()
    {
        Array.Clear(Parts);
        Array.Clear(Map);
        Array.Clear(Photons);
        Array.Clear(Walls);
        Array.Clear(WallPower);
        Array.Clear(FanX);
        Array.Clear(FanY);
        Array.Clear(Portals);
        Array.Clear(Wireless);
        Array.Clear(_golNeighbours);
        Array.Clear(_golOthers);
        Array.Clear(_loveGrid);
        Array.Clear(_lolzGrid);
        Array.Clear(PistonParts);
        Array.Clear(ElementTotals);
        Array.Clear(GravityMass);
        Array.Clear(GravityX);
        Array.Clear(GravityY);
        Array.Fill(GravityMask, true);

        ResetStickman(Player);
        ResetStickman(Player2);
        foreach (var fighter in Fighters)
        {
            ResetStickman(fighter);
        }

        FighterCount = 0;
        Active = 0;
        ParticleCount = 0;
        _free = -1;
        EmpDecor = 0;
        EmpTriggerCount = 0;
        PoweredPipeChanged = false;
        _recountElements = true;
        _frameCount = 0;
        _gravityChanged = true;
        GravWallChanged = true;
        if (Gravity != null)
            Gravity = new PowderGravity();

        Air.Clear();
        SetEdgeMode(EdgeMode);
    }

    /// <summary>What happens at the edge of the screen: particles leave, meet a wall, or come back on the other side.</summary>
    public void SetEdgeMode(int mode)
    {
        EdgeMode = mode;
        var wall = mode == EdgeSolid ? PowderWall.Solid : PowderWall.None;
        for (var x = 0; x < XCells; x++)
        {
            Walls[x] = wall;
            Walls[(YCells - 1) * XCells + x] = wall;
        }

        for (var y = 0; y < YCells; y++)
        {
            Walls[y * XCells] = wall;
            Walls[y * XCells + XCells - 1] = wall;
        }
    }

    /// <summary>Turns gravity between particles on or off.</summary>
    public void SetNewtonianGravity(bool on)
    {
        if (on == (Gravity != null))
            return;

        Gravity = on ? new PowderGravity() : null;
        NewtonianGravity = on;
        Array.Clear(GravityX);
        Array.Clear(GravityY);
        _gravityChanged = true;
        GravWallChanged = true;
    }

    /// <summary>Nothing on screen but walls, and still air, so that the next tick would look the same.</summary>
    public bool IsIdle => ParticleCount == 0 && Active == 0 && Air.Still && EmpDecor == 0 && !AmbientHeat;

    /// <summary>Runs one tick.</summary>
    public void Tick()
    {
        BeforeUpdate();
        UpdateParticles();

        if (EmpTriggerCount != 0)
        {
            Engine.Elements.Emp.Trigger(this, EmpTriggerCount);
            EmpTriggerCount = 0;
        }

        _frameCount++;
    }

    public bool IsHeatInsulator(in Particle part)
    {
        return Elements[part.Type].HeatConduct == 0 ||
               part.Type == Pt.HSWC && part.Life != 10 ||
               part.Type is Pt.PIPE or Pt.PPIP && (part.Tmp & PflagCanConduct) == 0;
    }

    public float HeatCapacityOf(in Particle part)
    {
        var capacity = Elements[part.Type].HeatCapacity;
        return part.Type is Pt.PIPE or Pt.PPIP && IsElement(part.Ctype)
            ? capacity + Elements[part.Ctype].HeatCapacity
            : capacity;
    }

    public bool IsElement(int type) => type > 0 && type < ElementCount && Elements[type].Enabled;

    public bool IsElementOrNone(int type) => type >= 0 && type < ElementCount && Elements[type].Enabled;

    /// <summary>A checksum of every particle, the air, gravity, powered walls and the random numbers to come, for comparing with the original.</summary>
    public ulong Checksum()
    {
        var hash = 14695981039346656037UL;

        void Add(uint value)
        {
            hash = (hash ^ value) * 1099511628211UL;
        }

        void AddAll(float[] values)
        {
            foreach (var value in values)
            {
                Add(Bits(value));
            }
        }

        for (var i = 0; i < Active; i++)
        {
            ref var part = ref Parts[i];
            if (part.Type == 0)
                continue;

            Add((uint) i);
            Add((uint) part.Type);
            Add((uint) part.Life);
            Add((uint) part.Ctype);
            Add(Bits(part.X));
            Add(Bits(part.Y));
            Add(Bits(part.Vx));
            Add(Bits(part.Vy));
            Add(Bits(part.Temp));
            Add((uint) part.Tmp3);
            Add((uint) part.Tmp4);
            Add((uint) part.Flags);
            Add((uint) part.Tmp);
            Add((uint) part.Tmp2);
            Add(part.Dcolour);
        }

        AddAll(Air.Pressure);
        AddAll(Air.Vx);
        AddAll(Air.Vy);
        AddAll(Air.Heat);
        foreach (var power in WallPower)
        {
            Add(power);
        }

        for (var c = 0; c < CellCount; c++)
        {
            Add(Bits(GravityX[c]));
            Add(Bits(GravityY[c]));
        }

        var (s0, s1) = Random.State;
        Add((uint) s0);
        Add((uint) s1);

        return hash;
    }

    // Minus zero counts as zero.
    private static uint Bits(float value) => value == 0 ? 0 : BitConverter.SingleToUInt32Bits(value);

    private static void ResetStickman(Stickman stickman)
    {
        stickman.Comm = 0;
        stickman.Pcomm = 0;
        stickman.Pdir = 0;
        stickman.Elem = 0;
        stickman.DownVec = new Vec2f(0, 1);
        Array.Clear(stickman.Legs);
        Array.Clear(stickman.Legsp);
        Array.Clear(stickman.Accs);
        stickman.Spwn = false;
        stickman.Frames = 0;
        stickman.RocketBoots = false;
        stickman.Fan = false;
        stickman.GaitState = 0;
        stickman.GaitTimer = 0;
        stickman.JumpAllowed = false;
        stickman.IsJumping = false;
        stickman.DashAllowed = false;
        stickman.SwimCounter = 0;
        stickman.IsSwimming = false;
        stickman.Legacy = false;
        stickman.Frustration = 0;
        stickman.PrevLife = 0;
        stickman.PrevScore = 0;
    }

    private void DispatchGravity()
    {
        if (Gravity == null)
            return;

        Gravity.Exchange(ref GravityX, ref GravityY, ref GravityMass, GravityMask, _gravityChanged);
        _gravityChanged = false;
    }

    /// <summary>Finds the cells enclosed in gravity walls, where Newtonian gravity has no effect.</summary>
    private void UpdateGravityMask()
    {
        Array.Clear(GravityMask);
        var pending = new Stack<int>();

        void Check(int x, int y)
        {
            if (x < 0 || y < 0 || x >= XCells || y >= YCells)
                return;

            var c = y * XCells + x;
            if (Walls[c] == PowderWall.Gravity || GravityMask[c])
                return;

            GravityMask[c] = true;
            pending.Push(c);
        }

        for (var x = 0; x < XCells; x++)
        {
            Check(x, 0);
            Check(x, YCells - 1);
        }

        for (var y = 0; y < YCells; y++)
        {
            Check(0, y);
            Check(XCells - 1, y);
        }

        while (pending.TryPop(out var c))
        {
            var x = c % XCells;
            var y = c / XCells;
            Check(x - 1, y);
            Check(x + 1, y);
            Check(x, y - 1);
            Check(x, y + 1);
        }
    }

    /// <summary>Rebuilds the particle maps, ages particles and tidies the free list.</summary>
    private void RebuildMap()
    {
        ForgetLiquids();
        Array.Clear(Map);
        Array.Clear(MapCount);
        Array.Clear(Photons);

        ParticleCount = 0;
        for (var i = 0; i < Active; i++)
        {
            ref var part = ref Parts[i];
            var type = part.Type;
            if (type == 0)
                continue;

            var properties = Elements[type].Properties;
            var x = (int) (part.X + 0.5f);
            var y = (int) (part.Y + 0.5f);
            var frozen = false;
            if (InBounds(x, y))
            {
                var at = y * XRes + x;
                if ((properties & Props.Energy) != 0)
                {
                    Photons[at] = MapEntry(i, type);
                }
                else
                {
                    // Particles can be inside these two, which must not hide them.
                    if (Map[at] == 0 || type != Pt.INVIS && type != Pt.FILT)
                        Map[at] = MapEntry(i, type);

                    if (type is not (Pt.THDR or Pt.EMBR or Pt.FIGH or Pt.PLSM))
                        MapCount[at]++;
                }

                var cell = y / Cell * XCells + x / Cell;
                frozen = Walls[cell] == PowderWall.Stasis && WallPower[cell] < 8;
            }

            ParticleCount++;
            if (_recountElements && Elements[type].Enabled)
                ElementTotals[type]++;

            if (!Elements[type].Enabled)
            {
                KillPart(i);
                continue;
            }

            if (part.Life > 0 && (properties & Props.LifeDec) != 0 && !frozen)
            {
                part.Life--;
                if (part.Life <= 0 && (properties & (Props.LifeKillDec | Props.LifeKill)) != 0)
                    KillPart(i);
            }
            else if (part.Life <= 0 && (properties & Props.LifeKill) != 0 && !frozen)
            {
                KillPart(i);
            }
        }

        Flatten();
        _recountElements = false;
    }

    private void Flatten()
    {
        var active = 0;
        var last = -1;
        for (var i = 0; i < Active; i++)
        {
            if (Parts[i].Type == 0)
                continue;

            for (var j = active; j < i; j++)
            {
                LinkFree(last, j);
                last = j;
            }

            active = i + 1;
        }

        LinkFree(last, -1);
        Active = active;
    }

    private void LinkFree(int from, int to)
    {
        if (from == -1)
            _free = to;
        else
            Parts[from].Life = to;
    }

    private int Alloc()
    {
        if (_free != -1)
        {
            var i = _free;
            _free = Parts[i].Life;
            return i;
        }

        return Active < MaxParticles ? Active++ : -1;
    }

    private void Free(int i)
    {
        Parts[i].Type = 0;
        Parts[i].Life = _free;
        _free = i;
    }
}
