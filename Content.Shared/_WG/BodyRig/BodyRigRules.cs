using System.Linq;
using System.Text;
using Content.Shared._WG.LimbTargeting;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;

namespace Content.Shared._WG.BodyRig;

/// <summary>Sizes, limits and checks for custom bodies, shared so the builder refuses what the server would.</summary>
public static class BodyRigRules
{
    /// <summary>The human frame clothing is drawn for.</summary>
    public const int FrameSize = 32;

    public const int MaxCanvas = 64;

    /// <summary>What a body pays for beyond, and what bonuses that each hand or leg gives are made for.</summary>
    public const int HumanHands = 2;

    public const int HumanLegs = 2;

    public const int Facings = 4;

    /// <summary>Hard cap on parts, whatever the server's setting; present parts are a bitmask.</summary>
    public const int MaxPartsCap = 24;

    public const int MaxNameLength = 32;

    public const int HashLength = 64;

    /// <summary>The alpha from which a pixel counts towards what a body must show: half opaque.</summary>
    public const byte SolidAlpha = 128;

    /// <summary>Hard cap on gear mounts, whatever the server's setting.</summary>
    public const int MaxMountsCap = 4;

    /// <summary>The most segments a body can have: each is one more part for a hit to land on instead of the torso.</summary>
    public const int MaxSegments = 4;

    /// <summary>
    /// Hard cap on the frames of an animation, whatever the server's setting. This and the caps on animation below are
    /// those of <see cref="BodyRigCaps.Ordinary"/>; accounts the server lists have <see cref="BodyRigCaps.Raised"/>.
    /// </summary>
    public const int MaxFramesCap = 8;

    /// <summary>Hard cap on a body's poses, whatever the server's setting. Each has an action (poses.yml).</summary>
    public const int MaxPosesCap = 8;

    /// <summary>Hard cap on a body's loops, whatever the server's setting. Each may have an action (poses.yml).</summary>
    public const int MaxLoopsCap = 6;

    /// <summary>The most frames of a body's walk, talk and poses together.</summary>
    public const int MaxTotalFrames = 64;

    /// <summary>The most frames of a body's loops together. They are all baked as soon as the body is seen.</summary>
    public const int MaxLoopFrames = 32;

    /// <summary>How long a frame may show, in milliseconds.</summary>
    public const int MinFrameTime = 40;

    public const int MaxFrameTime = 10000;

    /// <summary>The longest a loop may wait between plays, in milliseconds.</summary>
    public const int MaxLoopWait = 300000;

    /// <summary>The most pixels a body can go in a round of its walk, almost eight times as many as a human is wide.</summary>
    public const int MaxStride = 255;

    /// <summary>The most art drawn anew for frames a body can have, a sheet each, over all its animations.</summary>
    public const int MaxRedrawn = 128;

    /// <summary>
    /// The most sheets a body's runs of parts can take, over all the steps of its loops. They are all baked as soon as
    /// the body is seen, and parts of different depths and orders can make many runs of a few loops.
    /// </summary>
    public const int MaxLoopSheets = 128;

    /// <summary>Longest id of a gear mount.</summary>
    public const int MaxMountLength = 48;

    /// <summary>The slots whose clothing is refitted to a body with a displacement map.</summary>
    public static readonly string[] WarpedSlots = { "jumpsuit", "outerClothing", "gloves", "shoes" };

    /// <summary>The human parts each warped slot's clothing lies on.</summary>
    public static readonly BodyRigWear[][] SlotWears =
    {
        new[] { BodyRigWear.Torso, BodyRigWear.LArm, BodyRigWear.RArm, BodyRigWear.LLeg, BodyRigWear.RLeg },
        new[]
        {
            BodyRigWear.Torso, BodyRigWear.Head, BodyRigWear.RArm, BodyRigWear.LArm, BodyRigWear.RLeg,
            BodyRigWear.LLeg, BodyRigWear.LFoot, BodyRigWear.RFoot, BodyRigWear.LHand, BodyRigWear.RHand,
        },
        new[] { BodyRigWear.LHand, BodyRigWear.RHand, BodyRigWear.LArm, BodyRigWear.RArm },
        new[] { BodyRigWear.LFoot, BodyRigWear.RFoot, BodyRigWear.LLeg, BodyRigWear.RLeg },
    };

    /// <summary>The anchor each rigid slot is placed by.</summary>
    private static readonly Dictionary<string, BodyRigAnchorSlot> SlotAnchors = new()
    {
        ["head"] = BodyRigAnchorSlot.Head,
        ["helmetcover"] = BodyRigAnchorSlot.Head,
        ["helmetattachment"] = BodyRigAnchorSlot.Head,
        ["eyes"] = BodyRigAnchorSlot.Eyes,
        ["mask"] = BodyRigAnchorSlot.Mask,
        ["maskalt"] = BodyRigAnchorSlot.Mask,
        ["balaclava"] = BodyRigAnchorSlot.Mask,
        ["ears"] = BodyRigAnchorSlot.Ears,
        ["neck"] = BodyRigAnchorSlot.Neck,
        ["neck2"] = BodyRigAnchorSlot.Neck,
        ["neck3"] = BodyRigAnchorSlot.Neck,
        ["back"] = BodyRigAnchorSlot.Back,
        ["belt"] = BodyRigAnchorSlot.Belt,
        ["wallet"] = BodyRigAnchorSlot.Belt,
        ["id"] = BodyRigAnchorSlot.Id,
        ["suitstorage"] = BodyRigAnchorSlot.SuitStorage,
    };

    /// <summary>The humanoid layers a body keeps: hair is placed by its anchor, the rest are effects.</summary>
    private static readonly HashSet<HumanoidVisualLayers> KeptLayers = new()
    {
        HumanoidVisualLayers.Hair,
        HumanoidVisualLayers.FacialHair,
        HumanoidVisualLayers.Handcuffs,
        HumanoidVisualLayers.StencilMask,
        HumanoidVisualLayers.Ensnare,
        HumanoidVisualLayers.Fire,
    };

    /// <summary>The marking categories a body can be drawn with over it, when its player has it so.</summary>
    public static readonly MarkingCategories[] Underwear =
    {
        MarkingCategories.UndergarmentTop, MarkingCategories.UndergarmentBottom, MarkingCategories.UndergarmentSocks,
    };

    /// <summary>Whether a body replaces this humanoid layer, and so hides it and the markings on it.</summary>
    public static bool HidesLayer(HumanoidVisualLayers layer)
    {
        return !KeptLayers.Contains(layer);
    }

    /// <summary>Index of a warped slot in <see cref="WarpedSlots"/>, or -1 for a rigid slot. Armbands sit on the jumpsuit's sleeves.</summary>
    public static int WarpedIndex(string slot)
    {
        return Array.IndexOf(WarpedSlots, slot is "leftarmband" or "rightarmband" ? "jumpsuit" : slot);
    }

