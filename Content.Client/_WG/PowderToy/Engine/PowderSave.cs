// Restoring particles follows The Powder Toy (GPL-3.0), src/simulation/Simulation.cpp. See LICENSE.txt.
// The file format is this port's own.

using System.IO;
using System.IO.Compression;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>A whole screen as a save holds it, checked and ready to load.</summary>
public sealed class PowderSnapshot
{
    public int GravityMode;
    public int EdgeMode;
    public bool AmbientHeat;
    public bool NewtonianGravity;
    public bool WaterEqualTest;
    public readonly byte[] Walls = new byte[CellCount];
    public readonly byte[] WallPower = new byte[CellCount];
    public readonly float[] FanX = new float[CellCount];
    public readonly float[] FanY = new float[CellCount];
    public readonly float[] Pressure = new float[CellCount];
    public readonly float[] AirX = new float[CellCount];
    public readonly float[] AirY = new float[CellCount];
    public float[]? Heat;

    /// <summary>Particles in reading order. Linked soap names its neighbours by their place in this list.</summary>
    public Particle[] Parts = Array.Empty<Particle>();
}

/// <summary>
/// Turns a screen into bytes and back. Numbers are kept in columns, which compress far better than whole particles.
/// Saves come from other players, so reading trusts nothing in them.
/// </summary>
public static class PowderSave
{
    private const byte Version = 1;

    // Steps to a unit. Particles keep whole pixels, whole degrees and a sixteenth of a pixel of speed, as in the
    // original's saves: finer detail looks the same and hardly compresses.
    private const float AirSteps = 64;
    private const float FanSteps = 256;
    private const float SpeedSteps = 16;

    private static readonly byte[] Magic = { (byte) 'W', (byte) 'G', (byte) 'P', (byte) 'T', Version };

    public static byte[] Write(PowderSimulation sim)
    {
        var file = new MemoryStream();
        file.Write(Magic, 0, Magic.Length);
        using (var packed = new DeflateStream(file, CompressionLevel.Optimal, true))
        {
            var body = new MemoryStream();
            WriteBody(body, sim);
            packed.Write(body.ToArray(), 0, (int) body.Length);
        }

        return file.ToArray();
    }

