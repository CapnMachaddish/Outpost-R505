// Ported from The Powder Toy (GPL-3.0), src/graphics/Renderer.cpp, Pixel.h and Gradient.cpp. See LICENSE.txt.

using SixLabors.ImageSharp.PixelFormats;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>Which particles show paint over them.</summary>
public enum DecorationLevel : byte
{
    Disabled,
    Enabled,
    AntiClickbait,
}

/// <summary>The original's ways of looking at the simulation.</summary>
public enum PowderView : byte
{
    AlternativeVelocity,
    Velocity,
    Pressure,
    Persistent,
    Fire,
    Blob,
    Heat,
    Fancy,
    Nothing,
    HeatGradient,
    LifeGradient,
    DynamicHeat,
    Vorticity,
    Destructibility,
}

/// <summary>Draws the simulation into <see cref="Pixels"/>.</summary>
public sealed partial class PowderRenderer
{
    private const uint Basic = 0xF000 | PixelMode.Stickman | PixelMode.Flat | PixelMode.Add | PixelMode.Blend |
                               PixelMode.Lines;
    private const uint Effects = 0xF000 | PixelMode.Stickman | 0xFF000000 | PixelMode.Spark | PixelMode.Flare |
                                 PixelMode.Lflare;
    private const uint Fires = 0xF000 | PixelMode.Stickman | PixelMode.Add | PixelMode.Blend | PixelMode.FireAdd |
                               PixelMode.FireBlend;
    private const uint Blurs = PixelMode.Glow | PixelMode.Blur;

    private static readonly uint[] Flame = Gradient(200,
        (0x000000, 0.00f), (0x60300F, 0.50f), (0xDFBF6F, 0.90f), (0xAF9F0F, 1.00f));

    private static readonly uint[] Plasma = Gradient(200,
        (0x000000, 0.00f), (0x301040, 0.25f), (0x301060, 0.50f), (0xAFFFFF, 0.90f), (0xAFFFFF, 1.00f));

    private static readonly uint[] ColdFlame = Gradient(200,
        (0x000000, 0.00f), (0x0A0917, 0.10f), (0x19163C, 0.20f), (0x28285E, 0.30f), (0x343E77, 0.40f),
        (0x49769A, 0.60f), (0x57A0B4, 0.80f), (0x5EC4C6, 1.00f));

    private static readonly uint[] Firework = Gradient(200,
        (0xFF00FF, 0.00f), (0x0000FF, 0.20f), (0x00FFFF, 0.40f), (0x00FF00, 0.60f), (0xFFFF00, 0.80f),
        (0xFF0000, 1.00f));

    private static readonly uint[] HeatTable = Gradient(1024,
        (0x2B00FF, 0.00f), (0x003CFF, 0.01f), (0x00C0FF, 0.05f), (0x00FFEB, 0.08f), (0x00FF14, 0.19f),
        (0x4BFF00, 0.25f), (0xC8FF00, 0.37f), (0xFFDC00, 0.45f), (0xFF0000, 0.71f), (0xFF00DC, 1.00f));

    public readonly Rgba32[] Pixels = new Rgba32[MaxParticles];

    public readonly PowderRandom Random = new(614);

    public DecorationLevel Decorations = DecorationLevel.Enabled;

    public PowderView View = PowderView.Fire;

    /// <summary>The simulation being drawn.</summary>
    public PowderSimulation Sim = default!;

    // What the persistent view keeps between frames, and where the fancy view bends light from.
    private readonly Rgba32[] _kept = new Rgba32[MaxParticles];
    private readonly List<int> _stickmen = new();
    private readonly int[] _orbitDistances = new int[4];
    private readonly int[] _orbitAngles = new int[4];
    private PowderView _lastView = PowderView.Fire;
    private uint _modes;
    private float _coldest = MinTemp;
    private float _hottest = MaxTemp;

    // Upper bound on the costly spark and flare effects in a frame.
    private int _budget;

