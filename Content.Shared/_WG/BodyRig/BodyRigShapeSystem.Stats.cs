using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Shared.Configuration;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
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
    /// What is left of each limb's toughness: 1, or less where all of a body's limbs together would take more than a
    /// human's.
    /// </summary>
    public float LimbShare(BodyRigData rig)
    {
        var human = 0f;
        var own = 0f;
        foreach (var (type, side) in HumanLimbs.Keys)
        {
            var stock = Stock(type, side);
            if (type is not (BodyPartType.Tail or BodyPartType.Segment))
                human += stock;

            foreach (var part in BodyRigRules.Limbs(rig, type, side))
            {
                own += stock * BodyRigSize.Toughness(rig.Parts[part]);
            }
        }

        return own > human && human > 0f ? Math.Max(MinShare, human / own) : 1f;
    }

    /// <summary>What a human's limb takes, or the tail or segment that a human would have.</summary>
    private float Stock(BodyPartType type, BodyPartSymmetry side)
    {
        return _prototypes.Index(HumanLimbs[(type, side)]).TryComp(out WolfmedBodyPartComponent? part, EntityManager.ComponentFactory)
            ? part.MaxDamage.Float()
            : 0f;
    }

    /// <summary>The radius of the circle that moves a species.</summary>
    private float SpeciesRadius(string? species)
    {
        return species != null
               && _prototypes.TryIndex<SpeciesPrototype>(species, out var kind)
               && _prototypes.TryIndex(kind.Prototype, out var mob)
               && mob.TryComp(out FixturesComponent? fixtures, EntityManager.ComponentFactory)
               && fixtures.Fixtures.TryGetValue(BodyFixture, out var body)
               && body.Shape is PhysShapeCircle circle
            ? circle.Radius
            : UsualRadius;
    }

    /// <summary>What a body comes to in play, worn by a species.</summary>
    /// <param name="silhouette">What it shows (<see cref="BodyRigSize.Silhouette"/>).</param>
    public List<BodyRigStat> Stats(BodyRigData rig, int silhouette, string? species)
    {
        var stats = new List<BodyRigStat>();
        var shaped = _cfg.GetCVar(BodyRigCVars.ShapeStats);
        if (shaped)
            AddSize(stats, silhouette, species);

        AddBody(stats, rig, shaped);
        AddLimbs(stats, rig, shaped);
        return stats;
    }

    private void AddSize(List<BodyRigStat> stats, int silhouette, string? species)
    {
        var size = silhouette > 0 ? BodyRigSize.Mass(silhouette) : 1f;
        var own = SpeciesRadius(species);
        var target = silhouette > 0 ? Percent(BodyRigSize.Radius(silhouette, own) / own) : 100;
        Add("target", target, Low(target, 100));
        Add("weight", Percent(size), size == 1f ? BodyRigStatTone.Same : BodyRigStatTone.Note);
        Add("food", Percent(BodyRigSize.Needs(size)), Low(size, 1f));
        var air = Math.Max(1f, BodyRigSize.Needs(size));
        Add("air", Percent(air), Low(air, 1f));
        Add("burden", Percent(BodyRigSize.Burden(size)), Low(BodyRigSize.Burden(size), 1f));
        Add("shove", (size - 1f) * ShoveShare * 100f, High(size, 1f));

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

    private void AddLimbs(List<BodyRigStat> stats, BodyRigData rig, bool shaped)
    {
        var share = shaped ? LimbShare(rig) : 1f;
        if (share < 1f)
            stats.Add(new BodyRigStat(BodyRigStatGroup.Limbs, "limb-share", BodyRigStatTone.Worse, Percent(share)));

        // Armour is worn over the rest.
        var armor = Array.IndexOf(BodyRigRules.WarpedSlots, "outerClothing");
        foreach (var index in HumanLimbs.Keys.SelectMany(limb => BodyRigRules.Limbs(rig, limb.Type, limb.Side)).Order())
        {
            var part = rig.Parts[index];
            var own = shaped ? BodyRigSize.Toughness(part) : 1f;
            var bare = BodyRigSize.Protects(part, armor) is { Length: 0 };
            stats.Add(new BodyRigStat(BodyRigStatGroup.Limbs,
                bare ? "limb-bare" : "limb",
                bare ? BodyRigStatTone.Worse : High(own * share, 1f),
                Percent(own * share),
                Percent(MathF.Sqrt(own)),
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
/// <param name="Name">The limb it is about.</param>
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
