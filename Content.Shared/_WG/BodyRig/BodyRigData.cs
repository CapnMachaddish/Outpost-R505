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

    /// <summary>Whether it is over the limits of ordinary accounts, as the server found when it read it.</summary>
    [NonSerialized]
    public bool Raised;

    /// <summary>What the body does while something happens to it: a walk, a run and a talk at most, and any poses, each with a walk and a run at most, and loops.</summary>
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

    /// <summary>
    /// The animation of a trigger, by its place among those; null when the body has none there. The standing body's walk
    /// is always number 0, and a pose's has the number <see cref="WalkOf"/> gives.
    /// </summary>
    public BodyRigAnimation? Animation(BodyRigTrigger trigger, int number = 0)
    {
        foreach (var animation in Animations)
        {
            if (animation.Trigger != trigger)
                continue;

            if (trigger == BodyRigTrigger.Walk ? WalkOf(animation.Pose, animation.Gait) == number : number-- == 0)
                return animation;
        }

        return null;
    }

    /// <summary>The numbers of runs are those of the walks of the same poses and this.</summary>
    private const int RunNumbers = 64;

    /// <summary>The number of a pose's walk, by the pose's place among the poses; 0 for the standing body's, which is -1.</summary>
    public static int WalkOf(int pose, BodyRigGait gait = BodyRigGait.Walk)
    {
        return pose + 1 + (gait == BodyRigGait.Run ? RunNumbers : 0);
    }

    /// <summary>The pose that the walk of a number is for, or -1 for the standing body.</summary>
    public static int PoseOf(int walk)
    {
        return walk % RunNumbers - 1;
    }

    public static BodyRigGait GaitOf(int walk)
    {
        return walk >= RunNumbers ? BodyRigGait.Run : BodyRigGait.Walk;
    }

    /// <summary>The number of the walk that a body in a pose plays at a gait, which is that of the other when it has only that; null for none.</summary>
    public int? WalkFor(int pose, BodyRigGait gait)
    {
        foreach (var number in new[] { WalkOf(pose, gait), WalkOf(pose, gait == BodyRigGait.Run ? BodyRigGait.Walk : BodyRigGait.Run) })
        {
            if (Animation(BodyRigTrigger.Walk, number) != null)
                return number;
        }

        return null;
    }

    /// <summary>What the ways between the body's poses go by.</summary>
    public List<BodyRigNode> Nodes()
    {
        return Animations.FindAll(animation => animation.Trigger == BodyRigTrigger.Pose).ConvertAll(BodyRigNode.Of);
    }

    /// <summary>
    /// Takes animations away, and with a pose its walks. The walks left still belong to the poses they were made for, and loops
    /// still follow the same ones, or none when theirs is gone. What was struck from a pose is struck from where that was.
    /// </summary>
    public void RemoveAnimations(Predicate<BodyRigAnimation> gone)
    {
        var before = Animations.FindAll(animation => animation.Trigger == BodyRigTrigger.Pose);
        var loops = Animations.FindAll(animation => animation.Trigger == BodyRigTrigger.Loop);
        Animations.RemoveAll(gone);
        var kept = Animations.FindAll(animation => animation.Trigger == BodyRigTrigger.Loop);
        foreach (var loop in kept)
        {
            // One of a loop that was never there stays wrong, to be cleared.
            if (loop.Follows >= 0 && loop.Follows < loops.Count)
                loop.Follows = kept.IndexOf(loops[loop.Follows]);
        }

        var after = Animations.FindAll(animation => animation.Trigger == BodyRigTrigger.Pose);
        if (before.Count == after.Count)
            return;

        foreach (var pose in after)
        {
            var from = pose.From;
            for (var steps = 0; from >= 0 && from < before.Count && !after.Contains(before[from]) && steps < before.Count; steps++)
            {
                from = before[from].From;
            }

            // One from a pose that was never there stays wrong too.
            pose.From = from >= 0 && from < before.Count ? after.IndexOf(before[from]) : from;
        }

        // One of a pose that was never there stays wrong, to be refused.
        bool IsPoseWalk(BodyRigAnimation animation) =>
            animation.Trigger == BodyRigTrigger.Walk && animation.Pose >= 0 && animation.Pose < before.Count;

        Animations.RemoveAll(animation => IsPoseWalk(animation) && !after.Contains(before[animation.Pose]));
        foreach (var animation in Animations)
        {
            if (IsPoseWalk(animation))
                animation.Pose = after.IndexOf(before[animation.Pose]);
        }
    }

    /// <summary>The frames shown for a trigger, or null when the body has none.</summary>
    public List<BodyRigFrame>? Frames(BodyRigTrigger trigger, int number = 0)
    {
        return Animation(trigger, number)?.Frames;
    }

    /// <summary>How many animations of a trigger the body has; of walks, the standing body's and the poses' together.</summary>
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
    /// <param name="kind">The items it has to be for; one for all of them doesn't count for a kind.</param>
    public BodyRigAnchor? GetAnchor(BodyRigAnchorSlot slot, int part = -1, BodyRigItemKind kind = BodyRigItemKind.Any)
    {
        foreach (var anchor in Anchors)
        {
            if (anchor.Slot == slot && anchor.Kind == kind && (!BodyRigRules.IsPartAnchor(slot) || anchor.Part == part))
                return anchor;
        }

        return null;
    }

    /// <summary>The anchor an item of a kind goes by: its kind's own, or else the one for all.</summary>
    public BodyRigAnchor? AnchorFor(BodyRigAnchorSlot slot, int part, BodyRigItemKind kind)
    {
        return (kind != BodyRigItemKind.Any ? GetAnchor(slot, part, kind) : null) ?? GetAnchor(slot, part);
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

    /// <summary>The sides of garments its cloth is taken from.</summary>
    public BodyRigClothSides Cloth = new();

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
            Cloth = Cloth,
            Depth = Depth,
            Order = Order,
        };
    }

    public BodyRigPart Clone()
    {
        var clone = With((byte[]) Pixels.Clone());
        clone.Wears = (BodyRigWear[]) Wears.Clone();
        clone.Cloth = Cloth.Clone();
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

    /// <summary>Which of the slot's items it is for (<see cref="BodyRigFit.KindsOf"/>).</summary>
    public BodyRigItemKind Kind;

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

    /// <summary>In a frame, whether it is drawn, per facing, though the standing body hides it.</summary>
    public bool[] Shows = new bool[BodyRigRules.Facings];

    /// <summary>Whether an item is turned by its own long side first, per facing, so that <see cref="Turn"/> goes from there.</summary>
    public BodyRigLevel[] Levels = new BodyRigLevel[BodyRigRules.Facings];

    /// <summary>Whether it is flipped left to right, per facing. It is flipped first and turned after.</summary>
    public bool[] Flips = new bool[BodyRigRules.Facings];

    /// <summary>The facing whose art anatomy or an item shows, plus one, per facing; 0 for the facing's own.</summary>
    public int[] View = new int[BodyRigRules.Facings];

    /// <summary>Where an item is drawn among the parts, per facing, and the part that is over or under; -1 for none.</summary>
    public BodyRigOrder[] Orders = new BodyRigOrder[BodyRigRules.Facings];

    public int[] Beside = { -1, -1, -1, -1 };

    /// <summary>The box an item goes in by what shows of it, per facing. <see cref="X"/> and <see cref="Y"/> move it from there.</summary>
    public BodyRigBox[] Boxes = new BodyRigBox[BodyRigRules.Facings];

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
                           && !IsFlippedOrViewed && !IsScaled && !IsFitted;

    /// <summary>Whether it does anything that only the last version can hold.</summary>
    public bool IsFitted => ShowsAny
                            || Kind != BodyRigItemKind.Any
                            || Array.Exists(Orders, order => order != BodyRigOrder.None)
                            || Array.Exists(Levels, level => level != BodyRigLevel.None)
                            || Array.Exists(Boxes, box => box.IsSet || box.IsNoBox);

    /// <summary>Has the parts it names go by other numbers. What is beside one without a number is as if it never was.</summary>
    public void Renumber(Func<int, int> to)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (Beside[f] < 0)
                continue;

            Beside[f] = to(Beside[f]);
            if (Beside[f] < 0)
                Orders[f] = BodyRigOrder.None;
        }
    }

    /// <summary>Whether it shows anything that the standing body may hide.</summary>
    public bool ShowsAny => Array.Exists(Shows, shows => shows);

    /// <summary>Degrees as they are stored: from 0 up to a full turn.</summary>
    public static int CleanTurn(int degrees)
    {
        return (degrees % 360 + 360) % 360;
    }

    /// <summary>Keeps its moves and its boxes on a canvas. One with nothing left on it is none.</summary>
    public void Clamp(int canvas)
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            Boxes[f] = Boxes[f].Moved(0, 0, canvas);
            X[f] = Math.Clamp(X[f], -canvas, canvas);
            Y[f] = Math.Clamp(Y[f], -canvas, canvas);
        }
    }

    /// <summary>Copies what it does in one facing to another, flipped left to right if wanted.</summary>
    /// <param name="axis">Twice how far from the left of the canvas the middle is that a box is flipped about.</param>
    public void CopyFacing(int from, int to, bool flip, int axis = BodyRigRules.FrameSize)
    {
        Levels[to] = Levels[from];
        Orders[to] = Orders[from];
        Beside[to] = Beside[from];
        Boxes[to] = flip ? Boxes[from].Mirrored(axis) : Boxes[from];
        X[to] = flip ? -X[from] : X[from];
        Y[to] = Y[from];
        Turn[to] = CleanTurn(flip ? -Turn[from] : Turn[from]);
        Hides[to] = Hides[from];
        Shows[to] = Shows[from];
        // Art of the facing copied to is drawn flipped already.
        Flips[to] = Flips[from];
        View[to] = flip ? OtherSide(View[from]) : View[from];
    }

    /// <summary>The view of the side across from a side's; the front and the back are seen the same from both.</summary>
    public static int OtherSide(int view)
    {
        return view switch
        {
            3 => 4,
            4 => 3,
            _ => view,
        };
    }

    /// <summary>Flips it left to right, with east and west swapped.</summary>
    /// <param name="axis">Twice how far from the left of the canvas the middle is that a box is flipped about.</param>
    public void Mirror(int axis = BodyRigRules.FrameSize)
    {
        var from = Clone();
        int[] facings = { 0, 1, 3, 2 };
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            X[f] = -from.X[facings[f]];
            Y[f] = from.Y[facings[f]];
            Turn[f] = CleanTurn(-from.Turn[facings[f]]);
            Hides[f] = from.Hides[facings[f]];
            Shows[f] = from.Shows[facings[f]];
            Flips[f] = from.Flips[facings[f]];
            View[f] = OtherSide(from.View[facings[f]]);
            Levels[f] = from.Levels[facings[f]];
            Orders[f] = from.Orders[facings[f]];
            Beside[f] = from.Beside[facings[f]];
            Boxes[f] = from.Boxes[facings[f]].Mirrored(axis);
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
            Shows = (bool[]) Shows.Clone(),
            Flips = (bool[]) Flips.Clone(),
            View = (int[]) View.Clone(),
            Levels = (BodyRigLevel[]) Levels.Clone(),
            Orders = (BodyRigOrder[]) Orders.Clone(),
            Beside = (int[]) Beside.Clone(),
            Boxes = (BodyRigBox[]) Boxes.Clone(),
            Kind = Kind,
            Scale = Scale,
        };
    }
}