    public PowderRenderer()
    {
        PrepareFire();
    }

    public static Rgb FlameAt(int index) => At(Flame, index);

    public static Rgb PlasmaAt(int index) => At(Plasma, index);

    public static Rgb ClfmAt(int index) => At(ColdFlame, index);

    public static Rgb FirwAt(int index) => At(Firework, index);

    private static Rgb At(uint[] table, int index) => table[Math.Clamp(index, 0, table.Length - 1)];

    /// <summary>A colour table interpolated between stops.</summary>
    public static uint[] Gradient(int size, params (uint Colour, float Point)[] stops)
    {
        var table = new uint[size];
        var stop = -1;
        for (var i = 0; i < size; i++)
        {
            var point = i / (float) size;
            while (stop < stops.Length - 1 && stops[stop + 1].Point <= point)
            {
                stop++;
            }

            if (stop < 0 || stop >= stops.Length - 1)
                continue;

            var (left, from) = stops[stop];
            var (right, to) = stops[stop + 1];
            var alpha = (uint) ((point - from) / (to - from) * 0xFF) & 0xFF;
            for (var shift = 0; shift <= 16; shift += 8)
            {
                var mixed = (alpha * (right >> shift & 0xFF) + (0xFF - alpha) * (left >> shift & 0xFF)) / 0xFF;
                table[i] |= mixed << shift;
            }
        }

        return table;
    }

    public void Render(PowderSimulation sim)
    {
        Sim = sim;
        if (View != _lastView)
        {
            _lastView = View;
            if (!KeepFire)
                ClearFire();

            Array.Fill(_kept, new Rgba32(0, 0, 0, 255));
        }

        _modes = View switch
        {
            PowderView.Fire => Fires | PixelMode.FireSpark | Effects | Basic,
            PowderView.Blob => Fires | PixelMode.FireSpark | Effects | PixelMode.Blob,
            PowderView.Fancy => Fires | PixelMode.FireSpark | Blurs | Effects | Basic,
            PowderView.Heat or PowderView.DynamicHeat or PowderView.Nothing or PowderView.HeatGradient or
                PowderView.LifeGradient or PowderView.Destructibility => Basic,
            _ => Effects | Basic,
        };

        if (View == PowderView.Persistent)
            Array.Copy(_kept, Pixels, Pixels.Length);
        else
            Array.Fill(Pixels, new Rgba32(0, 0, 0, 255));

        FindHeatRange();
        DrawAir();
        DrawWalls();
        DrawParticles();
        if (View == PowderView.Persistent)
            KeepFading();

        if ((_modes & PixelMode.Fire) != 0)
            DrawFire();

        DrawEmp();
        if (View == PowderView.Fancy && sim.NewtonianGravity)
            BendLight();
    }

    private bool _glowOnly;
    private bool _plainView;
    private uint[] _plain = Array.Empty<uint>();

    /// <summary>
    /// Lets fire and glows build up by one frame without drawing. They build up the same way in the fire, blob and fancy
    /// views, so one build-up serves all three.
    /// </summary>
    public void Glow(PowderSimulation sim, bool restart)
    {
        Sim = sim;
        View = PowderView.Fire;
        if (restart)
            ClearFire();

        _modes = Fires | PixelMode.FireSpark | Effects | Basic;
        _glowOnly = true;
        DrawWalls();
        DrawParticles();
        DrawFire();
        _glowOnly = false;
    }

    /// <summary>Whether fire carries over to the next frame when the view changes, for pictures of several views.</summary>
    public bool KeepFire;

    /// <summary>The colours of elements that are a plain dot in most views, or 0 for the others.</summary>
    private uint[] FindPlain(PowderElement[] elements)
    {
        const uint special = Props.Gas | Props.Radioactive | Props.HotGlow;
        var plain = new uint[elements.Length];
        for (var type = 1; type < elements.Length; type++)
        {
            var element = elements[type];
            if (element.Graphics == null && (element.Properties & special) == 0)
                plain[type] = new Rgba32((byte) (element.Colour >> 16), (byte) (element.Colour >> 8), (byte) element.Colour, 255).PackedValue;
        }

        return plain;
    }

