using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Utility;

namespace Content.Shared._WG.CharacterSize;

/// <summary>Largest frame on each axis before the character sliders are applied.</summary>
public readonly record struct CharacterFrame(int Width, int Height)
{
    /// <summary>The 200% slider ceiling applies even when the drawing is smaller than a stock frame.</summary>
    public static readonly CharacterFrame Minimum = new(BodyRigRules.FrameSize, BodyRigRules.FrameSize);

    /// <summary>A custom rig replaces the standard species and marking layers.</summary>
    public static CharacterFrame For(BodyRigData? rig, HumanoidCharacterAppearance? appearance)
    {
        if (rig != null)
            return BodyRigSize.Snapshot(rig).Frame;

        return appearance == null
            ? Minimum
            : Standard(appearance.Markings, appearance.HairStyleId, appearance.FacialHairStyleId);
    }

    /// <summary>
    /// The body's frame and what its markings draw beyond it, each sheet centred on the body. Include hair when it is
    /// stored separately from the profile's other markings.
    /// </summary>
    public static CharacterFrame Standard(IEnumerable<Marking> markings, string? hair = null, string? beard = null)
    {
        var manager = IoCManager.Resolve<MarkingManager>();
        const float half = BodyRigRules.FrameSize / 2f;
        var (left, top, right, bottom) = (half, half, half, half);
        Include(hair);
        Include(beard);
        foreach (var marking in markings)
            Include(marking.MarkingId);

        return new(Fit(left + right), Fit(top + bottom));

        void Include(string? id)
        {
            if (id == null || !manager.Markings.TryGetValue(id, out var marking))
                return;

            foreach (var sprite in marking.Sprites)
            {
                if (sprite is not SpriteSpecifier.Rsi rsi)
                    continue;

                var (l, t, r, b) = Reach(rsi);
                (left, top, right, bottom) = (Math.Max(left, l), Math.Max(top, t), Math.Max(right, r), Math.Max(bottom, b));
            }
        }

        static int Fit(float span) => Math.Clamp((int) MathF.Ceiling(span - 0.01f), BodyRigRules.FrameSize, BodyRigRules.MaxCanvas);
    }

    /// <summary>
    /// How far a marking sprite draws from the body's centre on each side, in body pixels. An oversized sheet counts
    /// only its drawn pixels; a state missing from <see cref="MarkingArt"/> counts its whole sheet.
    /// </summary>
    public static (float Left, float Top, float Right, float Bottom) Reach(SpriteSpecifier.Rsi rsi)
    {
        var sheet = Layer(rsi.RsiPath);
        var (x0, y0, x1, y1) = MarkingArt.Bounds.TryGetValue($"{rsi.RsiPath.CanonPath}/{rsi.RsiState}", out var drawn)
            ? drawn
            : (0, 0, sheet.Width, sheet.Height);
        var scale = sheet.LayerScale;
        float midX = sheet.Width / 2f, midY = sheet.Height / 2f;
        return ((midX - x0) * scale, (midY - y0) * scale, (x1 - midX) * scale, (y1 - midY) * scale);
    }

    /// <summary>Fit oversized wing art to the frame even at the minimum slider setting.</summary>
    public float LayerScale => Math.Min(1f, (float) BodyRigRules.MaxCanvas / Math.Max(Width, Height));

    /// <summary>The packaged server has no textures. The client test checks these exceptions against the RSIs.</summary>
    public static CharacterFrame Layer(ResPath path)
    {
        return path.CanonPath switch
        {
            "Einstein-Engines/Mobs/Customization/Oni/oni_horns48x48.rsi" => new(48, 48),
            "_Bubber/wings.rsi" => new(45, 34),
            "_DV/Mobs/Customization/Harpy/harpy_tails36x32.rsi" => new(36, 32),
            "_Goobstation/Mobs/Customization/IPCwings.rsi" => new(96, 32),
            "_HL/Mobs/Customization/Reptilian/naga.rsi" => new(64, 32),
            "_SimpleStation/Mobs/Customization/wings96x34.rsi" => new(96, 34),
            "_Starlight/Mobs/Customization/shadekin/tails64x32.rsi" => new(64, 32),
            "_WG/Genitals/Mobs/Customization/TailSplit/_Bubber/wings.rsi" => new(45, 34),
            "_WG/Genitals/Mobs/Customization/TailSplit/_EE/Mobs/Customization/Harpy/harpy_tails48x48.rsi" => new(48, 48),
            "_WG/Genitals/Mobs/Customization/TailSplit/_HL/Mobs/Customization/Shadekin/shadekintails64x32.rsi" => new(64, 32),
            "_WG/Genitals/Mobs/Customization/TailSplit/_Starlight/Mobs/Customization/shadekin/tails64x32.rsi" => new(64, 32),
            "_WG/Genitals/Mobs/Customization/TailSplit/_White/Mobs/Customization/reptilian_64x32.rsi" => new(64, 32),
            "_WG/MeridianMarkings/accessories_32x48.rsi" => new(32, 48),
            "_WG/MeridianMarkings/ears_32x48.rsi" => new(32, 48),
            "_WG/MeridianMarkings/hair_32x48.rsi" => new(32, 48),
            "_WG/MeridianMarkings/horns_32x48.rsi" => new(32, 48),
            "_WG/MeridianMarkings/tails_48x32.rsi" => new(48, 32),
            "_WG/MeridianMarkings/tails_64x32.rsi" => new(64, 32),
            "_WG/MeridianMarkings/wings_48x32.rsi" => new(48, 32),
            "_WG/Moyo/Mobs/Customization/moyo_rhinophores.rsi" => new(48, 48),
            "_WG/Moyo/Mobs/Customization/moyo_tail_ribbon.rsi" => new(64, 32),
            _ => new(BodyRigRules.FrameSize, BodyRigRules.FrameSize),
        };
    }
}
