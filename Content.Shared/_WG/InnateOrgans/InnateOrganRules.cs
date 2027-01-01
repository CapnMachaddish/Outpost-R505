using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.CCVar;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences.Loadouts.Effects;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>Which organs a character may pick, where they go and what they cost. The studio and the server both use it.</summary>
public static class InnateOrganRules
{
    /// <summary>What the slot of an organ no body has by itself starts with.</summary>
    public const string AddedSlotPrefix = "wg_innate_";

    /// <summary>Traits that became organs, which saved characters may still have, and the options in their place.</summary>
    public static readonly FormerTrait[] FormerTraits =
    {
        new("BionicSpinarette", new[] { "WGProducerGland" }),
        new("LiquorLifeline", new[] { "WGDwarfLiver" }),
        new("AlcoholTolerance", new[] { "WGStrongLiver" }),
        new("PlateletFactories", new[] { "WGMendingMarrow" }),
        new("NaniteRepairDrones", new[] { "WGRepairNanites" }),
        new("HardenedLymphocytes", new[] { "WGFilterSpleen" }),
        new("WGRadFiend", new[] { "WGRadSpleen", "WGRadShielding" }),
        new("WGHemophagia", new[] { "WGHemophageTumor" }, First: true),
        new("WGHemophagiaMasquerade", new[] { "WGHemophageTumor" }, First: true, ("diet", "Masquerade")),
    };

    /// <summary>A trait that became organs.</summary>
    /// <param name="First">Whether they win over other organs the character picked for the same place.</param>
    /// <param name="Setting">What is chosen about them.</param>
    public readonly record struct FormerTrait(string Trait, string[] Options, bool First = false, (string Id, string Option)? Setting = null);

    /// <summary>The most picks read from a profile a client sent, far more than the points allow.</summary>
    private const int MaxRead = 32;

    public readonly record struct Limits(int Budget, int MaxRefund, int MaxActive, int MaxAdult = 3)
    {
        public static Limits Of(IConfigurationManager cfg)
        {
            return new Limits(cfg.GetCVar(InnateOrganCVars.Budget),
                cfg.GetCVar(InnateOrganCVars.MaxRefund),
                cfg.GetCVar(InnateOrganCVars.MaxActive),
                cfg.GetCVar(InnateOrganCVars.MaxAdult));
        }
    }

    public static bool IsAdded(string slot) => slot.StartsWith(AddedSlotPrefix, StringComparison.Ordinal);

    /// <summary>The kind of body part at a place.</summary>
    public static BodyPartType PartType(WGAugmentPlace place)
    {
        return WGAugmentLayout.Limb(place.Slot)?.Type
               ?? (place.Slot == WGAugmentSlot.Head ? BodyPartType.Head : BodyPartType.Torso);
    }

    /// <summary>The place of a part that a surgeon wouldn't look for an organ in: any but the head and torso.</summary>
    public static WGAugmentSlot? UnusualPlace(BodyPartComponent? part)
    {
        if (part == null || part.PartType is BodyPartType.Head or BodyPartType.Torso)
            return null;

        var side = part.PartType is BodyPartType.Tail or BodyPartType.Segment ? BodyPartSymmetry.None : part.Symmetry;
        return WGAugmentLayout.SlotOf(part.PartType, side);
    }

    public static int Cost(WGOrganOptionPrototype option, WGAugmentPlace host)
    {
        return option.Cost + (host == option.Home ? 0 : option.MoveCost);
    }

    /// <summary>The points picks come to, with what drawbacks give back held to the most they may.</summary>
    public static int Spent(IEnumerable<WGOrganPick> picks, int maxRefund, IPrototypeManager proto)
    {
        var spent = 0;
        var refund = 0;
        foreach (var pick in picks)
        {
            if (!proto.TryIndex(pick.Option, out var option))
                continue;

            var cost = Cost(option, pick.Host);
            if (cost > 0)
                spent += cost;
            else
                refund -= cost;
        }

        return spent - Math.Min(refund, maxRefund);
    }

    public static int CountActive(IEnumerable<WGOrganPick> picks, IPrototypeManager proto)
    {
        return picks.Count(pick => proto.TryIndex(pick.Option, out var option) && option.Active);
    }

