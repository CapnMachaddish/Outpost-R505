// Ported from The Powder Toy (GPL-3.0), src/graphics/Renderer.cpp and RasterDrawMethodsImpl.h. See LICENSE.txt.

using System.Runtime.CompilerServices;
using Content.Client._WG.PowderToy.Engine.Elements;
using SixLabors.ImageSharp.PixelFormats;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

public sealed partial class PowderRenderer
{
    private const int FireSize = Cell * 3;

    // Fire light per cell, which spreads and fades each frame.
    private readonly byte[] _fireRed = new byte[CellCount];
    private readonly byte[] _fireGreen = new byte[CellCount];
    private readonly byte[] _fireBlue = new byte[CellCount];
    private readonly int[] _fireAlpha = new int[FireSize * FireSize];
    private readonly ulong[] _fire = new ulong[CellCount];
    private readonly ulong[] _sourceFire = new ulong[9];
    private readonly int[] _sourceAlpha = new int[9];

    private void PrepareFire()
    {
        var weights = new float[FireSize * FireSize];
        for (var x = 0; x < Cell; x++)
        {
            for (var y = 0; y < Cell; y++)
            {
                for (var i = -Cell; i < Cell; i++)
                {
                    for (var j = -Cell; j < Cell; j++)
                    {
                        weights[(y + Cell + j) * FireSize + x + Cell + i] += MathF.Exp(-0.1f * (i * i + j * j));
                    }
                }
            }
        }

        for (var i = 0; i < weights.Length; i++)
        {
            _fireAlpha[i] = (int) (255.0f * weights[i] / (Cell * Cell));
        }
    }