    private void DrawParticles()
    {
        if (_plain.Length == 0)
            _plain = FindPlain(Sim.Elements);

        _plainView = (_modes & (PixelMode.Blob | PixelMode.Blur)) == 0 && View is not (PowderView.Heat or
            PowderView.DynamicHeat or PowderView.LifeGradient or PowderView.HeatGradient or PowderView.Destructibility);
        var decorated = Decorations == DecorationLevel.Disabled ? 0u : 0xFF000000u;

        var parts = Sim.Parts;
        _budget = 1000000;
        _stickmen.Clear();
        for (var i = 0; i < Sim.Active; i++)
        {
            ref var part = ref parts[i];
            if (part.Type == 0)
                continue;

            if ((_plainView || _glowOnly) && _plain[part.Type] != 0 && (_glowOnly || (part.Dcolour & decorated) == 0))
            {
                var x = (int) (part.X + 0.5f);
                var y = (int) (part.Y + 0.5f);
                if (_glowOnly || !InBounds(x, y))
                    continue;

                var over = Typ(Sim.Photons[y * XRes + x]);
                if (over == 0 || over is Pt.STKM or Pt.STKM2 or Pt.FIGH || (Sim.Elements[part.Type].Properties & Props.Energy) != 0)
                    Pixels[y * XRes + x].PackedValue = _plain[part.Type];
            }
            else if (part.Type is Pt.STKM or Pt.STKM2 or Pt.FIGH)
                _stickmen.Add(i);
            else
                DrawParticle(ref part);
        }

        foreach (var i in _stickmen)
        {
            DrawParticle(ref parts[i]);
        }
    }

    private void DrawParticle(ref Particle part)
    {
        var x = (int) (part.X + 0.5f);
        var y = (int) (part.Y + 0.5f);
        if (!InBounds(x, y))
            return;

        var element = Sim.Elements[part.Type];
        var over = Typ(Sim.Photons[y * XRes + x]);
        if (over != 0 && over is not (Pt.STKM or Pt.STKM2 or Pt.FIGH) && (element.Properties & Props.Energy) == 0)
            return;

        var look = new ParticleLook
        {
            Mode = PixelMode.Flat,
            Alpha = 255,
            Red = (int) (element.Colour >> 16 & 0xFF),
            Green = (int) (element.Colour >> 8 & 0xFF),
            Blue = (int) (element.Colour & 0xFF),
        };

        if (element.Graphics != null)
            element.Graphics(this, ref part, x, y, ref look);
        else if ((element.Properties & (Props.Gas | Props.Liquid | Props.Radioactive)) != 0)
            PowderElements.DefaultGraphics(this, ref part, x, y, ref look);

        if ((element.Properties & Props.HotGlow) != 0 && part.Temp > element.HighTemperature - 800.0f)
            AddHotGlow(element, part.Temp, ref look);

        if ((look.Mode & PixelMode.FireAdd) != 0 && (_modes & PixelMode.FireAdd) == 0)
            look.Mode |= PixelMode.Glow;
        if ((look.Mode & PixelMode.FireBlend) != 0 && (_modes & PixelMode.FireBlend) == 0)
            look.Mode |= PixelMode.Blur;
        if ((look.Mode & PixelMode.Blur) != 0 && (_modes & PixelMode.Blur) == 0)
            look.Mode |= PixelMode.Flat;
        if ((look.Mode & PixelMode.Glow) != 0 && (_modes & PixelMode.Glow) == 0)
            look.Mode |= PixelMode.Blend;
        if ((_modes & PixelMode.Blob) != 0)
            look.Mode |= PixelMode.Blob;

        look.Mode &= _modes;
        Recolour(element, part, ref look);

        look.Red = Math.Clamp(look.Red, 0, 255);
        look.Green = Math.Clamp(look.Green, 0, 255);
        look.Blue = Math.Clamp(look.Blue, 0, 255);
        look.Alpha = Math.Clamp(look.Alpha, 0, 255);
        look.FireRed = Math.Clamp(look.FireRed, 0, 255);
        look.FireGreen = Math.Clamp(look.FireGreen, 0, 255);
        look.FireBlue = Math.Clamp(look.FireBlue, 0, 255);
        look.FireAlpha = Math.Clamp(look.FireAlpha, 0, 255);

        if (_glowOnly)
        {
            if (look.FireAlpha != 0 && (look.Mode & PixelMode.Fire) != 0)
                AddFire(x, y, look);

            return;
        }

        if ((look.Mode & PixelMode.Flat) != 0)
            Pixels[y * XRes + x] = new Rgba32((byte) look.Red, (byte) look.Green, (byte) look.Blue, 255);

        const uint special = PixelMode.All & ~PixelMode.Flat | PixelMode.Lines | PixelMode.GravityIn |
                             PixelMode.GravityOut;
        if ((look.Mode & special) != 0)
            DrawEffects(part, x, y, look);

        if (look.FireAlpha != 0 && (look.Mode & PixelMode.Fire) != 0)
            AddFire(x, y, look);
    }

