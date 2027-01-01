using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BodyRig;

// What a body comes to in play, for its player to read before it is worn. It asks what the game goes by, so the two agree.
public sealed partial class BodyRigShapeSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The limbs a species lacking one of its own is given.</summary>
    public static readonly Dictionary<(BodyPartType Type, BodyPartSymmetry Side), EntProtoId> HumanLimbs = new()
    {
        [(BodyPartType.Arm, BodyPartSymmetry.Left)] = "LeftArmHuman",
        [(BodyPartType.Arm, BodyPartSymmetry.Right)] = "RightArmHuman",
        [(BodyPartType.Hand, BodyPartSymmetry.Left)] = "LeftHandHuman",
        [(BodyPartType.Hand, BodyPartSymmetry.Right)] = "RightHandHuman",
        [(BodyPartType.Leg, BodyPartSymmetry.Left)] = "LeftLegHuman",
        [(BodyPartType.Leg, BodyPartSymmetry.Right)] = "RightLegHuman",
        [(BodyPartType.Foot, BodyPartSymmetry.Left)] = "LeftFootHuman",
        [(BodyPartType.Foot, BodyPartSymmetry.Right)] = "RightFootHuman",
        [(BodyPartType.Tail, BodyPartSymmetry.None)] = "WGBodyRigTail",
        [(BodyPartType.Segment, BodyPartSymmetry.None)] = "WGBodyRigSegment",
    };

    /// <summary>The least of a limb's toughness that is left when a body has a lot of them.</summary>
    private const float MinShare = 0.25f;

    /// <summary>The radius of most species, for one that isn't known.</summary>
    private const float UsualRadius = 0.35f;

    /// <summary>
    /// What is left of each limb's toughness: 1, or less where a body's arms, hands, legs and feet together would take
    /// more than a human's.
    /// </summary>
    public float LimbShare(BodyRigData rig)
    {
        var human = 0f;
        var own = 0f;
        foreach (var (type, side) in HumanLimbs.Keys)
        {
            // A human has no tail or segment to compare them with, so they don't weaken the other limbs.
            if (type is BodyPartType.Tail or BodyPartType.Segment)
                continue;

            var stock = Stock(type, side);
            human += stock;
            foreach (var part in BodyRigRules.Limbs(rig, type, side))
            {
                own += stock * BodyRigSize.Toughness(rig.Parts[part]);
            }
        }

        return own > human && human > 0f ? Math.Max(MinShare, human / own) : 1f;
    }

    /// <summary>
    /// What is left of one part's toughness. Tails and segments come on top of a human's limbs: they weaken none, and
    /// none weakens them.
    /// </summary>
    public float LimbShare(BodyRigData rig, BodyRigPart part)
    {
        return part.Kind is BodyRigKind.Tail or BodyRigKind.Segment ? 1f : LimbShare(rig);
    }

    /// <summary>What a human's limb takes, or the tail or segment that a human would have.</summary>
    private float Stock(BodyPartType type, BodyPartSymmetry side)
    {
        return _prototypes.Index(HumanLimbs[(type, side)]).TryComp(out WolfmedBodyPartComponent? part, EntityManager.ComponentFactory)
            ? part.MaxDamage.Float()
            : 0f;
    }

    /// <summary>The radius of the circle that moves a species.</summary>
    private (float Radius, float Density) SpeciesFixture(string? species)
    {
        return species != null
               && _prototypes.TryIndex<SpeciesPrototype>(species, out var kind)
               && _prototypes.TryIndex(kind.Prototype, out var mob)
               && mob.TryComp(out FixturesComponent? fixtures, EntityManager.ComponentFactory)
               && fixtures.Fixtures.TryGetValue(BodyFixture, out var body)
               && body.Shape is PhysShapeCircle circle
            ? (circle.Radius, body.Density)
            : (UsualRadius, 0f);
    }

    /// <summary>What a body comes to in play, worn by a species.</summary>
    public List<BodyRigStat> Stats(BodyRigData? rig, CharacterSizeMetrics metrics, string? species)
    {
        var stats = new List<BodyRigStat>();
        var shaped = _cfg.GetCVar(BodyRigCVars.ShapeStats);
        if (shaped)
            AddSize(stats, metrics, species);

        if (rig == null)
            return stats;

        var (own, _) = SpeciesFixture(species);
        AddBody(stats, rig, shaped);
        AddLimbs(stats, rig, shaped, shaped ? CharacterSizeMetrics.Toughness(metrics.Radius(own), own) : 1f);
        return stats;
    }

    private void AddSize(List<BodyRigStat> stats, CharacterSizeMetrics metrics, string? species)
    {
        var size = metrics.Mass;
        var (own, density) = SpeciesFixture(species);
        var target = Percent(metrics.Radius(own) / own);
        var tone = metrics.Category == SizeCategory.Average ? BodyRigStatTone.Same : BodyRigStatTone.Note;
        stats.Add(new BodyRigStat(BodyRigStatGroup.Size, "build", tone, Percent(metrics.Bulk), Name: BuildName(metrics.Category)));
        Add("height", metrics.Centimetres, tone);
        if (density > 0)
            Add("kg", MathF.Round(MathF.PI * own * own * density * size, 1), tone);
        var toughness = CharacterSizeMetrics.Toughness(metrics.Radius(own), own);
        Add("toughness", Percent(toughness), High(toughness, 1f));
        var bleeding = metrics.Bleeding;
        if (bleeding > 1f)
            Add("bleeding", Percent(bleeding), BodyRigStatTone.Worse);
        Add("stamina", Percent(metrics.Stamina), High(metrics.Stamina, 1f));
        Add("stomach", Percent(metrics.Stomach), High(metrics.Stomach, 1f));
        Add("footprint", Percent(metrics.Footprint), metrics.Footprint == 1f ? BodyRigStatTone.Same : BodyRigStatTone.Note);
        Add("heat-capacity", Percent(size), size == 1f ? BodyRigStatTone.Same : BodyRigStatTone.Note);
        if (_cfg.GetCVar(CharacterSizeCVars.Handling))
        {
            Add("object-push", Percent(metrics.ObjectPush), High(metrics.ObjectPush, 1f));
            if (metrics.Reach > 1f)
                Add("reach", Percent(metrics.Reach), BodyRigStatTone.Better);
        }
        if (_cfg.GetCVar(CharacterSizeCVars.Movement))
        {
            Add("slip", Percent(metrics.SlipMomentum), Low(metrics.SlipMomentum, 1f));
            Add("fall", Percent(metrics.FallImpact), Low(metrics.FallImpact, 1f));
            Add("agility", Percent(metrics.Agility), High(metrics.Agility, 1));
            Add("effort", Percent(metrics.Effort), Low(metrics.Effort, 1));
            Add("footfall", Percent(metrics.Footfall), Low(metrics.Footfall, 1));
            var hungry = metrics.HungerSpeed(true);
            if (hungry < 1f)
                Add("hunger", Percent(hungry), BodyRigStatTone.Worse);
        }

        if (_cfg.GetCVar(CharacterSizeCVars.Clearance))
        {
            if (metrics.TooTallForLocker && !metrics.NeedsRoomyLocker)
                Add("short-locker", 0, BodyRigStatTone.Worse);
            if (!metrics.FitsVent)
                Add("vent", 0, BodyRigStatTone.Worse);
            if (metrics.NeedsRoomyLocker)
                Add("locker", 0, BodyRigStatTone.Worse);
        }

        Add("target", target, Low(target, 100));
        Add("weight", Percent(size), size == 1f ? BodyRigStatTone.Same : BodyRigStatTone.Note);
        Add("food", Percent(metrics.Appetite), Low(metrics.Appetite, 1f));
        var air = Math.Max(1f, metrics.Needs);
        Add("air", Percent(air), Low(air, 1f));
        Add("burden", Percent(metrics.Burden), Low(metrics.Burden, 1f));
        Add("shove", metrics.Resistance * 100f, High(metrics.Resistance, 0f));

        void Add(string id, float number, BodyRigStatTone tone)
        {
            stats.Add(new BodyRigStat(BodyRigStatGroup.Size, id, tone, number));
        }
    }

    private void AddBody(List<BodyRigStat> stats, BodyRigData rig, bool shaped)
    {
        var holders = BodyRigRules.Count(rig, BodyRigAbility.Holds);
        var movers = BodyRigRules.Count(rig, BodyRigAbility.Moves);
        var speed = movers > 0 ? 1f : Math.Clamp(_cfg.GetCVar(BodyRigCVars.LeglessSpeed), 0f, 1f);
        Add("speed", Percent(speed), High(speed, 1f));
        if (movers > 0)
        {
            var left = (movers - 1f) / movers;
            Add("legs", movers, BodyRigStatTone.Same);
            Add("leg-loss", Percent(left), High(left, 0.5f));
        }
        else
        {
            Add("no-legs", 0, BodyRigStatTone.Better);
        }

        Add("hands", holders, High(holders, BodyRigRules.HumanHands));
        if (shaped && WGAugmentLayout.SpareHands(rig) is > 0 and var spare)
            Add("implants", spare, BodyRigStatTone.Worse);

        var closed = BodyRigSize.ClosedSlots(rig);
        if ((closed & SlotFlags.HEAD) != 0)
        {
            Add("no-hats", 0, BodyRigStatTone.Worse);
            Add("no-helmet", 0, BodyRigStatTone.Better);
            Add("hidden-head", Percent(Wolfmed.Targeting.WoundTargetResolver.HiddenHeadShare), BodyRigStatTone.Note);
        }

        if (holders == 0)
            Add("no-gloves", 0, BodyRigStatTone.Worse);

        if (movers == 0)
            Add("no-shoes", 0, BodyRigStatTone.Worse);

        if ((closed & (SlotFlags.ARMBANDLEFT | SlotFlags.ARMBANDRIGHT)) != 0)
            Add("no-armband", 0, BodyRigStatTone.Worse);

        void Add(string id, float number, BodyRigStatTone tone)
        {
            stats.Add(new BodyRigStat(BodyRigStatGroup.Body, id, tone, number));
        }
    }

    /// <param name="size">The body's size toughness, which every limb is multiplied by.</param>
    private void AddLimbs(List<BodyRigStat> stats, BodyRigData rig, bool shaped, float size)
    {
        // The limbs below it include this, so it explains them and is no penalty of its own.
        var share = shaped ? LimbShare(rig) : 1f;
        if (share < 1f)
            stats.Add(new BodyRigStat(BodyRigStatGroup.Limbs, "limb-share", BodyRigStatTone.Note, Percent(share)));

        // Armour is worn over the rest.
        var armor = Array.IndexOf(BodyRigRules.WarpedSlots, "outerClothing");
        foreach (var index in HumanLimbs.Keys.SelectMany(limb => BodyRigRules.Limbs(rig, limb.Type, limb.Side)).Order())
        {
            var part = rig.Parts[index];
            var takes = shaped ? BodyRigSize.Toughness(part) * LimbShare(rig, part) * size : 1f;
            var bare = BodyRigSize.Protects(part, armor) is { Length: 0 };
            stats.Add(new BodyRigStat(BodyRigStatGroup.Limbs,
                bare ? "limb-bare" : "limb",
                bare ? BodyRigStatTone.Worse : High(takes, 1f),
                Percent(takes),
                Percent(MathF.Sqrt(shaped ? BodyRigSize.LimbSize(part) : 1f)),
                part.Name));
        }
    }

    private static int Percent(float share)
    {
        return (int) MathF.Round(share * 100f);
    }

    /// <summary>Good to have more of than usual.</summary>
    private static BodyRigStatTone High(float value, float usual)
    {
        return value > usual ? BodyRigStatTone.Better : value < usual ? BodyRigStatTone.Worse : BodyRigStatTone.Same;
    }

    /// <summary>Good to have less of than usual.</summary>
    private static BodyRigStatTone Low(float value, float usual)
    {
        return High(usual, value);
    }
}

/// <summary>Something a body comes to in play, as Fluent has it under wg-body-rig-stat and its id.</summary>
/// <param name="Extra">A limb's size to aim at, in percent.</param>
/// <param name="Name">The localized build or the name of the limb.</param>
public readonly record struct BodyRigStat(
    BodyRigStatGroup Group,
    string Id,
    BodyRigStatTone Tone,
    float Number,
    float Extra = 0f,
    string Name = "");

public enum BodyRigStatGroup : byte
{
    Size,
    Body,
    Limbs,
    Organs,
}

/// <summary>What a stat is next to a human's.</summary>
public enum BodyRigStatTone : byte
{
    Same,
    Better,
    Worse,

    /// <summary>Different, and neither better nor worse.</summary>
    Note,
}