    /// <summary>The anchor a rigid slot is placed by, or null for a slot drawn where a human wears it.</summary>
    public static BodyRigAnchorSlot? AnchorFor(string slot)
    {
        return SlotAnchors.TryGetValue(slot, out var anchor) ? anchor : null;
    }

    /// <summary>Whether a slot's anchor places anatomy, which has a part of its own standing and none in a frame.</summary>
    public static bool IsAnatomy(BodyRigAnchorSlot slot)
    {
        return slot is BodyRigAnchorSlot.Breasts or BodyRigAnchorSlot.Penis or BodyRigAnchorSlot.Vagina;
    }

    /// <summary>Garments follow the chosen part when an anchor overrides their automatic fit.</summary>
    public static bool IsUnderwear(BodyRigAnchorSlot slot)
    {
        return slot is BodyRigAnchorSlot.Undershirt or BodyRigAnchorSlot.Bottoms or BodyRigAnchorSlot.Socks;
    }

    /// <summary>The part to move with when switching from automatic fitting to a manual anchor.</summary>
    public static int GarmentPart(BodyRigData body, BodyRigAnchorSlot slot)
    {
        if (slot == BodyRigAnchorSlot.Socks)
        {
            var foot = body.Parts.FindIndex(p => p.Kind == BodyRigKind.Foot);
            return foot >= 0 ? foot : body.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso);
        }

