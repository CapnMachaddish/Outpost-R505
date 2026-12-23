using Content.Client._WG.PowderToy.Engine;
using Content.Shared._WG.PowderToy;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.PowderToy;

/// <summary>A copy of the screen, ready to share.</summary>
public sealed class PowderToyShot
{
    public required byte[] Save { get; init; }

    /// <summary>Red, green and blue bytes of a small picture in the Fire view.</summary>
    public required byte[] Picture { get; init; }

    public required int Particles { get; init; }
}

public sealed partial class PowderToySession
{
    /// <summary>Saves the screen between ticks and hands it over on the simulation's worker.</summary>
    public void Capture(Action<PowderToyShot> done)
    {
        Edit(sim =>
        {
            var renderer = new PowderRenderer { KeepFire = true };
            for (var pass = 0; pass < GlowPasses; pass++)
            {
                renderer.Glow(sim, pass == 0);
            }

            renderer.Render(sim);
            var small = new Rgba32[ThumbnailWidth * ThumbnailHeight];
            ShrinkTo(renderer.Pixels, small);
            var picture = new byte[small.Length * 3];
            for (var i = 0; i < small.Length; i++)
            {
                picture[i * 3] = small[i].R;
                picture[i * 3 + 1] = small[i].G;
                picture[i * 3 + 2] = small[i].B;
            }

            done(new PowderToyShot { Save = PowderSave.Write(sim), Picture = picture, Particles = sim.ParticleCount });
        });
    }
}
