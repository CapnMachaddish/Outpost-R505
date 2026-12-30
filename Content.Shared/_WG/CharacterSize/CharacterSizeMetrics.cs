using Content.Shared._WG.BodyRig;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.CharacterSize;

/// <summary>Size bands shown in the creator and on examination.</summary>
public enum SizeCategory : byte
{
    Tiny,
    Small,
    Average,
    Large,
    Huge,
    Massive,
}

/// <summary>Unscaled measurements over four facings, excluding decoration from solid pixels and spans.</summary>
public readonly record struct BodyMeasurements(int Pixels, int Solid, int Width, int Height)
{
    /// <summary>Visible art including decorations, independent of the physical spans used for gameplay.</summary>
    public CharacterFrame Frame { get; init; } = new(Math.Max(BodyRigRules.FrameSize, Width), Math.Max(BodyRigRules.FrameSize, Height));

    /// <summary>A stock body uses its own species physics at unit scale.</summary>
    public static readonly BodyMeasurements Standard = new(1046, 1046, 16, 30);

    /// <summary>Apply each profile slider once, before rounding or limiting any modifier.</summary>
    public CharacterSizeMetrics Scale(float width, float height)
        => Scale(CharacterScale.Clamp(width, height, Frame));

    /// <summary>Reuse the validated slider pair that was applied to the sprite.</summary>
    public CharacterSizeMetrics Scale((float Width, float Height) sliders)
    {
        var (width, height) = sliders;
        var scale = width * height;
        // Ornament can add bulk, but never more than the body underneath it.
        var bulk = Solid + Math.Min(Solid, (Pixels - Solid) * 0.4f);
        return new CharacterSizeMetrics(Pixels * scale / Standard.Pixels, bulk * scale / Standard.Pixels,
            width * Width / Standard.Width, height * Height / Standard.Height);
    }
}

