using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>Which body part a part is in play: what surgery, wounds and clothing rules see. None is decoration.</summary>
[Serializable, NetSerializable]
public enum BodyRigKind : byte
{
    None,
    Torso,
    Head,
    Arm,
    Hand,
    Leg,
    Foot,
    Tail,

    /// <summary>A large part that is neither a limb nor the torso: hurt and lost by itself, with no organs.</summary>
    Segment,
}

/// <summary>What a part does in play besides being a body part.</summary>
[Flags, Serializable, NetSerializable]
public enum BodyRigAbility : byte
{
    None = 0,

    /// <summary>Holds items: the part is a hand. Always on for a hand.</summary>
    Holds = 1,

    /// <summary>Carries the body: it counts as a leg for standing and speed. Always on for a leg.</summary>
    Moves = 2,

    /// <summary>Is a wing: flight muscles fly the body with it. Any part can be one, decoration too.</summary>
    Wing = 4,
}

/// <summary>Which side a part is on; a holding part's side picks the hand it becomes.</summary>
[Serializable, NetSerializable]
public enum BodyRigSide : byte
{
    Middle,
    Left,
    Right,
}

/// <summary>Where a part draws: behind everything, as the body under clothing, or over clothing.</summary>
[Serializable, NetSerializable]
public enum BodyRigDepth : byte
{
    Behind,
    Body,
    Front,
}

/// <summary>
/// The human part whose clothing a part wears, in the order the human base layers draw. None wears nothing and cuts
/// clothing away where it lies; Under wears nothing either, but clothing goes over it as if it weren't there. Wrap
/// wears cloth in the colours of a garment's legs (<see cref="BodyRigFabric"/>), where the garment has legs.
/// </summary>
[Serializable, NetSerializable]
public enum BodyRigWear : byte
{
    None,
    Torso,
    Head,
    RArm,
    LArm,
    RLeg,
    LLeg,
    LFoot,
    RFoot,
    LHand,
    RHand,
    Under,
    Wrap,
}

/// <summary>The colour that a part's art is multiplied by: one of the wearer's, as species parts are, or the part's own.</summary>
[Serializable, NetSerializable]
public enum BodyRigTint : byte
{
    None,
    Skin,
    Eyes,

    /// <summary>The part's own colour, <see cref="BodyRigPart.Colour"/>.</summary>
    Custom,
}

/// <summary>Where a rigid clothing slot, the hair or a held item sits on a body.</summary>
[Serializable, NetSerializable]
public enum BodyRigAnchorSlot : byte
{
    Hair,
    Head,
    Eyes,
    Mask,
    Ears,
    Neck,
    Back,
    Belt,
    Id,
    SuitStorage,
    /// <summary>A held item, for the hand part named by <see cref="BodyRigAnchor.Part"/>.</summary>
    Hand,

    /// <summary>The gear mount of the part named by <see cref="BodyRigAnchor.Part"/>.</summary>
    Mount,

    /// <summary>Anatomy, each on the part named by <see cref="BodyRigAnchor.Part"/>. See <see cref="BodyRigAnatomy"/>.</summary>
    Breasts,

    /// <summary>The penis with its sheath, and the testicles.</summary>
    Penis,

    Vagina,

    /// <summary>Optional manual fits for the three standard garment slots.</summary>
    Undershirt,
    Bottoms,
    Socks,
}

/// <summary>What anatomy is drawn over, in <see cref="BodyRigAnchor.Draw"/>.</summary>
public enum BodyRigDraw : byte
{
    /// <summary>All of the body, as on a human.</summary>
    Top,

    /// <summary>The part it is on, but not the parts that are drawn over that.</summary>
    Over,

    /// <summary>Only what is drawn under the part it is on.</summary>
    Under,
}

/// <summary>
/// A player-made body: parts of any number and shape on a 32 or 64 pixel canvas, each with art for four facings,
/// what it is in play and whose clothing it wears; and where rigid clothing sits. Stored once under a hash.
/// </summary>
[Serializable, NetSerializable]
public sealed class BodyRigData
{
    /// <summary>Width and height of one facing, 32 or 64.</summary>
    public int Canvas = BodyRigRules.FrameSize;

    /// <summary>Where the 32x32 human frame's top left corner sits in the canvas. Its centre is the entity's position.</summary>
    public int FrameX;

    public int FrameY;

    public List<BodyRigPart> Parts = new();

    public List<BodyRigAnchor> Anchors = new();

    /// <summary>Unscaled dimensions of a saved body or immutable draft. Clones are measured afresh.</summary>
    [NonSerialized]
    public CharacterSize.BodyMeasurements? Measurements;

    /// <summary>What the body does while something happens to it: a walk at most, and any poses and loops.</summary>
    public List<BodyRigAnimation> Animations = new();