    public static int CountAdult(IEnumerable<WGOrganPick> picks, IPrototypeManager proto)
    {
        return picks.Count(pick => proto.TryIndex(pick.Option, out var option) && option.Adult);
    }

    /// <summary>Whether the server has the private interactions adult organs are for.</summary>
    public static bool AdultEnabled(IConfigurationManager cfg)
    {
        return WolfgateCVars.AllowsAnatomy(cfg) && cfg.GetCVar(WolfgateCVars.IntimacyEnabled);
    }

    /// <summary>Whether an organ in a part has the tail it needs.</summary>
    public static bool HasTailFor(WGOrganOptionPrototype option, WGAugmentPlace host, InnateOrganBody body)
    {
        return !option.NeedsTail || StrikeOf(PartType(host), body.DrawnTail) == WGStrike.Sting;
    }

    /// <summary>Whether an organ can go in a part.</summary>
    public static bool Fits(WGOrganOptionPrototype option, WGAugmentPlace place, InnateOrganBody body)
    {
        return (option.Hosts.Count == 0 || option.Hosts.Contains(PartType(place))) && body.HasPlace(place);
    }

    /// <summary>The parts an organ can go in, its home first; null where the body isn't known.</summary>
    public static List<WGAugmentPlace>? HostsFor(WGOrganOptionPrototype option, InnateOrganBody body)
    {
        return body.Places?.Where(place => Fits(option, place, body)).OrderBy(place => place != option.Home).ToList();
    }

    /// <summary>Why this body can never have an organ, as a Fluent key, or null when it can.</summary>
    public static string? Refusal(WGOrganOptionPrototype option, InnateOrganBody body)
    {
        if (!option.Biotypes.Contains(body.Biotype))
            return "wg-organ-reason-biotype";

        if (option.Adult && !body.Adult)
            return "wg-organ-reason-adult";

        if (option.NativeBlood != null && (option.NativeBlood != body.NativeBlood || option.SpeciesBlacklist.Contains(body.Species)))
            return "wg-organ-reason-blood";

        if (option.SpeciesBlacklist.Contains(body.Species))
            return "wg-organ-reason-species";

        if (option.TraitBlacklist.Overlaps(body.Traits))
            return "wg-organ-reason-trait";

        // A body that has the added organ by nature needs no second one, and one without the slot has nothing to replace.
        if (IsAdded(option.Slot) == body.HasOrgan(option.Slot))
            return IsAdded(option.Slot) ? "wg-organ-reason-species" : "wg-organ-reason-slot";

        return body.Augmented.Contains(option.Slot) ? "wg-organ-reason-augment" : null;
    }

    /// <summary>Whether two organs can't be in one body.</summary>
    public static bool Conflicts(WGOrganOptionPrototype a, WGOrganOptionPrototype b)
    {
        return a.Slot == b.Slot
               || a.Exclusive != null && a.Exclusive == b.Exclusive
               || a.Excludes.Contains(b.ID)
               || b.Excludes.Contains(a.ID);
    }

    /// <summary>The components an option gives its body: its own, else those of its organ.</summary>
    public static ComponentRegistry GrantsOf(WGOrganOptionPrototype option, IPrototypeManager proto, IComponentFactory factory)
    {
        if (option.Grants.Count > 0
            || !proto.TryIndex(option.Organ, out var organ)
            || !organ.TryComp(out WGInnateOrganComponent? innate, factory))
            return option.Grants;

        return innate.Grants;
    }

    /// <summary>
    /// The picks a body can have and pay for: unknown and doubled ones are dropped, those whose part is gone move to
    /// the first that fits, then the most expensive go until the rest is within the limits.
    /// </summary>
    public static List<WGOrganPick> Validate(IEnumerable<WGOrganPick>? picks, InnateOrganBody body, Limits limits, IPrototypeManager proto)
    {
        var valid = new List<WGOrganPick>();
        var options = new List<WGOrganOptionPrototype>();
        foreach (var pick in (picks ?? Array.Empty<WGOrganPick>()).Take(MaxRead))
        {
            // Crafted network data can deliver null.
            if (pick?.Option.Id == null
                || !proto.TryIndex(pick.Option, out var option)
                || Refusal(option, body) != null
                || options.Exists(other => Conflicts(option, other)))
                continue;

            var host = pick.Host;
            if (!Fits(option, host, body))
            {
                if (Fits(option, option.Home, body))
                    host = option.Home;
                else if (HostsFor(option, body) is { Count: > 0 } hosts)
                    host = hosts[0];
                else
                    continue;
            }

            valid.Add(new WGOrganPick(pick.Option, host, ValidSettings(option, pick.Settings)));
            options.Add(option);
        }

        while (CountActive(valid, proto) > limits.MaxActive)
        {
            DropDearest(valid, options, option => option.Active);
        }

        while (CountAdult(valid, proto) > limits.MaxAdult)
        {
            DropDearest(valid, options, option => option.Adult);
        }

        while (valid.Count > 0 && Spent(valid, limits.MaxRefund, proto) > limits.Budget)
        {
            DropDearest(valid, options, _ => true);
        }

        return valid;
    }