    /// <summary>Reads a save, or returns null if it isn't one or is damaged.</summary>
    public static PowderSnapshot? Read(byte[] file)
    {
        if (file.Length < Magic.Length)
            return null;

        for (var i = 0; i < Magic.Length; i++)
        {
            if (file[i] != Magic[i])
                return null;
        }

        try
        {
            using var packed = new DeflateStream(new MemoryStream(file, Magic.Length, file.Length - Magic.Length),
                CompressionMode.Decompress);
            return ReadBody(new Reader(packed));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void WriteBody(MemoryStream to, PowderSimulation sim)
    {
        to.WriteByte((byte) sim.GravityMode);
        to.WriteByte((byte) sim.EdgeMode);
        to.WriteByte((byte) ((sim.AmbientHeat ? 1 : 0) | (sim.NewtonianGravity ? 2 : 0) | (sim.WaterEqualTest ? 4 : 0)));
        to.Write(sim.Walls, 0, CellCount);
        to.Write(sim.WallPower, 0, CellCount);
        WriteShorts(to, CellCount, c => Steps(sim.FanX[c], FanSteps));
        WriteShorts(to, CellCount, c => Steps(sim.FanY[c], FanSteps));
        WriteShorts(to, CellCount, c => Steps(sim.Air.Pressure[c], AirSteps));
        WriteShorts(to, CellCount, c => Steps(sim.Air.Vx[c], AirSteps));
        WriteShorts(to, CellCount, c => Steps(sim.Air.Vy[c], AirSteps));
        if (sim.AmbientHeat)
            WriteShorts(to, CellCount, c => HeatOf(sim.Air.Heat[c]));

        var order = InReadingOrder(sim, out var places);
        var parts = new Particle[order.Count];
        for (var n = 0; n < parts.Length; n++)
        {
            parts[n] = sim.Parts[order[n]];
            if (parts[n].Type == Pt.SOAP)
                Relink(ref parts[n], places);
        }

        WriteNumber(to, (uint) parts.Length);
        var last = 0;
        foreach (var part in parts)
        {
            var at = At(part);
            WriteNumber(to, (uint) (at - last));
            last = at;
        }

        WriteShorts(to, parts.Length, n => parts[n].Type);
        WriteShorts(to, parts.Length, n => HeatOf(parts[n].Temp));
        foreach (var part in parts)
        {
            to.WriteByte((byte) Speed(part.Vx));
        }

        foreach (var part in parts)
        {
            to.WriteByte((byte) Speed(part.Vy));
        }

        for (var field = 0; field < 8; field++)
        {
            foreach (var part in parts)
            {
                WriteNumber(to, Fold(Field(part, field)));
            }
        }
    }

    private static PowderSnapshot? ReadBody(Reader from)
    {
        var save = new PowderSnapshot { GravityMode = from.Byte(), EdgeMode = from.Byte() };
        if (save.GravityMode > GravRadial || save.EdgeMode > EdgeLoop)
            return null;

        var options = from.Byte();
        save.AmbientHeat = (options & 1) != 0;
        save.NewtonianGravity = (options & 2) != 0;
        save.WaterEqualTest = (options & 4) != 0;
        for (var c = 0; c < CellCount; c++)
        {
            var wall = from.Byte();
            save.Walls[c] = wall < PowderWall.Count ? wall : PowderWall.None;
        }

        for (var c = 0; c < CellCount; c++)
        {
            save.WallPower[c] = Math.Min(from.Byte(), (byte) 16);
        }

        ReadShorts(from, CellCount, (c, v) => save.FanX[c] = (short) v / FanSteps);
        ReadShorts(from, CellCount, (c, v) => save.FanY[c] = (short) v / FanSteps);
        ReadShorts(from, CellCount, (c, v) => save.Pressure[c] = (short) v / AirSteps);
        ReadShorts(from, CellCount, (c, v) => save.AirX[c] = (short) v / AirSteps);
        ReadShorts(from, CellCount, (c, v) => save.AirY[c] = (short) v / AirSteps);
        if (save.AmbientHeat)
        {
            var heat = save.Heat = new float[CellCount];
            ReadShorts(from, CellCount, (c, v) => heat[c] = ToHeat(v));
        }

        var count = from.Number();
        if (count > MaxParticles)
            return null;

        var parts = save.Parts = new Particle[count];
        long at = 0;
        for (var n = 0; n < count; n++)
        {
            at += from.Number();
            if (at >= XRes * YRes)
                return null;

            parts[n].X = at % XRes;
            parts[n].Y = at / XRes;
        }

        ReadShorts(from, (int) count, (n, v) => parts[n].Type = v);
        ReadShorts(from, (int) count, (n, v) => parts[n].Temp = ToHeat(v));
        for (var n = 0; n < count; n++)
        {
            parts[n].Vx = (sbyte) from.Byte() / SpeedSteps;
        }

        for (var n = 0; n < count; n++)
        {
            parts[n].Vy = (sbyte) from.Byte() / SpeedSteps;
        }

        for (var field = 0; field < 8; field++)
        {
            for (var n = 0; n < count; n++)
            {
                SetField(ref parts[n], field, Unfold(from.Number()));
            }
        }

        return save;
    }

    /// <summary>The indices of the particles on screen from the top left, and where each one ended up.</summary>
    private static List<int> InReadingOrder(PowderSimulation sim, out Dictionary<int, int> places)
    {
        var order = new List<int>();
        for (var i = 0; i < sim.Active; i++)
        {
            var part = sim.Parts[i];
            if (part.Type != 0 && InBounds((int) (part.X + 0.5f), (int) (part.Y + 0.5f)))
                order.Add(i);
        }

        order.Sort((a, b) =>
        {
            var by = At(sim.Parts[a]).CompareTo(At(sim.Parts[b]));
            return by != 0 ? by : a.CompareTo(b);
        });

        places = new Dictionary<int, int>();
        for (var n = 0; n < order.Count; n++)
        {
            if (sim.Parts[order[n]].Type == Pt.SOAP)
                places[order[n]] = n;
        }

        return order;
    }

    /// <summary>Points a bubble's links at places in a list instead of at indices, and drops links to nothing.</summary>
    private static void Relink(ref Particle soap, Dictionary<int, int> places)
    {
        if ((soap.Ctype & 2) != 0)
        {
            if (places.TryGetValue(soap.Tmp, out var place))
                soap.Tmp = place;
            else
                soap.Ctype &= ~2;
        }

        if ((soap.Ctype & 4) == 0)
            return;

        if (places.TryGetValue(soap.Tmp2, out var other))
            soap.Tmp2 = other;
        else
            soap.Ctype &= ~4;
    }

    /// <summary>Replaces what is on screen with a save.</summary>
    public static void Load(PowderSimulation sim, PowderSnapshot save)
    {
        sim.Clear();
        sim.GravityMode = save.GravityMode;
        sim.AmbientHeat = save.AmbientHeat;
        sim.WaterEqualTest = save.WaterEqualTest;
        sim.SetEdgeMode(save.EdgeMode);
        sim.SetNewtonianGravity(save.NewtonianGravity);
        var elements = sim.Elements;
        var slots = new Dictionary<int, int>();
        for (var n = 0; n < save.Parts.Length; n++)
        {
            var part = save.Parts[n];
            if (part.Type <= 0 || part.Type >= ElementCount || !elements[part.Type].Enabled)
                continue;

            var i = sim.CreatePart(-3, (int) (part.X + 0.5f), (int) (part.Y + 0.5f), part.Type);
            if (i < 0)
                continue;

            // Stickmen from the oldest versions can reach outside the screen, and nothing here makes them.
            if (part.Type is Pt.STKM or Pt.STKM2 or Pt.FIGH)
                part.Flags &= ~FlagOldstkm;

            // Making a fighter gave it a place of its own.
            if (part.Type == Pt.FIGH)
                part.Tmp = sim.Parts[i].Tmp;

            sim.Parts[i] = part;
            if (part.Type == Pt.SOAP)
                slots[n] = i;
        }

        foreach (var i in slots.Values)
        {
            Relink(ref sim.Parts[i], slots);
        }

        Array.Copy(save.Walls, sim.Walls, CellCount);
        Array.Copy(save.WallPower, sim.WallPower, CellCount);
        Array.Copy(save.FanX, sim.FanX, CellCount);
        Array.Copy(save.FanY, sim.FanY, CellCount);
        Array.Copy(save.Pressure, sim.Air.Pressure, CellCount);
        Array.Copy(save.AirX, sim.Air.Vx, CellCount);
        Array.Copy(save.AirY, sim.Air.Vy, CellCount);
        if (save.Heat != null)
            Array.Copy(save.Heat, sim.Air.Heat, CellCount);

        sim.ForceStackingCheck = true;
        sim.PoweredPipeChanged = true;
        sim.GravWallChanged = true;
    }

    private static int At(in Particle part) => (int) (part.Y + 0.5f) * XRes + (int) (part.X + 0.5f);

    private static sbyte Speed(float value)
    {
        return float.IsNaN(value) ? (sbyte) 0 : (sbyte) Math.Clamp(MathF.Round(value * SpeedSteps), -127, 127);
    }

    private static int Steps(float value, float steps)
    {
        return float.IsNaN(value) ? 0 : (int) Math.Clamp(MathF.Round(value * steps), short.MinValue, short.MaxValue);
    }

    private static int HeatOf(float kelvin)
    {
        return float.IsNaN(kelvin) ? 0 : (int) MathF.Round(Math.Clamp(kelvin, MinTemp, MaxTemp));
    }

    private static float ToHeat(ushort steps) => Math.Clamp((float) steps, MinTemp, MaxTemp);

    private static int Field(in Particle part, int field)
    {
        return field switch
        {
            0 => part.Life,
            1 => part.Ctype,
            2 => part.Tmp,
            3 => part.Tmp2,
            4 => part.Tmp3,
            5 => part.Tmp4,
            6 => part.Flags,
            _ => (int) part.Dcolour,
        };
    }

    private static void SetField(ref Particle part, int field, int value)
    {
        switch (field)
        {
            case 0:
                part.Life = value;
                break;
            case 1:
                part.Ctype = value;
                break;
            case 2:
                part.Tmp = value;
                break;
            case 3:
                part.Tmp2 = value;
                break;
            case 4:
                part.Tmp3 = value;
                break;
            case 5:
                part.Tmp4 = value;
                break;
            case 6:
                part.Flags = value;
                break;
            default:
                part.Dcolour = (uint) value;
                break;
        }
    }

    /// <summary>Puts the sign in the lowest bit, so that small negative numbers stay short.</summary>
    private static uint Fold(int value) => (uint) (value << 1 ^ value >> 31);

    private static int Unfold(uint value) => (int) (value >> 1) ^ -(int) (value & 1);

    /// <summary>Seven bits a byte, lowest first.</summary>
    private static void WriteNumber(MemoryStream to, uint value)
    {
        while (value >= 0x80)
        {
            to.WriteByte((byte) (value | 0x80));
            value >>= 7;
        }

        to.WriteByte((byte) value);
    }

    /// <summary>All the low bytes, then all the high ones.</summary>
    private static void WriteShorts(MemoryStream to, int count, Func<int, int> value)
    {
        for (var n = 0; n < count; n++)
        {
            to.WriteByte((byte) value(n));
        }

        for (var n = 0; n < count; n++)
        {
            to.WriteByte((byte) (value(n) >> 8));
        }
    }

    private static void ReadShorts(Reader from, int count, Action<int, ushort> set)
    {
        var low = new byte[count];
        for (var n = 0; n < count; n++)
        {
            low[n] = from.Byte();
        }

        for (var n = 0; n < count; n++)
        {
            set(n, (ushort) (low[n] | from.Byte() << 8));
        }
    }

    /// <summary>Reads single bytes and numbers, and throws if they run out.</summary>
    private sealed class Reader(Stream from)
    {
        private readonly byte[] _buffer = new byte[4096];
        private int _at;
        private int _length;

        public byte Byte()
        {
            if (_at < _length)
                return _buffer[_at++];

            _length = from.Read(_buffer, 0, _buffer.Length);
            _at = 0;
            if (_length <= 0)
                throw new Exception("The save ends too early");

            return _buffer[_at++];
        }

        public uint Number()
        {
            uint value = 0;
            for (var shift = 0; shift < 35; shift += 7)
            {
                var part = Byte();
                value |= (uint) (part & 0x7F) << shift;
                if (part < 0x80)
                    return value;
            }

            throw new Exception("A number in the save is too long");
        }
    }
}