    public BodyRigData Clone()
    {
        return new BodyRigData
        {
            Canvas = Canvas,
            FrameX = FrameX,
            FrameY = FrameY,
            Parts = Parts.ConvertAll(part => part.Clone()),
            Anchors = Anchors.ConvertAll(anchor => anchor.Clone()),
            Animations = Animations.ConvertAll(animation => animation.Clone()),
        };
    }

    /// <summary>The animation of a trigger, by its place among those; null when the body has none there.</summary>
    public BodyRigAnimation? Animation(BodyRigTrigger trigger, int number = 0)
    {
        foreach (var animation in Animations)
        {
            if (animation.Trigger == trigger && number-- == 0)
                return animation;
        }

        return null;
    }

    /// <summary>The frames shown for a trigger, or null when the body has none.</summary>
    public List<BodyRigFrame>? Frames(BodyRigTrigger trigger, int number = 0)
    {
        return Animation(trigger, number)?.Frames;
    }

    /// <summary>How many animations of a trigger the body has.</summary>
    public int Count(BodyRigTrigger trigger)
    {
        var count = 0;
        foreach (var animation in Animations)
        {
            if (animation.Trigger == trigger)
                count++;
        }

        return count;
    }

    /// <summary>The anchor for a slot, or for a part's held item or gear mount; null when the body has none.</summary>
    public BodyRigAnchor? GetAnchor(BodyRigAnchorSlot slot, int part = -1)
    {
        foreach (var anchor in Anchors)
        {
            if (anchor.Slot == slot && (!BodyRigRules.IsPartAnchor(slot) || anchor.Part == part))
                return anchor;
        }

        return null;
    }
}

/// <summary>One part of a <see cref="BodyRigData"/>.</summary>
[Serializable, NetSerializable]
public sealed class BodyRigPart
{
    public string Name = "";

    /// <summary>
    /// Straight-alpha RGBA of a sheet of the four facings, laid out as an RSI state (south and north on the top
    /// row, east and west below), row by row. Its alpha is the part's whole silhouette, also where another part
    /// hides it.
    /// </summary>
    public byte[] Pixels = Array.Empty<byte>();

    /// <summary>How many of its pixels show, where the server keeps a body without its art.</summary>
    [NonSerialized]
    public int? Area;

    public BodyRigKind Kind;

    public BodyRigAbility Abilities;

    /// <summary>Which colour the art is multiplied by.</summary>
    public BodyRigTint Tint;

    /// <summary>The colour of <see cref="BodyRigTint.Custom"/>, as 0xRRGGBB. Nothing else uses or stores it.</summary>
    public int Colour = BodyRigRules.White;

    public BodyRigSide Side;

    /// <summary>The gear mount the part has (<see cref="GearMounts.WGGearMountPrototype"/>), or nothing.</summary>
    public string Mount = "";

    // WOLFGATE(RaceProtogen) START: a decoration can be the screen of a visor
    /// <summary>
    /// Whether its art is the outline of a visor's screen: on a species with a visor, the face is drawn in it. Any other
    /// shows the art as it is.
    /// </summary>
    public bool Visor;
    // WOLFGATE END

    /// <summary>The part this one is attached to, -1 for none. Losing a part hides everything attached to it.</summary>
    public int Parent = -1;

    /// <summary>
    /// The human part whose clothing the part wears, for each of <see cref="BodyRigRules.WarpedSlots"/>; a limb can
    /// wear a uniform's leg and no shoe.
    /// </summary>
    public BodyRigWear[] Wears = new BodyRigWear[BodyRigRules.WarpedSlots.Length];

    /// <summary>Where the part draws, per facing (south, north, east, west).</summary>
    public BodyRigDepth[] Depth = { BodyRigDepth.Body, BodyRigDepth.Body, BodyRigDepth.Body, BodyRigDepth.Body };

    /// <summary>Draw order within its depth, per facing; lower draws first, the earlier part first on a tie.</summary>
    public int[] Order = new int[BodyRigRules.Facings];

    /// <summary>Wears one human part's clothing in every slot.</summary>
    public void WearAll(BodyRigWear wear)
    {
        Array.Fill(Wears, wear);
    }

    /// <summary>The part with other art, sharing all else with it.</summary>
    public BodyRigPart With(byte[] pixels)
    {
        return new BodyRigPart
        {
            Name = Name,
            Pixels = pixels,
            Kind = Kind,
            Abilities = Abilities,
            Tint = Tint,
            Colour = Colour,
            Mount = Mount,
            Visor = Visor, // WOLFGATE(RaceProtogen)
            Side = Side,
            Parent = Parent,
            Wears = Wears,
            Depth = Depth,
            Order = Order,
        };
    }

    public BodyRigPart Clone()
    {
        var clone = With((byte[]) Pixels.Clone());
        clone.Wears = (BodyRigWear[]) Wears.Clone();
        clone.Depth = (BodyRigDepth[]) Depth.Clone();
        clone.Order = (int[]) Order.Clone();
        return clone;
    }
}