    /// <summary>Each setting of an option, with its default where nothing known was chosen.</summary>
    private static Dictionary<string, string> ValidSettings(WGOrganOptionPrototype option, Dictionary<string, string>? chosen)
    {
        var settings = new Dictionary<string, string>();
        foreach (var setting in option.Settings)
        {
            settings[setting.Id] = chosen != null && chosen.TryGetValue(setting.Id, out var value) && setting.Options.Contains(value)
                ? value
                : setting.Options[0];
        }

        return settings;
    }

    /// <summary>Drops the most expensive pick, the later one on a tie.</summary>
    private static void DropDearest(List<WGOrganPick> picks, List<WGOrganOptionPrototype> options, Predicate<WGOrganOptionPrototype> among)
    {
        var dearest = -1;
        for (var i = 0; i < picks.Count; i++)
        {
            if (among(options[i]) && (dearest < 0 || Cost(options[i], picks[i].Host) >= Cost(options[dearest], picks[dearest].Host)))
                dearest = i;
        }

        picks.RemoveAt(dearest);
        options.RemoveAt(dearest);
    }

    /// <summary>How a gland strikes from a part. A tail that is only drawn is no part, so its gland sits in the torso.</summary>
    public static WGStrike StrikeOf(BodyPartType part, bool drawnTail) => part switch
    {
        BodyPartType.Head => WGStrike.Bite,
        BodyPartType.Arm or BodyPartType.Hand => WGStrike.Claw,
        BodyPartType.Leg or BodyPartType.Foot => WGStrike.Kick,
        BodyPartType.Tail or BodyPartType.Segment => WGStrike.Sting,
        _ => drawnTail ? WGStrike.Sting : WGStrike.Skin,
    };

    /// <summary>The gas the picked lungs breathe, or null for what the species breathes.</summary>
    public static WGBreath? Breathes(IEnumerable<WGOrganPick> picks, IPrototypeManager proto)
    {
        foreach (var pick in picks)
        {
            if (proto.TryIndex(pick.Option, out var option) && option.Breathes is { } gas)
                return gas;
        }

        return null;
    }

    /// <summary>The gas a character breathes, or null for a species nothing is known of.</summary>
    public static WGBreath? Breathes(string species, IEnumerable<WGOrganPick> picks, IPrototypeManager proto)
    {
        var lungs = Breathes(picks, proto);
        if (lungs != null)
            return lungs;

        foreach (var group in proto.EnumeratePrototypes<LoadoutEffectGroupPrototype>())
        {
            foreach (var effect in group.Effects)
            {
                if (effect is WGBreathesLoadoutEffect breathes && breathes.Matches(species, null))
                    return breathes.Gas;
            }
        }

        return null;
    }

    public static bool HasWings(IEnumerable<string> markings, IPrototypeManager proto)
    {
        return markings.Any(marking => IsWing(marking, proto));
    }

    /// <summary>Whether a tail is drawn among the markings. Many wings are tail markings too.</summary>
    public static bool HasTail(IEnumerable<string> markings, IPrototypeManager proto)
    {
        return markings.Any(marking => proto.TryIndex<MarkingPrototype>(marking, out var drawn)
                                       && drawn.MarkingCategory == MarkingCategories.Tail
                                       && !IsWing(marking, proto));
    }

    private static bool IsWing(string marking, IPrototypeManager proto)
    {
        foreach (var wings in proto.EnumeratePrototypes<WGWingMarkingsPrototype>())
        {
            if (wings.Markings.Contains(marking))
                return true;
        }

        return false;
    }
}