    private void ClearFire()
    {
        Array.Clear(_fireRed);
        Array.Clear(_fireGreen);
        Array.Clear(_fireBlue);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Blend(int x, int y, int red, int green, int blue, int alpha)
    {
        if (!InBounds(x, y))
            return;

        ref var pixel = ref Pixels[y * XRes + x];
        pixel.R = (byte) ((alpha * red + (255 - alpha) * pixel.R) / 255);
        pixel.G = (byte) ((alpha * green + (255 - alpha) * pixel.G) / 255);
        pixel.B = (byte) ((alpha * blue + (255 - alpha) * pixel.B) / 255);
    }

    private void Blend(int x, int y, in ParticleLook look, int alpha)
    {
        Blend(x, y, look.Red, look.Green, look.Blue, alpha);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(int x, int y, int red, int green, int blue, int alpha)
    {
        if (!InBounds(x, y))
            return;

        ref var pixel = ref Pixels[y * XRes + x];
        pixel.R = (byte) Math.Min(pixel.R + alpha * red / 255, 255);
        pixel.G = (byte) Math.Min(pixel.G + alpha * green / 255, 255);
        pixel.B = (byte) Math.Min(pixel.B + alpha * blue / 255, 255);
    }

    private void Add(int x, int y, in ParticleLook look, int alpha)
    {
        Add(x, y, look.Red, look.Green, look.Blue, alpha);
    }

    private void AddCross(int x, int y, int reach, in ParticleLook look, int alpha)
    {
        Add(x + reach, y, look, alpha);
        Add(x - reach, y, look, alpha);
        Add(x, y + reach, look, alpha);
        Add(x, y - reach, look, alpha);
    }

    private void BlendRing(int x, int y, in ParticleLook look, int sides, int corners)
    {
        if (IsInside(x, y, 1) && IsColour(look))
        {
            var colour = Spread(look);
            BlendAt(Sides, y * XRes + x, colour * (uint) sides, 255 - (uint) sides);
            BlendAt(Corners, y * XRes + x, colour * (uint) corners, 255 - (uint) corners);
            return;
        }

        Blend(x + 1, y, look, sides);
        Blend(x - 1, y, look, sides);
        Blend(x, y + 1, look, sides);
        Blend(x, y - 1, look, sides);
        Blend(x + 1, y - 1, look, corners);
        Blend(x - 1, y - 1, look, corners);
        Blend(x + 1, y + 1, look, corners);
        Blend(x - 1, y + 1, look, corners);
    }

    // Red, green and blue in 20-bit lanes, so that one sum does all three.
    private const ulong Lanes = 0xFF | 0xFFUL << 20 | 0xFFUL << 40;
    private const ulong Ones = 1 | 1UL << 20 | 1UL << 40;

    private static readonly int[] Sides = Offsets((x, y) => Math.Abs(x) + Math.Abs(y) == 1);
    private static readonly int[] Corners = Offsets((x, y) => Math.Abs(x) == 1 && Math.Abs(y) == 1);
    private static readonly int[] TwoAway = Offsets((x, y) => Math.Abs(x) + Math.Abs(y) == 2);
    private static readonly int[] ThreeAway = Offsets((x, y) => Math.Abs(x) + Math.Abs(y) == 3);
    private static readonly int[] Faint = Offsets((x, y) => Math.Abs(x) < 6 && Math.Abs(y) < 6 &&
        (x == 0 ? y != 0 : y == 0 || Math.Abs(x) + Math.Abs(y) <= 7) && Math.Abs(x) + Math.Abs(y) > 1);

    private static int[] Offsets(Func<int, int, bool> wanted)
    {
        var offsets = new List<int>();
        for (var y = -5; y <= 5; y++)
        {
            for (var x = -5; x <= 5; x++)
            {
                if (wanted(x, y))
                    offsets.Add(y * XRes + x);
            }
        }

        return offsets.ToArray();
    }

    private static bool IsInside(int x, int y, int reach) => x >= reach && y >= reach && x < XRes - reach && y < YRes - reach;

    private static bool IsColour(in ParticleLook look) => (uint) (look.Red | look.Green | look.Blue) <= 255;

    private static ulong Spread(in ParticleLook look) => (uint) look.Red | (ulong) (uint) look.Green << 20 | (ulong) (uint) look.Blue << 40;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Spread(uint pixel) => pixel & 0xFF | (ulong) (pixel & 0xFF00) << 12 | (ulong) (pixel & 0xFF0000) << 24;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Gather(uint pixel, ulong lanes)
    {
        return pixel & 0xFF000000 | (uint) (lanes & 0xFF | lanes >> 12 & 0xFF00 | lanes >> 24 & 0xFF0000);
    }

    /// <summary>Lanes of up to 65025 over 255, rounded down.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Over255(ulong lanes) => lanes + Ones + (lanes >> 8 & Lanes) >> 8 & Lanes;

    private void BlendAt(int[] offsets, int at, ulong share, uint rest)
    {
        var pixels = Pixels;
        foreach (var offset in offsets)
        {
            var pixel = pixels[at + offset].PackedValue;
            pixels[at + offset].PackedValue = Gather(pixel, Over255(share + Spread(pixel) * rest));
        }
    }

    private void BlendTwiceAt(int[] offsets, int at, ulong share, uint rest, ulong share2, uint rest2)
    {
        var pixels = Pixels;
        foreach (var offset in offsets)
        {
            var pixel = pixels[at + offset].PackedValue;
            var once = Over255(share + Spread(pixel) * rest);
            pixels[at + offset].PackedValue = Gather(pixel, Over255(share2 + once * rest2));
        }
    }

    private void AddAt(int[] offsets, int at, ulong light)
    {
        var pixels = Pixels;
        foreach (var offset in offsets)
        {
            var pixel = pixels[at + offset].PackedValue;
            var sum = Spread(pixel) + light;
            pixels[at + offset].PackedValue = Gather(pixel, sum | (sum >> 8 & Ones) * 255);
        }
    }

    private static ulong Light(in ParticleLook look, int alpha)
    {
        return (uint) (alpha * look.Red / 255) | (ulong) (uint) (alpha * look.Green / 255) << 20 | (ulong) (uint) (alpha * look.Blue / 255) << 40;
    }

    private void DrawEffects(in Particle part, int x, int y, ParticleLook look)
    {
        var mode = look.Mode;
        if ((mode & PixelMode.Lines) != 0 && part.Type == Pt.SOAP && (part.Ctype & 3) == 3 &&
            part.Tmp >= 0 && part.Tmp < MaxParticles)
        {
            var dx = Sim.Parts[part.Tmp].X - x;
            var dy = Sim.Parts[part.Tmp].Y - y;
            Soap.NeighourLoop(Sim, ref dx, ref dy);
            BlendLine(new Vec2i(x, y), new Vec2i((int) (x + dx + 0.5f), (int) (y + dy + 0.5f)), look, look.Alpha);
        }

        if ((mode & PixelMode.Stickman) != 0)
            DrawStickman(part, x, y, ref look);

        if ((mode & PixelMode.Blend) != 0)
            Blend(x, y, look, look.Alpha);

        if ((mode & PixelMode.Add) != 0)
            Add(x, y, look, look.Alpha);

        if ((mode & PixelMode.Blob) != 0)
        {
            Pixels[y * XRes + x] = new Rgba32((byte) look.Red, (byte) look.Green, (byte) look.Blue, 255);
            BlendRing(x, y, look, 223, 112);
        }

        if ((mode & PixelMode.Glow) != 0)
            DrawGlow(x, y, look);

        if ((mode & PixelMode.Blur) != 0)
            DrawBlur(x, y, look);

        if ((mode & PixelMode.Spark) != 0)
        {
            var strength = 4 * part.Life + (float) (Random.NextUint() % 20);
            for (var reach = 0; strength > 0.5 && _budget > 0; reach++)
            {
                AddCross(x, y, reach, new ParticleLook
                {
                    Red = Math.Min(255, look.Red * (int) strength / 255),
                    Green = Math.Min(255, look.Green * (int) strength / 255),
                    Blue = Math.Min(255, look.Blue * (int) strength / 255),
                }, 255);
                strength /= 1.5f;
                _budget--;
            }
        }

        if ((mode & PixelMode.Flare) != 0)
            DrawFlare(part, x, y, look, 1.2f);

        if ((mode & PixelMode.Lflare) != 0)
            DrawFlare(part, x, y, look, 1.01f);

        if ((mode & (PixelMode.GravityIn | PixelMode.GravityOut)) != 0)
            DrawOrbits(part, x, y, look, (mode & PixelMode.GravityIn) != 0 ? Pt.PRTI : Pt.PRTO);
    }

    private void DrawGlow(int x, int y, in ParticleLook look)
    {
        var faint = 5 * look.Alpha / 255;
        if (IsInside(x, y, 5) && IsColour(look) && (uint) look.Alpha <= 255)
        {
            var at = y * XRes + x;
            Add(x, y, look, 192 * look.Alpha / 255);
            AddAt(Sides, at, Light(look, 96 * look.Alpha / 255) + Light(look, faint));
            if (Light(look, faint) != 0)
                AddAt(Faint, at, Light(look, faint));
            return;
        }

        Add(x, y, look, 192 * look.Alpha / 255);
        AddCross(x, y, 1, look, 96 * look.Alpha / 255);
        for (var i = 1; i < 6; i++)
        {
            AddCross(x, y, i, look, faint);
            for (var j = 1; j < 6 && i + j <= 7; j++)
            {
                Add(x + i, y - j, look, faint);
                Add(x - i, y + j, look, faint);
                Add(x + i, y + j, look, faint);
                Add(x - i, y - j, look, faint);
            }
        }
    }

    private void DrawBlur(int x, int y, in ParticleLook look)
    {
        if (IsInside(x, y, 3) && IsColour(look))
        {
            var at = y * XRes + x;
            var colour = Spread(look);
            Blend(x, y, look, 30);
            BlendTwiceAt(Sides, at, colour * 30, 225, colour * 20, 235);
            BlendTwiceAt(TwoAway, at, colour * 20, 235, colour * 10, 245);
            BlendAt(ThreeAway, at, colour * 20, 235);
            return;
        }

        for (var i = -3; i < 4; i++)
        {
            for (var j = -3; j < 4; j++)
            {
                var distance = Math.Abs(i) + Math.Abs(j);
                if (distance < 2)
                    Blend(x + i, y + j, look, 30);
                if (distance is > 0 and <= 3)
                    Blend(x + i, y + j, look, 20);
                if (distance == 2)
                    Blend(x + i, y + j, look, 10);
            }
        }
    }

    private void DrawFlare(in Particle part, int x, int y, in ParticleLook look, float fade)
    {
        var strength = Random.NextUint() % 20 + Math.Abs(part.Vx) * 17 + Math.Abs(part.Vy) * 17;
        Blend(x, y, look, (int) Math.Min(strength * 4, 255));
        BlendRing(x, y, look, (int) Math.Min(strength * 2, 255), (int) Math.Min(strength, 255));
        strength = Math.Min(strength, 255);
        for (var reach = 1; strength > 0.5 && _budget > 0; reach++)
        {
            AddCross(x, y, reach, look, (int) strength);
            strength /= fade;
            _budget--;
        }
    }

    private void DrawOrbits(in Particle part, int x, int y, in ParticleLook look, int portal)
    {
        PowderTables.GetOrbits(part.Life, part.Ctype, _orbitDistances, _orbitAngles);
        for (var i = 0; i < 4; i++)
        {
            var distance = _orbitDistances[i] / 16.0f;
            var angle = _orbitAngles[i] * MathF.PI / 180.0f * MathF.Sqrt(2);
            var px = x + (int) (distance * Math.Cos(angle));
            var py = y + (int) (distance * Math.Sin(angle));
            if (px > 0 && py > 0 && px < XRes && py < YRes && Typ(Sim.Map[py * XRes + px]) != portal)
                Add(px, py, look, 255 - _orbitDistances[i]);
        }
    }

    private void BlendLine(Vec2i from, Vec2i to, in ParticleLook look, int alpha)
    {
        foreach (var point in PowderLines.Between(from, to))
        {
            Blend(point.X, point.Y, look, alpha);
        }
    }

    private void DrawStickman(in Particle part, int x, int y, ref ParticleLook look)
    {
        Stickman stickman;
        if (part.Type == Pt.STKM)
            stickman = Sim.Player;
        else if (part.Type == Pt.STKM2)
            stickman = Sim.Player2;
        else if (part.Tmp >= 0 && part.Tmp < MaxFighters)
            stickman = Sim.Fighters[part.Tmp];
        else
            return;

        Rgb colour = 0x8080FF;
        if (!stickman.Fan && stickman.Elem > 0 && stickman.Elem < ElementCount)
            colour = Sim.Elements[stickman.Elem].Colour;

        var head = new ParticleLook { Red = colour.Red, Green = colour.Green, Blue = colour.Blue };
        var legs = new ParticleLook { Red = 255, Green = 255, Blue = 255 };

        // An active gravity pump is lit up.
        if (!stickman.Fan && stickman.Elem == Pt.GPMP)
        {
            head.Green = Math.Min(head.Green + 190, 255);
            head.Blue = Math.Min(head.Blue + 190, 255);
        }

        if (stickman.IsSwimming)
        {
            head.Red /= 2;
            head.Green /= 2;
            head.Blue /= 2;
        }

        look.Red = head.Red;
        look.Green = head.Green;
        look.Blue = head.Blue;

        var alpha = stickman.Elem == Pt.INVIS ? 120 : 255;
        var at = new Vec2i(x, y);
        var down = stickman.DownVec;
        if (part.Type == Pt.STKM2)
        {
            // A small circle.
            BlendLine(at + new Vec2i(-1, -2), at + new Vec2i(1, -2), head, alpha);
            BlendLine(at + new Vec2i(-1, 2), at + new Vec2i(1, 2), head, alpha);
            BlendLine(at + new Vec2i(-2, -1), at + new Vec2i(-2, 1), head, alpha);
            BlendLine(at + new Vec2i(2, -1), at + new Vec2i(2, 1), head, alpha);
        }
        else
        {
            // A diamond for fighters, and a square for the first player.
            var point = part.Type == Pt.FIGH
                ? new Vec2i(Round(down.X * 2.0f), Round(down.Y * 2.0f))
                : new Vec2i(Round((down.X - down.Y) * 2.1f), Round((down.X + down.Y) * 2.1f));
            var side = new Vec2i(point.Y, -point.X);
            for (var i = -1; i < 2; i += 2)
            {
                for (var j = -1; j < 2; j += 2)
                {
                    BlendLine(at + point * i, at + side * j, head, part.Type == Pt.FIGH ? 255 : alpha);
                }
            }
        }

        var neck = new Vec2i(Round(down.X * 3.0f), Round(down.Y * 3.0f));
        for (var leg = 0; leg < 4; leg += 2)
        {
            var knee = new Vec2i((int) stickman.Legs[leg].X, (int) stickman.Legs[leg].Y);
            var foot = new Vec2i((int) stickman.Legs[leg + 1].X, (int) stickman.Legs[leg + 1].Y);
            BlendLine(at + neck, knee, legs, alpha);
            BlendLine(knee, foot, legs, alpha);
            if (!stickman.RocketBoots)
                continue;

            var firing = (stickman.Comm & 4) != 0 || (stickman.Comm & (leg == 0 ? 1 : 2)) != 0;
            if (InBounds(foot.X, foot.Y))
            {
                Pixels[foot.Y * XRes + foot.X] = firing
                    ? new Rgba32(0, 255, 0, 255)
                    : new Rgba32(255, 0, 0, 255);
            }

            BlendRing(foot.X, foot.Y, new ParticleLook { Red = 255, Blue = 255 }, 223, 112);
        }

        if (stickman.Elem == Pt.SHLD1)
            DrawShield(stickman, x, y, neck);
    }

    private static int Round(float value) => (int) Math.Round((double) value, MidpointRounding.AwayFromZero);

    private void DrawShield(Stickman stickman, int x, int y, Vec2i neck)
    {
        var centreX = (int) ((x + stickman.Legs[1].X + stickman.Legs[3].X) / 3.0f) - neck.X;
        var centreY = (int) ((y + stickman.Legs[1].Y + stickman.Legs[3].Y) / 3.0f) - neck.Y;
        var power = Math.Clamp((int) stickman.Frames, 0, 10);
        for (var i = -9; i <= 9; i++)
        {
            for (var j = -9; j <= 9; j++)
            {
                var distance = i * i + j * j;
                if (power >= 10 && distance <= 81)
                    Blend(centreX + i, centreY + j, 200, 200, 200, 30);
                if (distance <= 64)
                    Blend(centreX + i, centreY + j, 200, 200, 200, power * 7);
            }
        }
    }

    private static int Scale(float value, float max)
    {
        return value < 0 ? 0 : value > max ? 255 : (int) (255.0f * value / max);
    }

    private void DrawAir()
    {
        if (View is not (PowderView.AlternativeVelocity or PowderView.Velocity or PowderView.Pressure or
                PowderView.Vorticity or PowderView.Heat or PowderView.DynamicHeat) ||
            View is PowderView.Heat or PowderView.DynamicHeat && !Sim.AmbientHeat)
        {
            return;
        }

        for (var y = 0; y < YCells; y++)
        {
            for (var x = 0; x < XCells; x++)
            {
                FillCell(x, y, AirColour(x, y));
            }
        }
    }

    private Rgba32 AirColour(int x, int y)
    {
        var air = Sim.Air;
        var c = y * XCells + x;
        var pressure = air.Pressure[c];
        var vx = Math.Abs(air.Vx[c]);
        var vy = Math.Abs(air.Vy[c]);
        switch (View)
        {
            case PowderView.Pressure:
                return Signed(pressure);
            case PowderView.Velocity:
                return new Rgba32((byte) Scale(vx, 8), (byte) Scale(pressure, 8), (byte) Scale(vy, 8), 255);
            case PowderView.Vorticity:
                return Signed(4 * air.VorticityAt(y, x));
            case PowderView.AlternativeVelocity:
                var red = Scale(vx, 24) + Scale(vy, 20) + (pressure > 0 ? Scale(pressure, 16) : 0);
                var green = Scale(vx, 20) + Scale(vy, 24);
                var blue = Scale(vx, 24) + Scale(vy, 20) + (pressure > 0 ? 0 : Scale(-pressure, 16));
                return new Rgba32((byte) Math.Min(red, 255), (byte) Math.Min(green, 255), (byte) Math.Min(blue, 255), 255);
            default:
                var heat = At(HeatTable, (int) ((air.Heat[c] - _coldest) / (_hottest - _coldest) * 1024));
                return new Rgba32((byte) (heat.Red * 0.7f), (byte) (heat.Green * 0.7f), (byte) (heat.Blue * 0.7f), 255);
        }
    }

    /// <summary>Red for positive numbers and blue for negative ones.</summary>
    private static Rgba32 Signed(float value)
    {
        return new Rgba32((byte) Scale(value, 8), 0, (byte) Scale(-value, 8), 255);
    }

    private void FillCell(int cellX, int cellY, Rgba32 colour)
    {
        var at = cellY * Cell * XRes + cellX * Cell;
        for (var y = 0; y < Cell; y++)
        {
            Array.Fill(Pixels, colour, at + y * XRes, Cell);
        }
    }

    private void DrawWalls()
    {
        for (var y = 0; y < YCells; y++)
        {
            for (var x = 0; x < XCells; x++)
            {
                var c = y * XCells + x;
                var wall = Sim.Walls[c];
                if (wall is 0 or >= PowderWall.Count)
                    continue;

                var glow = PowderTables.WallLooks[wall].Glow;
                var powered = Sim.WallPower[c] != 0;
                if (wall == PowderWall.Stream)
                    DrawStreamline(x, y);
                else
                    DrawWall(x, y, wall, powered, false);

                // The blob view softens the pattern it has just drawn.
                if (wall != PowderWall.Stream && (_modes & PixelMode.Blob) != 0)
                {
                    DrawWall(x, y, wall, powered, true);
                    if (wall == PowderWall.ElectricHole && powered)
                        DarkenHole(x, y);
                }

                if (!powered || glow == 0)
                    continue;

                Rgb light = glow;
                _fireRed[c] = (byte) (255 * light.Red >> 8);
                _fireGreen[c] = (byte) (255 * light.Green >> 8);
                _fireBlue[c] = (byte) (255 * light.Blue >> 8);
            }
        }
    }

    private void DrawWall(int cellX, int cellY, byte wall, bool powered, bool blobs)
    {
        var (colour, glow, style) = PowderTables.WallLooks[wall];
        for (var j = 0; j < Cell; j++)
        {
            for (var i = 0; i < Cell; i++)
            {
                var even = i % 2 == 0 && j % 2 == 0;
                uint? pixel = style switch
                {
                    1 => j % 2 == 0 && i % 2 == (j >> 1 & 1) ? colour : null,
                    2 => even ? colour : null,
                    3 => colour,
                    4 => i == j ? colour : i == j + 1 || i == 0 && j == Cell - 1 ? glow : 0x202020,
                    _ => wall switch
                    {
                        PowderWall.Electric => (i & j & 1) != 0 == powered ? colour : null,
                        PowderWall.Stasis => (i & j & 1) != 0 != powered ? colour : null,
                        PowderWall.Conductive => even ? colour : 0x808080,
                        PowderWall.ElectricHole => powered ? even && !blobs ? 0u : 0x242424 : even ? 0x242424 : null,
                        _ => null,
                    },
                };

                if (pixel is not { } value)
                    continue;

                Rgb rgb = value;
                var x = cellX * Cell + i;
                var y = cellY * Cell + j;
                if (!blobs || style == 4 && i != j)
                    Pixels[y * XRes + x] = new Rgba32(rgb.Red, rgb.Green, rgb.Blue, 255);
                else
                    BlendRing(x, y, new ParticleLook { Red = rgb.Red, Green = rgb.Green, Blue = rgb.Blue }, 112, 64);
            }
        }
    }

    private void DarkenHole(int cellX, int cellY)
    {
        for (var j = 0; j < Cell; j += 2)
        {
            for (var i = 0; i < Cell; i += 2)
            {
                Pixels[(cellY * Cell + j) * XRes + cellX * Cell + i] = new Rgba32(0, 0, 0, 255);
            }
        }
    }

    /// <summary>A line that follows the air from a streamline wall.</summary>
    private void DrawStreamline(int cellX, int cellY)
    {
        var x = cellX * Cell + Cell * 0.5f;
        var y = cellY * Cell + Cell * 0.5f;
        var lastX = (int) (x + 0.5f);
        var lastY = (int) (y + 0.5f);
        var c = cellY * XCells + cellX;
        var vx = Sim.Air.Vx[c] * 0.125f;
        var vy = Sim.Air.Vy[c] * 0.125f;
        if (vx == 0 && vy == 0)
        {
            Add(lastX, lastY, 255, 255, 255, 255);
            return;
        }

        var moved = false;
        for (var step = 0; step < 1024; step++)
        {
            var nx = (int) (x + 0.5f);
            var ny = (int) (y + 0.5f);
            moved |= nx != lastX || ny != lastY;
            if (!InBounds(nx, ny))
                break;

            Add(nx, ny, 255, 255, 255, 64);
            if (moved)
            {
                var wallX = nx / Cell;
                var wallY = ny / Cell;
                c = wallY * XCells + wallX;
                vx = Sim.Air.Vx[c] * 0.125f;
                vy = Sim.Air.Vy[c] * 0.125f;
                if (wallX != cellX && wallY != cellY && Sim.Walls[c] == PowderWall.Stream)
                    break;
            }

            x += vx;
            y += vy;
        }
    }

    /// <summary>The flash of an electromagnetic pulse.</summary>
    private void DrawEmp()
    {
        var strength = Math.Clamp(Sim.EmpDecor, 0, 40);
        if (strength == 0 || (_modes & 0xFF000000) == 0)
            return;

        var red = (int) (strength * 2.5);
        var green = (int) (100 + strength * 1.5);
        var alpha = (int) (strength / 110.0 * 255);
        for (var y = 0; y < YRes; y++)
        {
            for (var x = 0; x < XRes; x++)
            {
                Blend(x, y, red, green, 255, alpha);
            }
        }
    }

    /// <summary>Saves the picture a little darker for the persistent view to start from next time.</summary>
    private void KeepFading()
    {
        for (var i = 0; i < Pixels.Length; i++)
        {
            ref var pixel = ref Pixels[i];
            _kept[i] = new Rgba32(
                (byte) Math.Max(pixel.R - 1, 0),
                (byte) Math.Max(pixel.G - 1, 0),
                (byte) Math.Max(pixel.B - 1, 0),
                255);
        }
    }

    /// <summary>Bends the picture around strong Newtonian gravity.</summary>
    private void BendLight()
    {
        Array.Copy(Pixels, _kept, Pixels.Length);
        for (var y = 0; y < YRes; y++)
        {
            for (var x = 0; x < XRes; x++)
            {
                var c = y / Cell * XCells + x / Cell;
                var gx = Sim.GravityX[c];
                var gy = Sim.GravityY[c];
                var red = Bent(x, y, gx, gy, 0.75f);
                var green = Bent(x, y, gx, gy, 0.875f);
                var blue = Bent(x, y, gx, gy, 1.0f);
                Pixels[y * XRes + x] = red < 0 || green < 0 || blue < 0
                    ? new Rgba32(0, 0, 0, 255)
                    : new Rgba32(_kept[red].R, _kept[green].G, _kept[blue].B, 255);
            }
        }
    }

    private static int Bent(int x, int y, float gx, float gy, float strength)
    {
        var px = (int) (x - gx * strength + 0.5f);
        var py = (int) (y - gy * strength + 0.5f);
        return InBounds(px, py) ? py * XRes + px : -1;
    }

    private void AddFire(int x, int y, in ParticleLook look)
    {
        var cell = (y >> CellShift) * XCells + (x >> CellShift);
        if ((look.Mode & PixelMode.FireBlend) != 0)
            MixFire(cell, look, look.FireAlpha / 2);

        if ((look.Mode & PixelMode.FireAdd) != 0)
        {
            var alpha = look.FireAlpha / 8;
            _fireRed[cell] = (byte) Math.Min((alpha * look.FireRed >> 8) + _fireRed[cell], 255);
            _fireGreen[cell] = (byte) Math.Min((alpha * look.FireGreen >> 8) + _fireGreen[cell], 255);
            _fireBlue[cell] = (byte) Math.Min((alpha * look.FireBlue >> 8) + _fireBlue[cell], 255);
        }

        if ((look.Mode & PixelMode.FireSpark) != 0)
            MixFire(cell, look, look.FireAlpha / 4);
    }

    private void MixFire(int cell, in ParticleLook look, int alpha)
    {
        _fireRed[cell] = (byte) (alpha * look.FireRed + (255 - alpha) * _fireRed[cell] >> 8);
        _fireGreen[cell] = (byte) (alpha * look.FireGreen + (255 - alpha) * _fireGreen[cell] >> 8);
        _fireBlue[cell] = (byte) (alpha * look.FireBlue + (255 - alpha) * _fireBlue[cell] >> 8);
    }

    private void DrawFire()
    {
        // Red, green and blue in 21-bit lanes, so one multiplication lights all three.
        var any = 0UL;
        for (var c = 0; c < CellCount; c++)
        {
            any |= _fire[c] = (ulong) _fireRed[c] << 42 | (ulong) _fireGreen[c] << 21 | _fireBlue[c];
        }

        if (any == 0)
            return;

        for (var j = 0; j < YCells && !_glowOnly; j++)
        {
            for (var i = 0; i < XCells; i++)
            {
                LightCell(i, j);
            }
        }

        for (var j = 0; j < YCells; j++)
        {
            for (var i = 0; i < XCells; i++)
            {
                var c = j * XCells + i;
                var red = _fireRed[c] * 8;
                var green = _fireGreen[c] * 8;
                var blue = _fireBlue[c] * 8;
                for (var y = -1; y < 2; y++)
                {
                    for (var x = -1; x < 2; x++)
                    {
                        if (x == 0 && y == 0 || i + x < 0 || j + y < 0 || i + x >= XCells || j + y >= YCells)
                            continue;

                        var n = c + y * XCells + x;
                        red += _fireRed[n];
                        green += _fireGreen[n];
                        blue += _fireBlue[n];
                    }
                }

                _fireRed[c] = (byte) Math.Max(red / 16 - 4, 0);
                _fireGreen[c] = (byte) Math.Max(green / 16 - 4, 0);
                _fireBlue[c] = (byte) Math.Max(blue / 16 - 4, 0);
            }
        }
    }

    /// <summary>
    /// Adds the light of a cell and its neighbours to the cell's pixels. The original adds each neighbour in turn and
    /// rounds down every time; this rounds once, so a pixel can come out up to 8 levels brighter.
    /// </summary>
    private void LightCell(int cellX, int cellY)
    {
        const ulong lane = 0x1FFFFF;

        var sources = 0;
        for (var y = -1; y < 2; y++)
        {
            for (var x = -1; x < 2; x++)
            {
                var sourceX = cellX + x;
                var sourceY = cellY + y;
                if (sourceX < 0 || sourceY < 0 || sourceX >= XCells || sourceY >= YCells)
                    continue;

                var fire = _fire[sourceY * XCells + sourceX];
                if (fire == 0)
                    continue;

                _sourceFire[sources] = fire;
                _sourceAlpha[sources++] = (Cell - y * Cell) * FireSize + Cell - x * Cell;
            }
        }

        if (sources == 0)
            return;

        var row = cellY * Cell * XRes + cellX * Cell;
        for (var y = 0; y < Cell; y++)
        {
            for (var x = 0; x < Cell; x++)
            {
                var light = 0UL;
                for (var s = 0; s < sources; s++)
                {
                    light += (ulong) _fireAlpha[_sourceAlpha[s] + y * FireSize + x] * _sourceFire[s];
                }

                ref var pixel = ref Pixels[row + y * XRes + x];
                pixel.R = (byte) Math.Min(pixel.R + (uint) (light >> 42) / 0xFF, 255);
                pixel.G = (byte) Math.Min(pixel.G + (uint) (light >> 21 & lane) / 0xFF, 255);
                pixel.B = (byte) Math.Min(pixel.B + (uint) (light & lane) / 0xFF, 255);
            }
        }
    }
}