        var region = GarmentRegion(body, slot);
        return body.GetAnchor(region)?.Part ?? BodyRigAnatomy.DefaultPart(body, region);
    }

    /// <summary>The chest or lower-body anchor used to start a manual fit.</summary>
    public static BodyRigAnchorSlot GarmentRegion(BodyRigData body, BodyRigAnchorSlot slot)
    {
        if (slot == BodyRigAnchorSlot.Undershirt)
            return BodyRigAnchorSlot.Breasts;

        return body.GetAnchor(BodyRigAnchorSlot.Penis) == null && body.GetAnchor(BodyRigAnchorSlot.Vagina) != null
            ? BodyRigAnchorSlot.Vagina
            : BodyRigAnchorSlot.Penis;
    }

    /// <summary>Whether a slot's anchors are each for one part, rather than for the body.</summary>
    public static bool IsPartAnchor(BodyRigAnchorSlot slot)
    {
        return slot is BodyRigAnchorSlot.Hand or BodyRigAnchorSlot.Mount;
    }

    /// <summary>
    /// Whether what sits in a slot must be seen, as it can be a weapon: some facing always shows it, and it stays by
    /// the body.
    /// </summary>
    public static bool MustShow(BodyRigAnchorSlot slot)
    {
        return slot is BodyRigAnchorSlot.Hand or BodyRigAnchorSlot.Back or BodyRigAnchorSlot.SuitStorage;
    }

    /// <summary>The size, in percent, of an item drawn as its art is.</summary>
    public const int FullScale = 100;

    /// <summary>The smallest an item can be drawn, in percent.</summary>
    public const int MinScale = 50;

    /// <summary>The largest an item can be drawn, in percent.</summary>
    public const int MaxScale = 200;

    /// <summary>The steps, in percent, an item's size is picked in.</summary>
    public const int ScaleStep = 25;

    /// <summary>
    /// Whether what sits in a slot can be drawn larger or smaller. Hair carries markings drawn for its size, and anatomy is
    /// drawn into the body.
    /// </summary>
    public static bool CanScale(BodyRigAnchorSlot slot)
    {
        return slot != BodyRigAnchorSlot.Hair && !IsAnatomy(slot);
    }

    /// <summary>Whether a slot can hold a weapon: what must be seen, and the belt, where a sidearm can be worn.</summary>
    public static bool CanHoldWeapon(BodyRigAnchorSlot slot)
    {
        return MustShow(slot) || slot == BodyRigAnchorSlot.Belt;
    }

    /// <summary>The smallest an item in a slot can be drawn. One that can be a weapon is never smaller.</summary>
    public static int MinScaleOf(BodyRigAnchorSlot slot)
    {
        return CanHoldWeapon(slot) ? FullScale : MinScale;
    }

    /// <summary>Whether an item in a slot can be drawn at a size.</summary>
    public static bool IsScale(BodyRigAnchorSlot slot, int scale)
    {
        return scale == FullScale
               || CanScale(slot) && scale >= MinScaleOf(slot) && scale <= MaxScale && scale % ScaleStep == 0;
    }

    /// <summary>How far an item that must be seen may be moved: the middle of where a human has it stays on the canvas.</summary>
    public static Vector2i Reach(BodyRigData rig, Vector2i move)
    {
        const int half = FrameSize / 2;
        return new Vector2i(
            Math.Clamp(move.X, -rig.FrameX - half, rig.Canvas - rig.FrameX - half),
            Math.Clamp(move.Y, -rig.FrameY - half, rig.Canvas - rig.FrameY - half));
    }

    /// <summary>Whether a part has what a part's anchor is for.</summary>
    public static bool TakesAnchor(BodyRigPart part, BodyRigAnchorSlot slot)
    {
        // What is in a pocket isn't drawn.
        return slot == BodyRigAnchorSlot.Mount ? part.Mount.Length > 0 && part.Mount != PocketMount : Can(part, BodyRigAbility.Holds);
    }

    /// <summary>A part and all it is attached to, as bits: it shows while all of them are present.</summary>
    public static ulong Chain(BodyRigData rig, int part)
    {
        var chain = 0UL;
        while (part >= 0 && (chain & (1UL << part)) == 0)
        {
            chain |= 1UL << part;
            part = rig.Parts[part].Parent;
        }

        return chain;
    }

    /// <summary>The gear mount that is a pocket: any small item fits, and it counts as a part that holds items.</summary>
    public const string PocketMount = "WGGearMountPocket";

    /// <summary>How many parts are pockets.</summary>
    public static int CountPockets(BodyRigData rig)
    {
        return rig.Parts.Count(part => part.Mount == PocketMount);
    }

    /// <summary>What counts against the limit on parts that hold items: those that do, and pockets.</summary>
    public static int CountHolders(BodyRigData rig)
    {
        return Count(rig, BodyRigAbility.Holds) + CountPockets(rig);
    }

    /// <summary>How many parts have gear mounts.</summary>
    public static int CountMounts(BodyRigData rig)
    {
        return rig.Parts.Count(part => part.Mount.Length > 0);
    }

    private static bool IsValidMount(string? mount)
    {
        if (mount == null || mount.Length > MaxMountLength)
            return false;

        foreach (var c in mount)
        {
            if (!char.IsAsciiLetterOrDigit(c))
                return false;
        }

        return true;
    }

    public static bool IsValidHash(string? hash)
    {
        if (hash is not { Length: HashLength })
            return false;

        foreach (var c in hash)
        {
            if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        }

        return true;
    }

    /// <summary>The longest text searched for, which fits a hash.</summary>
    private const int MaxSearchLength = 64;

    /// <summary>A text to search for, cut to what is worth looking for.</summary>
    public static string CleanSearch(string? search)
    {
        search = search?.Trim() ?? string.Empty;
        return search.Length > MaxSearchLength ? search[..MaxSearchLength] : search;
    }

    /// <summary>A name with control characters taken out, trimmed and cut to length.</summary>
    public static string CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";

        var clean = new StringBuilder();
        foreach (var c in name)
        {
            if (!char.IsControl(c))
                clean.Append(c);
        }

        var text = clean.ToString().Trim();
        if (text.Length <= MaxNameLength)
            return text;

        // Not cut within a character or after a space, so that cleaning it again changes nothing.
        return text[..(char.IsHighSurrogate(text[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength)].TrimEnd();
    }

    /// <summary>Byte length of a part's sheet on a canvas.</summary>
    public static int SheetBytes(int canvas)
    {
        return canvas * 2 * canvas * 2 * 4;
    }

    /// <summary>Byte offset of a facing's pixel in a sheet.</summary>
    public static int PixelIndex(int canvas, int facing, int x, int y)
    {
        var sheet = canvas * 2;
        return ((facing / 2 * canvas + y) * sheet + facing % 2 * canvas + x) * 4;
    }

    /// <summary>Whether a part shows anything at a pixel.</summary>
    public static bool Opaque(BodyRigPart part, int canvas, int facing, int x, int y)
    {
        return part.Pixels[PixelIndex(canvas, facing, x, y) + 3] > 0;
    }

    /// <summary>The colour that changes no art, as 0xRRGGBB, and the largest there is.</summary>
    public const int White = 0xFFFFFF;

    /// <summary>A colour as a part has it, without its alpha.</summary>
    public static int ToColour(Color colour)
    {
        return Channel(colour.R) << 16 | Channel(colour.G) << 8 | Channel(colour.B);
    }

    private static int Channel(float value)
    {
        return (int) MathF.Round(Math.Clamp(value, 0f, 1f) * byte.MaxValue);
    }

    /// <summary>A part's own colour.</summary>
    public static Color FromColour(int colour)
    {
        return new Color((byte) (colour >> 16), (byte) (colour >> 8), (byte) colour);
    }

    /// <summary>The colour a part's art is multiplied by on a wearer with this skin and these eyes.</summary>
    public static Color TintOf(BodyRigPart part, Color skin, Color eyes)
    {
        return part.Tint switch
        {
            BodyRigTint.Skin => skin,
            BodyRigTint.Eyes => eyes,
            BodyRigTint.Custom => FromColour(part.Colour),
            _ => Color.White,
        };
    }

    /// <summary>Whether any part of a body is multiplied by a colour of this kind.</summary>
    public static bool Takes(BodyRigData rig, BodyRigTint tint)
    {
        return rig.Parts.Exists(part => part.Tint == tint);
    }

    /// <summary>A copy of a body with the parts that take the wearer's skin or eye colour, or have one of their own, multiplied by it.</summary>
    public static BodyRigData Tint(BodyRigData rig, Color skin, Color eyes)
    {
        var tinted = rig.Clone();
        foreach (var part in tinted.Parts)
        {
            if (part.Tint == BodyRigTint.None)
                continue;

            Multiply(part.Pixels, TintOf(part, skin, eyes));
        }

        foreach (var animation in tinted.Animations)
        {
            foreach (var frame in animation.Frames)
            {
                foreach (var part in frame.Parts)
                {
                    if (part.Pixels == null || tinted.Parts[part.Part].Tint == BodyRigTint.None)
                        continue;

                    // Frames may share their art.
                    part.Pixels = (byte[]) part.Pixels.Clone();
                    Multiply(part.Pixels, TintOf(tinted.Parts[part.Part], skin, eyes));
                }
            }
        }

        return tinted;
    }

    private static void Multiply(byte[] pixels, Color colour)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte) (pixels[i] * colour.R);
            pixels[i + 1] = (byte) (pixels[i + 1] * colour.G);
            pixels[i + 2] = (byte) (pixels[i + 2] * colour.B);
        }
    }

    /// <summary>How many pixels of a part's art show at all, over all facings.</summary>
    public static int OpaquePixels(BodyRigPart part)
    {
        return CountPixels(part, 1);
    }

    /// <summary>How many pixels of a part's art are at least half opaque, over all facings: what it counts for in play.</summary>
    public static int SolidPixels(BodyRigPart part)
    {
        return CountPixels(part, SolidAlpha);
    }

    private static int CountPixels(BodyRigPart part, byte alpha)
    {
        var count = 0;
        for (var i = 3; i < part.Pixels.Length; i += 4)
        {
            if (part.Pixels[i] >= alpha)
                count++;
        }

        return count;
    }

    /// <summary>The share of a human's legs a garment must cover to be wrapped around parts. Less is a coat or a skirt.</summary>
    public const float WrapCover = 0.6f;

    /// <summary>The human part a limb of a kind and side wears the clothing of unless it is told otherwise.</summary>
    public static BodyRigWear DefaultWear(BodyRigKind kind, BodyRigSide side)
    {
        return (kind, side) switch
        {
            (BodyRigKind.Torso, _) => BodyRigWear.Torso,
            (BodyRigKind.Head, _) => BodyRigWear.Head,
            (BodyRigKind.Arm, BodyRigSide.Left) => BodyRigWear.LArm,
            (BodyRigKind.Arm, BodyRigSide.Right) => BodyRigWear.RArm,
            (BodyRigKind.Hand, BodyRigSide.Left) => BodyRigWear.LHand,
            (BodyRigKind.Hand, BodyRigSide.Right) => BodyRigWear.RHand,
            (BodyRigKind.Leg, BodyRigSide.Left) => BodyRigWear.LLeg,
            (BodyRigKind.Leg, BodyRigSide.Right) => BodyRigWear.RLeg,
            (BodyRigKind.Foot, BodyRigSide.Left) => BodyRigWear.LFoot,
            (BodyRigKind.Foot, BodyRigSide.Right) => BodyRigWear.RFoot,
            (BodyRigKind.Segment, _) => BodyRigWear.Wrap,
            _ => BodyRigWear.None,
        };
    }

    /// <summary>Whether a warped slot's clothing has anything on a human part, or anything to wrap around a part.</summary>
    public static bool Covers(int slot, BodyRigWear wear)
    {
        // Boots and gloves reach onto legs and arms too, but only what is made for the torso wraps.
        return Array.IndexOf(SlotWears[slot], wear == BodyRigWear.Wrap ? BodyRigWear.Torso : wear) >= 0;
    }

    /// <summary>Whether a part wears a human part's clothing, rather than nothing or what is wrapped around it.</summary>
    public static bool IsHuman(BodyRigWear wear)
    {
        return wear is not (BodyRigWear.None or BodyRigWear.Under or BodyRigWear.Wrap);
    }

    /// <summary>The same limb of the other side, or the part itself if it has none.</summary>
    public static BodyRigWear OtherSide(BodyRigWear wear)
    {
        return wear switch
        {
            BodyRigWear.RArm => BodyRigWear.LArm,
            BodyRigWear.LArm => BodyRigWear.RArm,
            BodyRigWear.RLeg => BodyRigWear.LLeg,
            BodyRigWear.LLeg => BodyRigWear.RLeg,
            BodyRigWear.RFoot => BodyRigWear.LFoot,
            BodyRigWear.LFoot => BodyRigWear.RFoot,
            BodyRigWear.RHand => BodyRigWear.LHand,
            BodyRigWear.LHand => BodyRigWear.RHand,
            _ => wear,
        };
    }

    /// <summary>Whether any part has a warped slot's clothing wrapped around it.</summary>
    public static bool Wraps(BodyRigData rig, int slot)
    {
        return Covers(slot, BodyRigWear.Wrap) && rig.Parts.Exists(part => part.Wears[slot] == BodyRigWear.Wrap);
    }

    /// <summary>What a type of body part is drawn as.</summary>
    public static BodyRigKind KindOf(BodyPartType type)
    {
        return type switch
        {
            BodyPartType.Arm => BodyRigKind.Arm,
            BodyPartType.Hand => BodyRigKind.Hand,
            BodyPartType.Leg => BodyRigKind.Leg,
            BodyPartType.Tail => BodyRigKind.Tail,
            BodyPartType.Segment => BodyRigKind.Segment,
            _ => BodyRigKind.Foot,
        };
    }

    /// <summary>
    /// The parts that are a type of limb on a side; middle ones go left and right by turns. Tails and segments have
    /// no side.
    /// </summary>
    public static List<int> Limbs(BodyRigData rig, BodyPartType type, BodyPartSymmetry wantedSide)
    {
        var kind = KindOf(type);
        var wanted = new List<int>();
        var left = true;
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            var part = rig.Parts[i];
            if (part.Kind != kind)
                continue;

            if (wantedSide == BodyPartSymmetry.None)
            {
                wanted.Add(i);
                continue;
            }

            var side = part.Side switch
            {
                BodyRigSide.Left => BodyPartSymmetry.Left,
                BodyRigSide.Right => BodyPartSymmetry.Right,
                _ => left ? BodyPartSymmetry.Left : BodyPartSymmetry.Right,
            };

            if (part.Side == BodyRigSide.Middle)
                left = !left;

            if (side == wantedSide)
                wanted.Add(i);
        }

        return wanted;
    }

    /// <summary>The limbs a targeting zone has no number for, so that nobody could aim at them: those past the first four.</summary>
    public static List<int> Crowded(BodyRigData rig)
    {
        var crowded = new List<int>();
        foreach (var type in new[] { BodyPartType.Arm, BodyPartType.Hand, BodyPartType.Leg, BodyPartType.Foot })
        {
            crowded.AddRange(Limbs(rig, type, BodyPartSymmetry.Left).Skip(WGLimbTargeting.MaxLimb));
            crowded.AddRange(Limbs(rig, type, BodyPartSymmetry.Right).Skip(WGLimbTargeting.MaxLimb));
        }

        crowded.AddRange(Enumerable.Range(0, rig.Parts.Count)
            .Where(i => rig.Parts[i].Kind is BodyRigKind.Tail or BodyRigKind.Segment)
            .Skip(WGLimbTargeting.MaxLimb));
        crowded.Sort();
        return crowded;
    }

    /// <summary>The parts the torso and the head are drawn on.</summary>
    public static ulong Core(BodyRigData rig)
    {
        var core = 0UL;
        foreach (var kind in new[] { BodyRigKind.Torso, BodyRigKind.Head })
        {
            var index = rig.Parts.FindIndex(p => p.Kind == kind);
            if (index >= 0)
                core |= Chain(rig, index) & ~(1UL << index);
        }

        return core;
    }

    /// <summary>
    /// Whether the torso and the head may be drawn on a part, which nothing then cuts off: not on one worth cutting
    /// off, a limb or a segment that holds items or carries the body.
    /// </summary>
    public static bool CarriesCore(BodyRigPart part)
    {
        return part.Kind is BodyRigKind.None or BodyRigKind.Torso
               || part.Kind == BodyRigKind.Segment && (part.Abilities & ~BodyRigAbility.Wing) == 0;
    }

    /// <summary>The parts the torso or the head is drawn on that they may not be.</summary>
    public static List<int> Misused(BodyRigData rig)
    {
        var core = Core(rig);
        return Enumerable.Range(0, rig.Parts.Count)
            .Where(i => (core & 1UL << i) != 0 && !CarriesCore(rig.Parts[i]))
            .ToList();
    }

    /// <summary>The limb a part is drawn on, past any decoration in between, or -1.</summary>
    public static int Bearer(BodyRigData rig, int part)
    {
        var at = rig.Parts[part].Parent;
        for (var steps = 0; at >= 0 && rig.Parts[at].Kind == BodyRigKind.None; steps++)
        {
            // Parts not validated yet may form a loop.
            if (steps > rig.Parts.Count)
                return -1;

            at = rig.Parts[at].Parent;
        }

        return at;
    }

    /// <summary>Every part's present bit set.</summary>
    public static ulong AllPresent(BodyRigData rig)
    {
        return (1UL << rig.Parts.Count) - 1;
    }

    /// <summary>Which parts show: those present whose parents all show too.</summary>
    public static bool[] Showing(BodyRigData rig, ulong present)
    {
        var showing = new bool[rig.Parts.Count];
        for (var i = 0; i < showing.Length; i++)
        {
            var chain = Chain(rig, i);
            showing[i] = (present & chain) == chain;
        }

        return showing;
    }

    /// <summary>How many parts are of a kind.</summary>
    public static int Count(BodyRigData rig, BodyRigKind kind)
    {
        return rig.Parts.Count(part => part.Kind == kind);
    }

    /// <summary>How many parts can do something.</summary>
    public static int Count(BodyRigData rig, BodyRigAbility ability)
    {
        return rig.Parts.Count(part => Can(part, ability));
    }

    /// <summary>Whether a part can do something: always for what its kind does, otherwise when it is given.</summary>
    public static bool Can(BodyRigPart part, BodyRigAbility ability)
    {
        return (Abilities(part) & ability) == ability;
    }

    /// <summary>What a part does: what it is given, and what its kind always does.</summary>
    public static BodyRigAbility Abilities(BodyRigPart part)
    {
        return part.Abilities | Innate(part.Kind);
    }

    /// <summary>What a kind always does: a hand holds and a leg moves, as the body system treats them.</summary>
    public static BodyRigAbility Innate(BodyRigKind kind)
    {
        return kind switch
        {
            BodyRigKind.Hand => BodyRigAbility.Holds,
            BodyRigKind.Leg => BodyRigAbility.Moves,
            _ => BodyRigAbility.None,
        };
    }

    /// <summary>Whether a kind may be given abilities: any limb, not decoration, the torso or the head.</summary>
    public static bool TakesAbilities(BodyRigKind kind)
    {
        return kind is not (BodyRigKind.None or BodyRigKind.Torso or BodyRigKind.Head);
    }

    /// <summary>The limits a body is checked against.</summary>
    /// <param name="Loose">Whether it is a part kept to add to bodies: it has no torso, so that nobody wears it, and only needs something drawn.</param>
    /// <param name="MaxFrames">Most frames an animation may have; 0 for no animations.</param>
    /// <param name="MaxPoses">Most poses it may have.</param>
    /// <param name="MaxLoops">Most loops it may have.</param>
    /// <param name="Fair">Whether it is refused limbs that can't be cut off or aimed at; not for bodies that were accepted when they were saved.</param>
    /// <param name="Budget">Most points it may cost; 0 or less for any.</param>
    /// <param name="Costs">What its parts cost.</param>
    /// <param name="Raised">Whether it may have the animation of <see cref="BodyRigCaps.Raised"/>, unless that is off.</param>
    public readonly record struct Limits(
        int MaxCanvas,
        int MaxParts,
        int MaxHolders,
        int MaxMovers,
        int MinPixels,
        int MaxMounts,
        bool Loose = false,
        int MaxFrames = MaxFramesCap,
        int MaxPoses = MaxPosesCap,
        int MaxLoops = MaxLoopsCap,
        bool Fair = true,
        int Budget = 0,
        BodyRigCosts Costs = default,
        bool Raised = false)
    {
        /// <summary>The most animation it may have. Lower settings only count for ordinary accounts, but for 0, which is off for all.</summary>
        public BodyRigCaps Caps
        {
            get
            {
                var caps = Raised ? BodyRigCaps.Raised : BodyRigCaps.Ordinary;
                return caps with
                {
                    Frames = Most(MaxFrames, caps.Frames),
                    Poses = Most(MaxPoses, caps.Poses),
                    Loops = Most(MaxLoops, caps.Loops),
                };
            }
        }

        private int Most(int setting, int cap)
        {
            return setting <= 0 ? 0 : Raised ? cap : Math.Min(setting, cap);
        }

        public static readonly Limits Default = new(BodyRigRules.MaxCanvas, MaxPartsCap, 4, 4, 60, 2);

        /// <summary>The most any server's settings allow, for bodies that were accepted when they were saved.</summary>
        public static readonly Limits Widest = new(BodyRigRules.MaxCanvas, MaxPartsCap, MaxPartsCap, MaxPartsCap, 0, MaxMountsCap, Fair: false, Raised: true);
    }

    /// <summary>
    /// Checks a body and tidies it: names are cleaned and fully transparent pixels zeroed, so equal bodies store
    /// equal bytes. Returns the Fluent id of what is wrong, or null when it is good.
    /// </summary>
    public static string? Validate(BodyRigData? rig, Limits limits)
    {
        return Validate(rig, limits, out _);
    }

    /// <param name="fault">The part that is wrong, or -1 when no single part is.</param>
    public static string? Validate(BodyRigData? rig, Limits limits, out int fault)
    {
        fault = -1;
        if (rig?.Parts == null || rig.Anchors == null)
            return "wg-body-rig-error-invalid";

        if (rig.Canvas != FrameSize && rig.Canvas != MaxCanvas || rig.Canvas > Math.Max(FrameSize, limits.MaxCanvas))
            return "wg-body-rig-error-canvas";

        if (rig.FrameX < 0 || rig.FrameY < 0 || rig.FrameX > rig.Canvas - FrameSize || rig.FrameY > rig.Canvas - FrameSize)
            return "wg-body-rig-error-frame";

        var count = rig.Parts.Count;
        if (count == 0 || count > Math.Min(MaxPartsCap, limits.MaxParts))
            return "wg-body-rig-error-parts";

        var bytes = SheetBytes(rig.Canvas);
        for (var i = 0; i < count; i++)
        {
            fault = i;
            var part = rig.Parts[i];
            if (part?.Pixels == null || part.Depth == null || part.Order == null
                || part.Pixels.Length != bytes || part.Depth.Length != Facings || part.Order.Length != Facings
                || !Enum.IsDefined(part.Kind) || !Enum.IsDefined(part.Side) || !Enum.IsDefined(part.Tint)
                || part.Colour is < 0 or > White
                || part.Wears?.Length != WarpedSlots.Length || !Array.TrueForAll(part.Wears, wear => Enum.IsDefined(wear))
                || (part.Abilities & ~(BodyRigAbility.Holds | BodyRigAbility.Moves | BodyRigAbility.Wing)) != 0
                || !IsValidMount(part.Mount)
                || part.Cloth?.IsValid() != true
                || part.Parent < -1 || part.Parent >= count || part.Parent == i)
            {
                return "wg-body-rig-error-invalid";
            }

            for (var f = 0; f < Facings; f++)
            {
                if (!Enum.IsDefined(part.Depth[f]) || part.Order[f] is < 0 or > 255)
                    return "wg-body-rig-error-invalid";
            }

            if ((part.Abilities & ~BodyRigAbility.Wing) != 0 && !TakesAbilities(part.Kind))
                return "wg-body-rig-error-abilities";

            // What the kind always does is not stored, so equal bodies store equal bytes.
            part.Abilities &= ~Innate(part.Kind);
            part.Name = CleanName(part.Name);
            BodyRigCodec.Tidy(part.Pixels);
        }

        // Parents form a tree: following them from any part ends.
        for (var i = 0; i < count; i++)
        {
            fault = i;
            var part = i;
            for (var steps = 0; part >= 0; steps++)
            {
                if (steps > count)
                    return "wg-body-rig-error-loop";

                part = rig.Parts[part].Parent;
            }
        }

        fault = rig.Parts.FindLastIndex(p => p.Kind == BodyRigKind.Torso);
        if (limits.Loose && fault >= 0)
            return "wg-body-rig-error-torso-part";

        if (!limits.Loose && Count(rig, BodyRigKind.Torso) != 1)
            return "wg-body-rig-error-torso";

        fault = rig.Parts.FindLastIndex(p => p.Kind == BodyRigKind.Head);
        if (Count(rig, BodyRigKind.Head) > 1)
            return "wg-body-rig-error-head";

        fault = rig.Parts.FindLastIndex(p => p.Kind == BodyRigKind.Segment);
        if (Count(rig, BodyRigKind.Segment) > MaxSegments)
            return "wg-body-rig-error-segments";

        fault = rig.Parts.FindLastIndex(p => Can(p, BodyRigAbility.Holds) || p.Mount == PocketMount);
        if (CountHolders(rig) > limits.MaxHolders)
            return "wg-body-rig-error-holders";

        fault = rig.Parts.FindLastIndex(p => Can(p, BodyRigAbility.Moves));
        if (Count(rig, BodyRigAbility.Moves) > limits.MaxMovers)
            return "wg-body-rig-error-movers";

        if (!limits.Loose && limits.Budget > 0 && Cost(rig, limits.Costs) > limits.Budget)
        {
            fault = -1;
            return "wg-body-rig-error-budget";
        }

        fault = rig.Parts.FindLastIndex(p => p.Mount.Length > 0);
        if (CountMounts(rig) > Math.Min(MaxMountsCap, limits.MaxMounts))
            return "wg-body-rig-error-mounts";

        // WOLFGATE(RaceProtogen) START: one visor, on a decoration
        if (Content.Shared._WG.RaceProtogen.Visor.WGVisorParts.Fault(rig, out fault) is { } misplacedVisor)
            return misplacedVisor;
        // WOLFGATE END

        if (limits.Fair && !limits.Loose)
        {
            var misused = Misused(rig);
            fault = misused.Count > 0 ? misused[^1] : -1;
            if (fault >= 0)
                return "wg-body-rig-error-core";

            var crowded = Crowded(rig);
            fault = crowded.Count > 0 ? crowded[^1] : -1;
            if (fault >= 0)
                return "wg-body-rig-error-crowded";
        }

        fault = -1;
        if (CheckAnchors(rig, rig.Anchors, false) is { } misplaced)
            return misplaced;

        // Their order means nothing, so equal bodies store equal bytes.
        rig.Anchors.Sort((a, b) => (a.Slot, a.Part, a.Kind).CompareTo((b.Slot, b.Part, b.Kind)));

        if (CheckAnimations(rig, limits.Caps) is { } broken)
            return broken;

        if (CheckFrameAnchors(rig) is { } astray)
            return astray;

        return CheckPixels(rig, limits) ?? CheckLoops(rig, limits.Caps, out fault) ?? (HasNames(rig) ? null : PoseNameError);
    }

    /// <summary>Whether a body shows too little, standing or in a frame, as the Fluent id of what is wrong.</summary>
    private static string? CheckPixels(BodyRigData rig, Limits limits)
    {
        if (limits.Loose)
            return rig.Parts.Exists(part => OpaquePixels(part) > 0) ? null : "wg-body-rig-error-blank";

        if (limits.MinPixels <= 0)
            return null;

        for (var f = 0; f < Facings; f++)
        {
            if (FramePixels(rig, f) < limits.MinPixels)
                return "wg-body-rig-error-small";

            if (limits.Fair && CorePixels(rig, f) < CoreMinimum(limits.MinPixels))
                return "wg-body-rig-error-small-core";
        }

        var looped = BodyRigLoops.Of(rig);
        var standing = BodyRigLoops.Steady(rig, looped);
        foreach (var animation in rig.Animations)
        {
            if (animation.Trigger == BodyRigTrigger.Loop)
                continue;

            foreach (var frame in animation.Frames)
            {
                if (IsSmall(BodyRigLoops.Steady(rig, looped, standing, frame), limits.MinPixels))
                    return "wg-body-rig-error-small-frame";
            }
        }

        return IsSmall(standing, limits.MinPixels) ? "wg-body-rig-error-small-loop" : null;
    }

    /// <summary>What is wrong with where items sit, standing or in a frame, if anything. Puts them in the form they are stored in.</summary>
    private static string? CheckAnchors(BodyRigData rig, List<BodyRigAnchor> anchors, bool frame)
    {
        var seen = new HashSet<(BodyRigAnchorSlot, int, BodyRigItemKind)>();
        foreach (var anchor in anchors)
        {
            if (anchor?.X?.Length != Facings || anchor.Y?.Length != Facings || anchor.Turn?.Length != Facings
                || anchor.Hides?.Length != Facings || anchor.Flips?.Length != Facings || anchor.View?.Length != Facings
                || anchor.Shows?.Length != Facings || anchor.Orders?.Length != Facings || anchor.Beside?.Length != Facings
                || anchor.Boxes?.Length != Facings || anchor.Levels?.Length != Facings
                || !Enum.IsDefined(anchor.Slot) || !Enum.IsDefined(anchor.Draw))
            {
                return "wg-body-rig-error-invalid";
            }

            var anatomy = IsAnatomy(anchor.Slot);
            var attached = anatomy || IsUnderwear(anchor.Slot);
            var placed = attached && !frame;
            if (!placed && !IsPartAnchor(anchor.Slot))
                anchor.Part = -1;
            else if (anchor.Part < 0 || anchor.Part >= rig.Parts.Count || !attached && !TakesAnchor(rig.Parts[anchor.Part], anchor.Slot))
                return "wg-body-rig-error-invalid";

            if (!placed || !anatomy)
                anchor.Draw = BodyRigDraw.Top;

            if (!anatomy && !BodyRigFit.IsItem(anchor.Slot))
                Array.Clear(anchor.View);

            if (!IsFitting(rig, anchor, frame))
                return "wg-body-rig-error-invalid";

            // The size is the standing body's, in every frame.
            if (frame)
                anchor.Scale = FullScale;
            else if (!IsScale(anchor.Slot, anchor.Scale))
                return "wg-body-rig-error-invalid";

            if (!seen.Add((anchor.Slot, attached ? -1 : anchor.Part, anchor.Kind)))
                return "wg-body-rig-error-invalid";

            for (var f = 0; f < Facings; f++)
            {
                if (anchor.X[f] < -rig.Canvas || anchor.X[f] > rig.Canvas || anchor.Y[f] < -rig.Canvas || anchor.Y[f] > rig.Canvas)
                    return "wg-body-rig-error-anchor";

                if (anchor.View[f] is < 0 or > Facings)
                    return "wg-body-rig-error-invalid";

                anchor.Turn[f] = BodyRigAnchor.CleanTurn(anchor.Turn[f]);
                // Only a frame has something to show again, and it can't be hidden there as well.
                anchor.Shows[f] &= frame && !anchor.Hides[f];
            }
        }

        return null;
    }

    /// <summary>
    /// Whether an anchor's box, order and kind are ones there can be. Puts them in the form they are stored in: a slot
    /// without items has none, and a standing body has nothing to undo.
    /// </summary>
    public static bool IsFitting(BodyRigData rig, BodyRigAnchor anchor, bool frame)
    {
        if (anchor.Kind != BodyRigItemKind.Any && Array.IndexOf(BodyRigFit.KindsOf(anchor.Slot), anchor.Kind) < 0)
            return false;

        for (var f = 0; f < Facings; f++)
        {
            if (!BodyRigFit.IsItem(anchor.Slot))
            {
                anchor.Orders[f] = BodyRigOrder.None;
                anchor.Levels[f] = BodyRigLevel.None;
                anchor.Boxes[f] = default;
            }

            if (!frame && anchor.Orders[f] == BodyRigOrder.Top)
                anchor.Orders[f] = BodyRigOrder.None;

            if (!Enum.IsDefined(anchor.Levels[f]))
                return false;

            if (!frame && anchor.Levels[f] == BodyRigLevel.AsDrawn)
                anchor.Levels[f] = BodyRigLevel.None;

            switch (anchor.Orders[f])
            {
                case BodyRigOrder.None or BodyRigOrder.Top:
                    anchor.Beside[f] = -1;
                    break;
                case BodyRigOrder.Over or BodyRigOrder.Under when anchor.Beside[f] >= 0 && anchor.Beside[f] < rig.Parts.Count:
                    break;
                default:
                    return false;
            }

            var box = anchor.Boxes[f];
            if (!box.IsSet)
            {
                // As with the order, only a frame has something to undo.
                anchor.Boxes[f] = frame && box.IsNoBox ? box : default;
                continue;
            }

            if (box.Left < 0 || box.Top < 0 || box.Height <= 0 || box.Width > rig.Canvas - box.Left || box.Height > rig.Canvas - box.Top
                || !Enum.IsDefined(box.Hold) || !Enum.IsDefined(box.Stretch) || box.RootX >= rig.Canvas || box.RootY >= rig.Canvas)
            {
                return false;
            }

            if (!box.Splits || !box.HasRoot)
                anchor.Boxes[f] = box with { RootX = -1, RootY = -1 };
        }

        return true;
    }

    /// <summary>What is wrong with what frames do to items, if anything. What changes nothing is dropped.</summary>
    private static string? CheckFrameAnchors(BodyRigData rig)
    {
        foreach (var animation in rig.Animations)
        {
            foreach (var frame in animation.Frames)
            {
                if (frame.Anchors == null)
                    return "wg-body-rig-error-invalid";

                if (CheckAnchors(rig, frame.Anchors, true) is { } error)
                    return error;

                frame.Anchors.RemoveAll(anchor => anchor.IsEmpty || !BodyRigLoops.Carries(rig, animation, anchor.Slot, anchor.Part));
                frame.Anchors.Sort((a, b) => (a.Slot, a.Part, a.Kind).CompareTo((b.Slot, b.Part, b.Kind)));
            }
        }

        return null;
    }

    private static bool IsSmall(BodyRigData rig, int pixels)
    {
        for (var f = 0; f < Facings; f++)
        {
            if (FramePixels(rig, f) < pixels)
                return true;
        }

        return false;
    }

    /// <summary>What <see cref="Validate(BodyRigData?, Limits)"/> says, last of all, when the name of a pose or a loop is missing or taken.</summary>
    public const string PoseNameError = "wg-body-rig-error-pose-name";

    /// <summary>Whether what is wrong with a body is checked after all else and doesn't keep it from being drawn.</summary>
    public static bool IsDrawable(string? error)
    {
        return error is null or PoseNameError or "wg-body-rig-error-loop-torso" or "wg-body-rig-error-loop-nested"
            or "wg-body-rig-error-loop-clothing";
    }

    /// <summary>What is wrong with the parts that loop, if anything.</summary>
    private static string? CheckLoops(BodyRigData rig, BodyRigCaps caps, out int fault)
    {
        foreach (var animation in rig.Animations)
        {
            if (animation.Trigger == BodyRigTrigger.Loop && BodyRigLoops.Fault(rig, animation.Part, out fault) is { } wrong)
                return wrong;
        }

        fault = -1;
        return BodyRigLoops.CountSheets(rig) > caps.LoopSheets ? "wg-body-rig-error-loop-sheets" : null;
    }

    /// <summary>What a body's parts cost in points beyond a human's; one that lacks some of a human's has points back.</summary>
    public static int Cost(BodyRigData rig, BodyRigCosts costs)
    {
        var holders = CountHolders(rig) - HumanHands;
        var movers = Count(rig, BodyRigAbility.Moves) - HumanLegs;
        return (holders > 0 ? holders * costs.ExtraHolder : holders * costs.MissingHolder)
               + (movers > 0 ? movers * costs.ExtraMover : movers * costs.MissingMover)
               + (rig.Canvas > FrameSize ? costs.LargeCanvas : 0);
    }

    /// <summary>Whether an animation is named by its player.</summary>
    public static bool IsNamed(BodyRigTrigger trigger)
    {
        return trigger is BodyRigTrigger.Pose or BodyRigTrigger.Loop;
    }

    /// <summary>Whether every pose and loop has a name, and one of its own.</summary>
    private static bool HasNames(BodyRigData rig)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return rig.Animations.TrueForAll(animation => !IsNamed(animation.Trigger) || animation.Name.Length > 0 && names.Add(animation.Name));
    }

    /// <summary>How many frames a body's loops have, or its walks, talk and poses.</summary>
    public static int CountFrames(BodyRigData rig, bool loops)
    {
        return rig.Animations.Where(animation => (animation.Trigger == BodyRigTrigger.Loop) == loops).Sum(animation => animation.Frames.Count);
    }

    /// <summary>The sheets drawn anew for a body's frames.</summary>
    public static int CountRedrawn(BodyRigData rig)
    {
        return rig.Animations.Sum(animation => animation.Frames.Sum(CountRedrawn));
    }

    public static int CountRedrawn(BodyRigFrame frame)
    {
        return frame.Parts.Count(part => part.Pixels != null);
    }

    /// <summary>Whether a pose starts from others that are held, and from the standing body at last.</summary>
    private static bool IsStruckFrom(BodyRigData rig, BodyRigAnimation pose)
    {
        var poses = rig.Count(BodyRigTrigger.Pose);
        var from = pose.From;
        for (var steps = 0; steps < poses && from != -1; steps++)
        {
            if (rig.Animation(BodyRigTrigger.Pose, from) is not { } before || from < 0 || before.Play == BodyRigPlay.Once)
                return false;

            from = before.From;
        }

        return from == -1;
    }

    /// <summary>
    /// Checks a body's animations and tidies them: what changes nothing is dropped and the rest put in order. Returns
    /// the Fluent id of what is wrong, or null when they are good.
    /// </summary>
    public static string? CheckAnimations(BodyRigData rig, BodyRigCaps caps)
    {
        if (rig.Animations == null || rig.Animations.Exists(animation => animation?.Frames == null))
            return "wg-body-rig-error-invalid";

        rig.RemoveAnimations(animation => animation.Frames.Count == 0);
        // Poses and loops keep their order, which is that of their actions. Their walks go in that order too.
        rig.Animations = rig.Animations
            .OrderBy(animation => animation.Trigger)
            .ThenBy(animation => animation.Trigger == BodyRigTrigger.Walk ? animation.Pose : 0)
            .ThenBy(animation => animation.Trigger == BodyRigTrigger.Walk ? animation.Gait : BodyRigGait.Walk)
            .ToList();
        if (caps.Frames > 0 && rig.Count(BodyRigTrigger.Pose) > caps.Poses)
            return caps.Poses > 0 ? "wg-body-rig-error-poses" : "wg-body-rig-error-poses-off";

        if (caps.Frames > 0 && rig.Count(BodyRigTrigger.Loop) > caps.Loops)
            return caps.Loops > 0 ? "wg-body-rig-error-loops" : "wg-body-rig-error-loops-off";

        if (CountFrames(rig, false) > caps.TotalFrames)
            return "wg-body-rig-error-total-frames";

        if (CountFrames(rig, true) > caps.LoopFrames)
            return "wg-body-rig-error-total-loop-frames";

        var redrawn = 0;
        for (var i = 0; i < rig.Animations.Count; i++)
        {
            var animation = rig.Animations[i];
            var loop = animation.Trigger == BodyRigTrigger.Loop;
            if (animation.Trigger != BodyRigTrigger.Walk)
                (animation.Pose, animation.Gait, animation.Stride) = (-1, BodyRigGait.Walk, 0);
            else if (animation.Pose != -1 && rig.Animation(BodyRigTrigger.Pose, animation.Pose) is not { Stays: true })
                return "wg-body-rig-error-pose-walk";

            if (animation.Trigger != BodyRigTrigger.Pose)
                animation.From = -1;
            else if (animation.From != -1 && !IsStruckFrom(rig, animation))
                return "wg-body-rig-error-pose-from";

            if (!Enum.IsDefined(animation.Trigger) || !Enum.IsDefined(animation.Play) || !Enum.IsDefined(animation.When)
                || !Enum.IsDefined(animation.Gait) || animation.Stride is < 0 or > MaxStride
                || loop && (animation.Part < 0 || animation.Part >= rig.Parts.Count)
                || !IsNamed(animation.Trigger) && i > 0 && rig.Animations[i - 1].Trigger == animation.Trigger
                && rig.Animations[i - 1].Pose == animation.Pose && rig.Animations[i - 1].Gait == animation.Gait)
            {
                return "wg-body-rig-error-invalid";
            }

            animation.Name = IsNamed(animation.Trigger) ? CleanName(animation.Name) : "";
            if (animation.Trigger != BodyRigTrigger.Pose)
                animation.Stays = false;

            if (!loop)
            {
                animation.Part = -1;
                animation.When = BodyRigWhen.Always;
            }

            // One that always plays never starts again, so it can't end either.
            if (!IsNamed(animation.Trigger) || loop && animation.When == BodyRigWhen.Always)
                animation.Play = BodyRigPlay.Loop;

            if (animation.Frames.Count > caps.Frames)
                return caps.Frames > 0 ? "wg-body-rig-error-frames" : "wg-body-rig-error-frames-off";

            foreach (var frame in animation.Frames)
            {
                if (frame?.Parts == null || frame.Time is < MinFrameTime or > MaxFrameTime
                    || !frame.Parts.TrueForAll(part => IsValid(rig, part)))
                {
                    return "wg-body-rig-error-invalid";
                }

                foreach (var part in frame.Parts)
                {
                    Tidy(part, loop);
                }

                frame.Parts.RemoveAll(part => part.IsEmpty || loop && !BodyRigLoops.IsUnder(rig, part.Part, animation.Part));
                frame.Parts.Sort((a, b) => a.Part.CompareTo(b.Part));
                for (var p = 0; p < frame.Parts.Count; p++)
                {
                    if (p > 0 && frame.Parts[p - 1].Part == frame.Parts[p].Part)
                        return "wg-body-rig-error-invalid";

                    if (frame.Parts[p].Pixels is not { } pixels)
                        continue;

                    redrawn++;
                    BodyRigCodec.Tidy(pixels);
                }
            }
        }

        BodyRigLoops.TidyTiming(rig);
        return redrawn > caps.Redrawn ? "wg-body-rig-error-redrawn" : null;
    }

    /// <summary>Puts what a frame does to what is on a part, and to its cloth, in the form it is stored in.</summary>
    private static void Tidy(BodyRigFramePart part, bool loop)
    {
        for (var f = 0; f < Facings; f++)
        {
            part.Turn[f] = BodyRigAnchor.CleanTurn(part.Turn[f]);
            if (part.Turn[f] == 0)
                part.PivotX[f] = part.PivotY[f] = 0;
        }

        if (part.Cloth is not { } cloth)
            return;

        // Turned cloth of no side says nothing, and clothing isn't fitted to what loops.
        for (var i = 0; i < cloth.From.Length; i++)
        {
            if (cloth.From[i] == 0)
                (cloth.Turn[i], cloth.Dark[i]) = (0, false);
        }

        if (loop || cloth.IsEmpty)
            part.Cloth = null;
    }

    private static bool IsValid(BodyRigData rig, BodyRigFramePart? part)
    {
        if (part?.X?.Length != Facings || part.Y?.Length != Facings || part.Part < 0 || part.Part >= rig.Parts.Count
            || part.Turn?.Length != Facings || part.PivotX?.Length != Facings || part.PivotY?.Length != Facings
            || part.Cloth != null && !part.Cloth.IsValid()
            || part.Pixels != null && part.Pixels.Length != SheetBytes(rig.Canvas))
        {
            return false;
        }

        for (var f = 0; f < Facings; f++)
        {
            if (part.X[f] < -rig.Canvas || part.X[f] > rig.Canvas || part.Y[f] < -rig.Canvas || part.Y[f] > rig.Canvas
                || part.PivotX[f] < 0 || part.PivotX[f] > rig.Canvas || part.PivotY[f] < 0 || part.PivotY[f] > rig.Canvas)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>How many of the pixels a facing must show have to stay when every limb is off.</summary>
    public static int CoreMinimum(int pixels)
    {
        return pixels / 2;
    }

    /// <summary>How many pixels of a facing show in the human frame with all that can be cut off gone, but for the head.</summary>
    public static int CorePixels(BodyRigData rig, int facing)
    {
        var stays = Core(rig);
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (rig.Parts[i].Kind is BodyRigKind.None or BodyRigKind.Torso or BodyRigKind.Head)
                stays |= 1UL << i;
        }

        return FramePixels(rig, facing, Showing(rig, stays));
    }

    /// <summary>How many pixels of a facing show something solid inside the human frame.</summary>
    /// <param name="showing">The parts that show; all of them if left out.</param>
    public static int FramePixels(BodyRigData rig, int facing, bool[]? showing = null)
    {
        var shown = 0;
        for (var y = rig.FrameY; y < rig.FrameY + FrameSize; y++)
        {
            for (var x = rig.FrameX; x < rig.FrameX + FrameSize; x++)
            {
                for (var i = 0; i < rig.Parts.Count; i++)
                {
                    if (showing?[i] == false || rig.Parts[i].Pixels[PixelIndex(rig.Canvas, facing, x, y) + 3] < SolidAlpha)
                        continue;

                    shown++;
                    break;
                }
            }
        }

        return shown;
    }
}