    /// <summary>Colours for the heat, life and other views, and paint.</summary>
    private void Recolour(PowderElement element, in Particle part, ref ParticleLook look)
    {
        switch (View)
        {
            case PowderView.Heat:
            case PowderView.DynamicHeat:
                var heat = At(HeatTable, (int) ((part.Temp - _coldest) / (_hottest - _coldest) * 1024));
                look.Red = look.FireRed = heat.Red;
                look.Green = look.FireGreen = heat.Green;
                look.Blue = look.FireBlue = heat.Blue;
                look.FireAlpha = 255;
                Flatten(ref look);
                return;
            case PowderView.LifeGradient:
                var life = part.Life < 5 ? part.Life : (int) Math.Sqrt(part.Life);
                look.Red = look.Green = look.Blue = (int) (Math.Sin(0.4f * life) * 100 + 128);
                Flatten(ref look);
                return;
            case PowderView.Destructibility:
                var score = DestructibilityScore(part.Type, element);
                look.Red = look.Green = look.Blue = score < 100 ? (int) (score * 1.3f) : 255;
                look.Mode = PixelMode.Flat;
                return;
        }

        var paint = (int) (part.Dcolour >> 24);
        if (Decorations == DecorationLevel.AntiClickbait)
            paint = paint >= 250 && (part.Dcolour & 0xFF) <= 5 && (part.Dcolour >> 8 & 0xFF) <= 5 && (part.Dcolour >> 16 & 0xFF) <= 5 ? 255 : 0;

        if (Decorations != DecorationLevel.Disabled && paint != 0)
        {
            paint++;
            var red = (int) (part.Dcolour >> 16 & 0xFF);
            var green = (int) (part.Dcolour >> 8 & 0xFF);
            var blue = (int) (part.Dcolour & 0xFF);
            if ((look.Mode & PixelMode.NoDecoration) == 0)
            {
                look.Red = paint * red + (256 - paint) * look.Red >> 8;
                look.Green = paint * green + (256 - paint) * look.Green >> 8;
                look.Blue = paint * blue + (256 - paint) * look.Blue >> 8;
            }

            if ((look.Mode & PixelMode.DecorateFire) != 0)
            {
                look.FireRed = paint * red + (256 - paint) * look.FireRed >> 8;
                look.FireGreen = paint * green + (256 - paint) * look.FireGreen >> 8;
                look.FireBlue = paint * blue + (256 - paint) * look.FireBlue >> 8;
            }
        }

        if (View != PowderView.HeatGradient)
            return;

        var wave = Math.Sin(0.05f * (int) (part.Temp - 40)) * 16;
        look.Red = (int) (wave + look.Red);
        look.Green = (int) (wave + look.Green);
        look.Blue = (int) (wave + look.Blue);
        if ((look.Mode & (PixelMode.Fire | PixelMode.Glow)) != 0)
            look.Mode = look.Mode & ~(PixelMode.Fire | PixelMode.Glow) | PixelMode.Blur;
    }