/// <summary>Dimensions relative to baseline. The server and editor use the same modifiers.</summary>
/// <param name="Density">
/// The creator's density. Weight, hunger, slips, falls, climbing, footsteps and being dragged follow it. What decides a
/// fight (stamina, reach, shoves, grabs, toughness, bleeding, speed and gear slowdown) goes by size alone.
/// </param>
[Serializable, NetSerializable]
public readonly record struct CharacterSizeMetrics(float Area, float Bulk, float Width, float Height, float Density = 1f)
{
    /// <summary>Unmodified species baseline.</summary>
    public static readonly CharacterSizeMetrics Standard = new(1, 1, 1, 1);

    /// <summary>Physical category, excluding excess decoration.</summary>
    public SizeCategory Category => Bulk switch
    {
        < 0.65f => SizeCategory.Tiny,
        < 0.85f => SizeCategory.Small,
        < 1.2f => SizeCategory.Average,
        < 1.6f => SizeCategory.Large,
        < 2.25f => SizeCategory.Huge,
        _ => SizeCategory.Massive,
    };

    /// <summary>Physical mass: what the size comes to, times the density.</summary>
    public float Mass => Math.Min(3f, SizeMass * Density);

    /// <summary>What the density adds to or takes from an ordinary body.</summary>
    private float Heavy => Density - 1f;

    /// <summary>Quarter steps through twice normal mass, then a soft cap at three times normal.</summary>
    private float SizeMass => Bulk > 2f
        ? 3f - 1f / (Bulk - 1f)
        : Math.Max(0.5f, MathF.Round(Bulk * 4f) / 4f);

    /// <summary>Radius for targeting, including visible decorations.</summary>
    public float Radius(float species)
    {
        var girth = Math.Max(0.75f, 1f + MathF.Round((MathF.Sqrt(Area) - 1f) / 0.15f) * 0.15f);
        return Math.Clamp(species * girth, Math.Min(species, 0.25f), Math.Max(species, 0.65f));
    }

    /// <summary>Estimated stature at a 1.8 metre baseline.</summary>
    public int Centimetres => (int) MathF.Round(180f * Height);

    /// <summary>Tank air and propellant usage. A large body uses at most a fifth more.</summary>
    public float Needs => MassDelta < 0f ? 1f + MassDelta * 0.5f : 1f + Growth * 0.2f;

    /// <summary>Food and water usage. A large body uses at most half as much again, and a dense one a tenth on top.</summary>
    public float Appetite => (MassDelta < 0f ? 1f + MassDelta * 0.5f : 1f + Growth * 0.5f) * (1f + Heavy * 0.5f);

    // Mass change for the trade-offs: stepped above the species, capped at double mass even for the largest custom
    // bodies, and a smooth curve below it that reaches a quarter less at the smallest slider size.
    private float MassDelta => Shrink > 0f ? -0.25f * Shrink : Math.Max(0f, Math.Min(SizeMass, 2f) - 1f);

    /// <summary>Bulk below which a body counts as small. A slightly slim body is ordinary.</summary>
    private const float SmallBulk = 0.85f;

    /// <summary>Bulk of a stock body at the smallest slider size, 80% by 80%.</summary>
    private const float SmallestBulk = 0.64f;

    /// <summary>Progress from an ordinary body to the smallest slider size, from 0 to 1, and up to 2 for smaller drawn bodies.</summary>
    public float Shrink => Math.Clamp((SmallBulk - Bulk) / (SmallBulk - SmallestBulk), 0f, 2f);

    /// <summary>Mass of a stock body at 200% height and width.</summary>
    private const float LargestMass = 8f / 3f;

    /// <summary>Progress from the species baseline to the largest stock frame, from 0 to 1.</summary>
    public float Growth => Math.Clamp((SizeMass - 1f) / (LargestMass - 1f), 0f, 1f);

    /// <summary>Stamina capacity relative to the species and its other modifiers.</summary>
    public float Stamina => 1f + Growth * 0.2f;

    /// <summary>Fraction of each worn or held item's normal slowdown: a tenth more at the smallest slider size.</summary>
    public float Burden => MassDelta < 0f ? 1f - MassDelta * 0.4f : 1f - Growth * 0.3f;

    /// <summary>
    /// Weight when handling another body or being handled, relative to the species: the stepped mass above it and the
    /// smooth curve below it, down to half at the smallest drawn bodies.
    /// </summary>
    public float Bodyweight => MassDelta < 0f ? 1f + MassDelta : Math.Max(1f, SizeMass);

    /// <summary>Fraction of a dragged object's slowdown: a tenth more at the smallest slider size, less for a larger body.</summary>
    public float Haul => MassDelta < 0f ? 1f - MassDelta * 0.4f : 1f / Math.Max(1f, SizeMass);

    /// <summary>Melee reach. A large body reaches up to a fifth further.</summary>
    public float Reach => 1f + Growth * 0.2f;

    /// <summary>
    /// How much faster each wound bleeds: up to a tenth at the largest frame. A larger body holds more blood than that,
    /// so it still takes longer to bleed out.
    /// </summary>
    public float Bleeding => 1f + Growth * 0.1f;

    /// <summary>A carrier with this many times a patient's mass, about a third taller, carries them in one hand.</summary>
    public const float OneHandCarry = 1.75f;

    /// <summary>Hands a carrier needs for a patient: just one when it has <see cref="OneHandCarry"/> times their mass.</summary>
    public static int CarryHands(int required, float carrier, float patient)
    {
        return patient > 0f && carrier >= patient * OneHandCarry ? Math.Min(required, 1) : required;
    }

    /// <summary>Speed while peckish or thirsty, or while starving or parched, on top of the usual slowdown.</summary>
    public float HungerSpeed(bool severe) => 1f - Growth * (severe ? 0.2f : 0.1f);

    /// <summary>Trauma, blood and limb toughness for a body hit in a circle wider than its species'.</summary>
    public static float Toughness(float hit, float species)
    {
        return species > 0f && hit > species ? 1f + 0.3f * (hit / species - 1f) : 1f;
    }

    /// <summary>Stomach volume grows by at most twenty percent; a small body keeps its species' stomach.</summary>
    public float Stomach => 1f + Math.Max(0f, MassDelta) * 0.2f;

    /// <summary>Linear print size and lateral spacing. Ornaments never widen a footprint.</summary>
    public float Footprint => Math.Clamp(MathF.Round(MathF.Sqrt(Width * Height), 1), 0.8f, 1.5f);

    /// <summary>How far the next footprint lands from the previous one.</summary>
    public float Stride => Math.Clamp(1f + (Height - 1f) * 0.4f, 0.8f, 1.4f);

    /// <summary>Compare standing heights symmetrically, ignoring minor differences.</summary>
    public string? HeightDescription(CharacterSizeMetrics observer)
    {
        if (Height <= 0f || observer.Height <= 0f)
            return null;

        var ratio = Math.Max(Height, observer.Height) / Math.Min(Height, observer.Height);
        return ratio switch
        {
            >= 1.75f => Height > observer.Height ? "wg-size-towers" : "wg-size-waist",
            >= 1.3f => Height > observer.Height ? "wg-size-much-taller" : "wg-size-much-shorter",
            >= 1.1f => Height > observer.Height ? "wg-size-taller" : "wg-size-shorter",
            _ => null,
        };
    }

    /// <summary>Acceleration when positioning an object being pulled.</summary>
    public float ObjectPush => 1f + Math.Max(0f, MassDelta) * 0.2f;

    /// <summary>Initial speed after losing footing.</summary>
    public float SlipMomentum => 1f + (MassDelta + Heavy) * 0.1f;

    /// <summary>Damage to the falling character on a hard landing.</summary>
    public float FallImpact => 1f + (MassDelta + Heavy) * 0.2f;

    /// <summary>Contribution to a shove contest against a baseline opponent.</summary>
    public float Resistance => (MassDelta > 0f ? SizeMass - 1f : MassDelta) * 0.15f;

    // Leave ordinary variation alone, then interpolate continuously to the extremes.
    private float Load => Math.Clamp(Bulk - Math.Clamp(Bulk, 0.85f, 1.2f), -0.5f, 1.8f);

    /// <summary>Acceleration and braking, including in zero gravity. A large body loses at most a tenth.</summary>
    public float Agility => 1f - Load * (Load < 0 ? 0.3f : 0.055f);

    /// <summary>Time spent climbing and entering vents.</summary>
    public float Effort => 1f + Load * (Load < 0 ? 0.4f : 0.3f) + Heavy * 0.3f;

    /// <summary>Relative footstep amplitude before footwear and terrain.</summary>
    public float Footfall => 1f + Load * (Load < 0 ? 0.7f : 0.33f) + Heavy * 0.33f;

    /// <summary>Whether the body can enter a vent it already has access to.</summary>
    public bool FitsVent => Width < 1.4f;

    /// <summary>Lost headroom under a ceiling, from 216 cm up to 360 cm. Affects rest, balance and lockers, not speed.</summary>
    public float HeadroomPenalty => Math.Clamp((Height - 1.2f) / 0.8f, 0f, 1f);

    /// <summary>Whether a standard indoor locker is too short.</summary>
    public bool TooTallForLocker => Height >= 1.6f;

    /// <summary>Tall, narrow bodies lose up to eight percentage points of shove resistance.</summary>
    public float Imbalance => 0.08f * Math.Min(HeadroomPenalty, Math.Clamp((Height - Width) / 0.4f, 0f, 1f));

    /// <summary>Whether an ordinary locker is too small even when empty.</summary>
    public bool NeedsRoomyLocker => Category >= SizeCategory.Huge;

    /// <summary>Space used in ordinary lockers, in half-person units.</summary>
    public int StorageUnits => Category switch
    {
        SizeCategory.Tiny => 1,
        SizeCategory.Large => 3,
        >= SizeCategory.Huge => 4,
        _ => 2,
    };
}

/// <summary>Copy measurements alongside an appearance without decoding the sprite again.</summary>
[ByRefEvent]
public readonly record struct SizeCopiedEvent(EntityUid Source);