/// <summary>
/// How far, per facing, what sits in a slot is from where a human wears it, in pixels, and how far it is turned about
/// the middle of its sprite; or that it is hidden. In a frame of an animation, all that comes on top of the standing body's.
/// </summary>
[Serializable, NetSerializable]
public sealed class BodyRigAnchor
{
    public BodyRigAnchorSlot Slot;

    /// <summary>The part a held item's or gear mount's anchor is for, or the part that carries anatomy or a garment; -1 otherwise.</summary>
    public int Part = -1;

    /// <summary>What anatomy is drawn over. Nothing else uses it, nor does a frame.</summary>
    public BodyRigDraw Draw;

    /// <summary>Right, per facing.</summary>
    public int[] X = new int[BodyRigRules.Facings];

    /// <summary>Down, per facing.</summary>
    public int[] Y = new int[BodyRigRules.Facings];

    /// <summary>Degrees clockwise as seen, per facing.</summary>
    public int[] Turn = new int[BodyRigRules.Facings];

    /// <summary>Whether it isn't drawn, per facing.</summary>
    public bool[] Hides = new bool[BodyRigRules.Facings];

    /// <summary>Whether it is flipped left to right, per facing. It is flipped first and turned after.</summary>
    public bool[] Flips = new bool[BodyRigRules.Facings];

    /// <summary>The facing whose art anatomy shows, plus one, per facing; 0 for the facing's own. Nothing else uses it.</summary>
    public int[] View = new int[BodyRigRules.Facings];

    /// <summary>How large it is drawn in every facing, in percent of its own size. Only the standing body's counts.</summary>
    public int Scale = BodyRigRules.FullScale;

    /// <summary>Whether it isn't drawn at all. One for something that must be seen still is.</summary>
    public bool Hidden
    {
        get => Array.TrueForAll(Hides, hides => hides);
        set => Array.Fill(Hides, value);
    }

    /// <summary>Whether it turns anything, or hides it in some facings only.</summary>
    public bool IsTurnedOrPartlyHidden => Array.Exists(Turn, turn => turn != 0) || !Hidden && Array.Exists(Hides, hides => hides);

    /// <summary>Whether it flips anything or shows it from another side.</summary>
    public bool IsFlippedOrViewed => Array.Exists(Flips, flips => flips) || Array.Exists(View, view => view != 0);

    /// <summary>Whether it draws anything larger or smaller.</summary>
    public bool IsScaled => Scale != BodyRigRules.FullScale;

    /// <summary>Whether it changes nothing.</summary>
    public bool IsEmpty => Array.TrueForAll(X, x => x == 0) && Array.TrueForAll(Y, y => y == 0)
                           && Array.TrueForAll(Turn, turn => turn == 0) && !Array.Exists(Hides, hides => hides)
                           && !IsFlippedOrViewed && !IsScaled;

    /// <summary>Degrees as they are stored: from 0 up to a full turn.</summary>
    public static int CleanTurn(int degrees)
    {
        return (degrees % 360 + 360) % 360;
    }

    /// <summary>Keeps its moves on a canvas.</summary>
    public void Clamp(int canvas)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            X[f] = Math.Clamp(X[f], -canvas, canvas);
            Y[f] = Math.Clamp(Y[f], -canvas, canvas);
        }
    }

    /// <summary>Copies what it does in one facing to another, flipped left to right if wanted.</summary>
    public void CopyFacing(int from, int to, bool flip)
    {
        X[to] = flip ? -X[from] : X[from];
        Y[to] = Y[from];
        Turn[to] = CleanTurn(flip ? -Turn[from] : Turn[from]);
        Hides[to] = Hides[from];
        // Art of the facing copied to is drawn flipped already.
        Flips[to] = Flips[from];
        View[to] = flip ? OtherSide(View[from]) : View[from];
    }

    /// <summary>The view of the side across from a side's; the front and the back are seen the same from both.</summary>
    private static int OtherSide(int view)
    {
        return view switch
        {
            3 => 4,
            4 => 3,
            _ => view,
        };
    }

    /// <summary>Flips it left to right, with east and west swapped.</summary>
    public void Mirror()
    {
        var from = Clone();
        int[] facings = { 0, 1, 3, 2 };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            X[f] = -from.X[facings[f]];
            Y[f] = from.Y[facings[f]];
            Turn[f] = CleanTurn(-from.Turn[facings[f]]);
            Hides[f] = from.Hides[facings[f]];
            Flips[f] = from.Flips[facings[f]];
            View[f] = OtherSide(from.View[facings[f]]);
        }
    }

    public BodyRigAnchor Clone()
    {
        return new BodyRigAnchor
        {
            Slot = Slot,
            Part = Part,
            Draw = Draw,
            X = (int[]) X.Clone(),
            Y = (int[]) Y.Clone(),
            Turn = (int[]) Turn.Clone(),
            Hides = (bool[]) Hides.Clone(),
            Flips = (bool[]) Flips.Clone(),
            View = (int[]) View.Clone(),
            Scale = Scale,
        };
    }
}