    /// <summary>Draws fire and glows as plain pixels, so that the colour means something.</summary>
    private static void Flatten(ref ParticleLook look)
    {
        const uint both = PixelMode.Blend | PixelMode.Add;
        look.Alpha = 255;
        if ((look.Mode & (PixelMode.Fire | PixelMode.Glow)) != 0)
            look.Mode = look.Mode & ~(PixelMode.Fire | PixelMode.Glow) | PixelMode.Blur;
        else if ((look.Mode & both) == both)
            look.Mode = look.Mode & ~both | PixelMode.Flat;
        else if (look.Mode == 0)
            look.Mode |= PixelMode.Flat;
    }

    private static void AddHotGlow(PowderElement element, float temp, ref ParticleLook look)
    {
        var start = element.HighTemperature - 800.0f;
        var gradient = Math.PI / (2 * element.HighTemperature - start);
        var heat = (int) (temp > element.HighTemperature ? element.HighTemperature - start : temp - start);
        look.Red += (int) (Math.Sin(gradient * heat) * 226);
        look.Green += (int) (-Math.Sin(gradient * heat * 4.55) * 34);
        look.Blue += (int) (-Math.Sin(gradient * heat * 2.22) * 64);
    }

    /// <summary>How hard an element is to destroy, from 0 to 100.</summary>
    private static float DestructibilityScore(int type, PowderElement element)
    {
        if (type is Pt.CLNE or Pt.PCLN)
            return 100;

        var properties = element.Properties;
        if ((properties & Props.Energy) != 0)
            return 10;
        if ((properties & Props.Gas) != 0)
            return 20;
        if ((properties & Props.Liquid) != 0)
            return 30;
        if ((properties & Props.Powder) != 0)
            return 40;
        if (element.Flammable > 0)
            return 50;
        if (element.HighPressureTransition != NoTransition || element.LowPressureTransition != NoTransition)
            return 60;
        if (element.HighTemperatureTransition != NoTransition || element.LowTemperatureTransition != NoTransition)
            return 70;
        if (element.Hardness > 0)
            return 80;

        return type is Pt.VIBR or Pt.RSSS or Pt.HEAC ? 90 : 100;
    }

    /// <summary>The temperatures the heat views colour between; the dynamic one follows what is on screen.</summary>
    private void FindHeatRange()
    {
        if (View != PowderView.DynamicHeat)
        {
            _coldest = MinTemp;
            _hottest = MaxTemp;
            return;
        }

        var low = MaxTemp;
        var high = MinTemp;
        for (var i = 0; i < Sim.Active; i++)
        {
            ref var part = ref Sim.Parts[i];
            if (part.Type == 0 || Sim.Elements[part.Type].HeatConduct == 0)
                continue;

            low = Math.Min(low, part.Temp);
            high = Math.Max(high, part.Temp);
        }

        if (Sim.AmbientHeat)
        {
            foreach (var temp in Sim.Air.Heat)
            {
                low = Math.Min(low, temp);
                high = Math.Max(high, temp);
            }
        }

        // Widen at once, but narrow slowly so that the colours don't flash.
        high = Math.Max(high, _hottest - (_hottest - high) * 0.05f);
        low = Math.Min(low, _coldest + (low - _coldest) * 0.05f);
        _hottest = Math.Min(MaxTemp, Math.Max(high, low + 1));
        _coldest = Math.Max(MinTemp, Math.Min(low, _hottest - 1));
    }
}
