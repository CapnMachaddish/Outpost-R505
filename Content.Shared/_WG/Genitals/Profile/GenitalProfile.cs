using Content.Shared._WG.Genitals.Prototypes;
using Content.Shared._WG.Intimacy;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Genitals.Profile;

/// <summary>Creator-time anatomy for one character. Organs are built from this in round.</summary>
/// <remarks>Immutable in practice (private setters, fresh factory instances, With* copies), so references can be shared.</remarks>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class GenitalProfile
{
    /// <summary>Schema written by this build.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Longest adult description kept, the same cap as the normal description.</summary>
    public const int MaxNsfwTextLength = 4096;

    /// <summary>A fresh, migrated profile with no anatomy.</summary>
    public static GenitalProfile Empty => new() { Version = CurrentVersion };

    /// <summary>A fresh profile that still needs the legacy marking migration.</summary>
    public static GenitalProfile Unmigrated => new() { Version = 0 };

    /// <summary>Schema version. Data with no version field is schema 1; 0 means not migrated yet.</summary>
    [DataField]
    public int Version { get; private set; } = 1;

    [DataField]
    public GenitalRevealMode RevealMode { get; private set; } = GenitalRevealMode.UndergarmentRemoval;

    [DataField]
    public PenisProfile? Penis { get; private set; }

    [DataField]
    public TesticlesProfile? Testicles { get; private set; }

    [DataField]
    public VaginaProfile? Vagina { get; private set; }

    [DataField]
    public bool Womb { get; private set; }

    [DataField]
    public BreastsProfile? Breasts { get; private set; }

    /// <summary>Fluid produced by this character when physical deposits are enabled.</summary>
    [DataField]
    public EjaculateType Ejaculate { get; private set; }

    /// <summary>Private interaction settings for this character.</summary>
    [DataField]
    public InteractionPhysiology Physiology { get; private set; } = new();

    /// <summary>Offer temporary attachment when initiating internal contact.</summary>
    [DataField]
    public bool CanKnot { get; private set; }

    /// <summary>Accept offers involving temporary attachment as the recipient.</summary>
    [DataField]
    public bool CanBeKnotted { get; private set; }

    /// <summary>Choose egg laying when receiving a successful conception attempt.</summary>
    [DataField]
    public bool LayEggs { get; private set; }

    /// <summary>Shell colour of the eggs this character lays.</summary>
    [DataField]
    public EggColor EggColor { get; private set; }

    /// <summary>The most eggs any server can allow in a clutch.</summary>
    public const int MostEggs = 24;

    /// <summary>Eggs in a clutch when nothing was chosen.</summary>
    public const int DefaultEggs = 3;

    /// <summary>The fewest eggs in a clutch from this character.</summary>
    [DataField]
    public int EggsFrom { get; private set; } = DefaultEggs;

    /// <summary>The most eggs in a clutch from this character.</summary>
    [DataField]
    public int EggsTo { get; private set; } = DefaultEggs;

    [DataField]
    public EggSize EggSize { get; private set; } = EggSize.Medium;

    /// <summary>Whether the character can cause or carry a pregnancy.</summary>
    [DataField]
    public bool Fertile { get; private set; }

    /// <summary>The chance per confirmed attempt when receiving, in percent.</summary>
    [DataField]
    public int PregnancyChance { get; private set; } = 100;

    /// <summary>Allowed routes when receiving. All require a womb.</summary>
    [DataField]
    public ConceptionRoute Routes { get; private set; }

    /// <summary>The character's adult description, shown on the examine card only to examiners who may read anatomy.</summary>
    [DataField]
    public string NsfwText { get; private set; } = string.Empty;

    /// <summary>Image URL shown beside the adult description, to the same examiners. Empty for none.</summary>
    [DataField]
    public string NsfwHeadshotUrl { get; private set; } = string.Empty;

    /// <summary>What the adult description says while the character plays a cyborg. Empty for none.</summary>
    [DataField]
    public string BorgNsfwText { get; private set; } = string.Empty;

    /// <summary>The stored column could not be fully read. The DB keeps its old text until anatomy is edited.</summary>
    /// <remarks>Load-time state: networked for the creator's warning, never written to exports.</remarks>
    public bool LoadFailed { get; private set; }

    /// <summary>Legacy "id@colours" marking strings removed by the migration, kept for one release so a revert can restore them.</summary>
    [DataField]
    public List<string>? LegacyMarkings { get; private set; }

    /// <summary>No organ is configured.</summary>
    public bool IsEmpty => Penis == null && Testicles == null && Vagina == null && !Womb && Breasts == null;

    private GenitalProfile()
    {
    }

    /// <summary>Deep copy.</summary>
    public GenitalProfile Clone()
    {
        return new GenitalProfile
        {
            Version = Version,
            RevealMode = RevealMode,
            Penis = Penis?.Clone(),
            Testicles = Testicles?.Clone(),
            Vagina = Vagina?.Clone(),
            Womb = Womb,
            Physiology = Physiology.Normalized(),
            Ejaculate = Enum.IsDefined(Ejaculate) ? Ejaculate : EjaculateType.Cum,
            CanKnot = CanKnot,
            CanBeKnotted = CanBeKnotted,
            LayEggs = LayEggs,
            EggColor = Enum.IsDefined(EggColor) ? EggColor : EggColor.White,
            EggsFrom = Math.Clamp(EggsFrom, 1, MostEggs),
            EggsTo = Math.Clamp(EggsTo, Math.Clamp(EggsFrom, 1, MostEggs), MostEggs),
            EggSize = Enum.IsDefined(EggSize) ? EggSize : EggSize.Medium,
            Fertile = Fertile,
            PregnancyChance = PregnancyChance,
            Routes = Routes,
            Breasts = Breasts?.Clone(),
            NsfwText = NsfwText,
            NsfwHeadshotUrl = NsfwHeadshotUrl,
            BorgNsfwText = BorgNsfwText,
            LoadFailed = LoadFailed,
            LegacyMarkings = LegacyMarkings == null ? null : new List<string>(LegacyMarkings),
        };
    }

    /// <summary>Field-by-field equality; LegacyMarkings is excluded.</summary>
    public bool MemberwiseEquals(GenitalProfile other)
    {
        if (ReferenceEquals(this, other))
            return true;

        return Version == other.Version
               && RevealMode == other.RevealMode
               && Womb == other.Womb
               && Ejaculate == other.Ejaculate
               && Physiology == other.Physiology
               && CanKnot == other.CanKnot
               && CanBeKnotted == other.CanBeKnotted
               && LayEggs == other.LayEggs
               && EggColor == other.EggColor
               && EggsFrom == other.EggsFrom
               && EggsTo == other.EggsTo
               && EggSize == other.EggSize
               && Fertile == other.Fertile
               && PregnancyChance == other.PregnancyChance
               && Routes == other.Routes
               && LoadFailed == other.LoadFailed
               && NsfwText == other.NsfwText
               && NsfwHeadshotUrl == other.NsfwHeadshotUrl
               && BorgNsfwText == other.BorgNsfwText
               && (Penis == null ? other.Penis == null : other.Penis != null && Penis.MemberwiseEquals(other.Penis))
               && (Testicles == null ? other.Testicles == null : other.Testicles != null && Testicles.MemberwiseEquals(other.Testicles))
               && (Vagina == null ? other.Vagina == null : other.Vagina != null && Vagina.MemberwiseEquals(other.Vagina))
               && (Breasts == null ? other.Breasts == null : other.Breasts != null && Breasts.MemberwiseEquals(other.Breasts));
    }

    public GenitalProfile WithRevealMode(GenitalRevealMode mode)
    {
        var copy = Edit();
        copy.RevealMode = mode;
        return copy;
    }

    /// <summary>Null clears the penis and its linked testicles.</summary>
    public GenitalProfile WithPenis(PenisProfile? penis)
    {
        var copy = Edit();
        copy.Penis = penis;
        if (penis == null)
            copy.Testicles = null;

        return copy;
    }

    public GenitalProfile WithTesticles(TesticlesProfile? testicles)
    {
        var copy = Edit();
        copy.Testicles = testicles;
        return copy;
    }

    /// <summary>Adding a vagina also adds the womb; removing it removes the womb.</summary>
    public GenitalProfile WithVagina(VaginaProfile? vagina)
    {
        var copy = Edit();
        if (vagina == null)
            copy.Womb = false;
        else if (Vagina == null)
            copy.Womb = true;

        copy.Vagina = vagina;
        return copy;
    }

    public GenitalProfile WithWomb(bool womb)
    {
        var copy = Edit();
        copy.Womb = womb;
        return copy;
    }

    public GenitalProfile WithBreasts(BreastsProfile? breasts)
    {
        var copy = Edit();
        copy.Breasts = breasts;
        return copy;
    }

    /// <summary>Save bounded interaction preferences independently of anatomy.</summary>
    public GenitalProfile WithPhysiology(InteractionPhysiology settings)
    {
        var copy = Edit();
        copy.Physiology = settings.Normalized();
        return copy;
    }

    /// <summary>Choose from known fluids only.</summary>
    public GenitalProfile WithEjaculate(EjaculateType fluid)
    {
        var copy = Edit();
        copy.Ejaculate = Enum.IsDefined(fluid) ? fluid : EjaculateType.Cum;
        return copy;
    }

    /// <summary>Set the two roles independently of fertility or shape.</summary>
    public GenitalProfile WithKnotting(bool canKnot, bool canBeKnotted)
    {
        var copy = Edit();
        copy.CanKnot = canKnot;
        copy.CanBeKnotted = canBeKnotted;
        return copy;
    }

    /// <summary>Choose the recipient's outcome independently of the donor's preferences.</summary>
    public GenitalProfile WithOviposition(bool enabled)
    {
        var copy = Edit();
        copy.LayEggs = enabled;
        return copy;
    }

    /// <summary>Choose from known shell colours only.</summary>
    public GenitalProfile WithEggColor(EggColor color)
    {
        var copy = Edit();
        copy.EggColor = Enum.IsDefined(color) ? color : EggColor.White;
        return copy;
    }

    /// <summary>Choose the range a clutch's size is drawn from. A range the wrong way round becomes its lower end.</summary>
    public GenitalProfile WithEggCount(int from, int to)
    {
        var copy = Edit();
        copy.EggsFrom = Math.Clamp(from, 1, MostEggs);
        copy.EggsTo = Math.Clamp(to, copy.EggsFrom, MostEggs);
        return copy;
    }

    public GenitalProfile WithEggSize(EggSize size)
    {
        var copy = Edit();
        copy.EggSize = Enum.IsDefined(size) ? size : EggSize.Medium;
        return copy;
    }

    /// <summary>Replace reproductive preferences independently of the current organ preset.</summary>
    public GenitalProfile WithFertility(bool fertile, int chance, ConceptionRoute routes)
    {
        var copy = Edit();
        copy.Fertile = fertile;
        copy.PregnancyChance = Math.Clamp(chance, 0, 100);
        copy.Routes = routes & ConceptionRoute.All;
        return copy;
    }

    public GenitalProfile WithNsfwText(string text)
    {
        var copy = Edit();
        copy.NsfwText = text;
        return copy;
    }

    public GenitalProfile WithNsfwHeadshotUrl(string url)
    {
        var copy = Edit();
        copy.NsfwHeadshotUrl = url;
        return copy;
    }

    public GenitalProfile WithBorgNsfwText(string text)
    {
        var copy = Edit();
        copy.BorgNsfwText = text;
        return copy;
    }

    /// <summary>Marks the profile as converted by the legacy migration and records the removed marking strings.</summary>
    public GenitalProfile AsMigrated(List<string>? legacy)
    {
        var copy = Edit();
        copy.LoadFailed = LoadFailed;
        copy.Version = CurrentVersion;
        copy.LegacyMarkings = legacy == null ? null : new List<string>(legacy);
        return copy;
    }

    /// <summary>This profile without the LoadFailed flag, so the next save writes it.</summary>
    public GenitalProfile WithoutLoadFailed()
    {
        return LoadFailed ? Edit() : this;
    }

    /// <summary>What could be read from a damaged column, flagged LoadFailed.</summary>
    public static GenitalProfile Failed(GenitalProfile partial)
    {
        var copy = partial.Clone();
        copy.LoadFailed = true;
        return copy;
    }

    /// <summary>Validator output: keeps LoadFailed, takes the filtered legacy list, and returns this instance when nothing changed.</summary>
    internal GenitalProfile Normalised(int version, GenitalRevealMode reveal, PenisProfile? penis, TesticlesProfile? testicles,
        VaginaProfile? vagina, bool womb, BreastsProfile? breasts, string nsfwText, string nsfwHeadshotUrl,
        string borgNsfwText, List<string>? legacy)
    {
        if (version == Version
            && Enum.IsDefined(Ejaculate)
            && Enum.IsDefined(EggColor)
            && Enum.IsDefined(EggSize)
            && EggsFrom >= 1 && EggsFrom <= EggsTo && EggsTo <= MostEggs
            && Physiology == Physiology.Normalized()
            && PregnancyChance is >= 0 and <= 100
            && (Routes & ~ConceptionRoute.All) == 0
            && nsfwText == NsfwText
            && nsfwHeadshotUrl == NsfwHeadshotUrl
            && borgNsfwText == BorgNsfwText
            && reveal == RevealMode
            && ReferenceEquals(penis, Penis)
            && ReferenceEquals(testicles, Testicles)
            && ReferenceEquals(vagina, Vagina)
            && womb == Womb
            && ReferenceEquals(breasts, Breasts)
            && ReferenceEquals(legacy, LegacyMarkings))
            return this;

        return new GenitalProfile
        {
            Version = version,
            RevealMode = reveal,
            Penis = penis,
            Testicles = testicles,
            Vagina = vagina,
            Womb = womb,
            Physiology = Physiology.Normalized(),
            Ejaculate = Enum.IsDefined(Ejaculate) ? Ejaculate : EjaculateType.Cum,
            CanKnot = CanKnot,
            CanBeKnotted = CanBeKnotted,
            LayEggs = LayEggs,
            EggColor = Enum.IsDefined(EggColor) ? EggColor : EggColor.White,
            EggsFrom = Math.Clamp(EggsFrom, 1, MostEggs),
            EggsTo = Math.Clamp(EggsTo, Math.Clamp(EggsFrom, 1, MostEggs), MostEggs),
            EggSize = Enum.IsDefined(EggSize) ? EggSize : EggSize.Medium,
            Fertile = Fertile,
            PregnancyChance = Math.Clamp(PregnancyChance, 0, 100),
            Routes = Routes & ConceptionRoute.All,
            Breasts = breasts,
            NsfwText = nsfwText,
            NsfwHeadshotUrl = nsfwHeadshotUrl,
            BorgNsfwText = borgNsfwText,
            LoadFailed = LoadFailed,
            LegacyMarkings = legacy,
        };
    }

    /// <summary>Shallow copy for With*: sub-profiles are immutable, so they are shared. Every edit clears LoadFailed.</summary>
    private GenitalProfile Edit()
    {
        return new GenitalProfile
        {
            Version = Version,
            RevealMode = RevealMode,
            Penis = Penis,
            Testicles = Testicles,
            Vagina = Vagina,
            Womb = Womb,
            Physiology = Physiology.Normalized(),
            Ejaculate = Enum.IsDefined(Ejaculate) ? Ejaculate : EjaculateType.Cum,
            CanKnot = CanKnot,
            CanBeKnotted = CanBeKnotted,
            LayEggs = LayEggs,
            EggColor = Enum.IsDefined(EggColor) ? EggColor : EggColor.White,
            EggsFrom = Math.Clamp(EggsFrom, 1, MostEggs),
            EggsTo = Math.Clamp(EggsTo, Math.Clamp(EggsFrom, 1, MostEggs), MostEggs),
            EggSize = Enum.IsDefined(EggSize) ? EggSize : EggSize.Medium,
            Fertile = Fertile,
            PregnancyChance = PregnancyChance,
            Routes = Routes,
            Breasts = Breasts,
            NsfwText = NsfwText,
            NsfwHeadshotUrl = NsfwHeadshotUrl,
            BorgNsfwText = BorgNsfwText,
            LoadFailed = false,
            LegacyMarkings = LegacyMarkings,
        };
    }
}

/// <summary>Penis configuration. Testicles are a linked option held on GenitalProfile.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class PenisProfile
{
    [DataField(required: true)]
    public ProtoId<GenitalShapePrototype> Shape { get; private set; }

    /// <summary>Erect length in centimetres, clamped to the settings range.</summary>
    [DataField]
    public int LengthCm { get; private set; } = 15;

    [DataField]
    public SheathType Sheath { get; private set; } = SheathType.None;

    [DataField]
    public bool MatchSkin { get; private set; } = true;

    /// <summary>Used when MatchSkin is false.</summary>
    [DataField]
    public Color Color { get; private set; } = Color.White;

    [DataField]
    public bool SheathMatchSkin { get; private set; } = true;

    /// <summary>Sheath outer colour, used when SheathMatchSkin is false.</summary>
    [DataField]
    public Color SheathColor { get; private set; } = Color.White;

    [DataField]
    public GenitalVisibility Visibility { get; private set; } = GenitalVisibility.Normal;

    private PenisProfile()
    {
    }

    public PenisProfile(ProtoId<GenitalShapePrototype> shape, int lengthCm = 15, SheathType sheath = SheathType.None,
        bool matchSkin = true, Color? color = null, bool sheathMatchSkin = true, Color? sheathColor = null,
        GenitalVisibility visibility = GenitalVisibility.Normal)
    {
        Shape = shape;
        LengthCm = lengthCm;
        Sheath = sheath;
        MatchSkin = matchSkin;
        Color = color ?? Color.White;
        SheathMatchSkin = sheathMatchSkin;
        SheathColor = sheathColor ?? Color.White;
        Visibility = visibility;
    }

    /// <summary>Copy with the given values changed.</summary>
    public PenisProfile With(ProtoId<GenitalShapePrototype>? shape = null, int? lengthCm = null, SheathType? sheath = null,
        bool? matchSkin = null, Color? color = null, bool? sheathMatchSkin = null, Color? sheathColor = null,
        GenitalVisibility? visibility = null)
    {
        return new PenisProfile(
            shape ?? Shape,
            lengthCm ?? LengthCm,
            sheath ?? Sheath,
            matchSkin ?? MatchSkin,
            color ?? Color,
            sheathMatchSkin ?? SheathMatchSkin,
            sheathColor ?? SheathColor,
            visibility ?? Visibility);
    }

    public PenisProfile Clone()
    {
        return With();
    }

    public bool MemberwiseEquals(PenisProfile other)
    {
        return Shape == other.Shape
               && LengthCm == other.LengthCm
               && Sheath == other.Sheath
               && MatchSkin == other.MatchSkin
               && Color.Equals(other.Color)
               && SheathMatchSkin == other.SheathMatchSkin
               && SheathColor.Equals(other.SheathColor)
               && Visibility == other.Visibility;
    }
}

/// <summary>Testicles configuration. A null profile means none; Internal builds an organ with no art.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class TesticlesProfile
{
    [DataField]
    public TesticleType Type { get; private set; } = TesticleType.External;

    /// <summary>1-5; ignored for Internal.</summary>
    [DataField]
    public int Size { get; private set; } = 2;

    [DataField]
    public bool MatchSkin { get; private set; } = true;

    [DataField]
    public Color Color { get; private set; } = Color.White;

    [DataField]
    public GenitalVisibility Visibility { get; private set; } = GenitalVisibility.Normal;

    private TesticlesProfile()
    {
    }

    public TesticlesProfile(TesticleType type, int size = 2, bool matchSkin = true, Color? color = null,
        GenitalVisibility visibility = GenitalVisibility.Normal)
    {
        Type = type;
        Size = size;
        MatchSkin = matchSkin;
        Color = color ?? Color.White;
        Visibility = visibility;
    }

    /// <summary>Copy with the given values changed.</summary>
    public TesticlesProfile With(TesticleType? type = null, int? size = null, bool? matchSkin = null, Color? color = null,
        GenitalVisibility? visibility = null)
    {
        return new TesticlesProfile(
            type ?? Type,
            size ?? Size,
            matchSkin ?? MatchSkin,
            color ?? Color,
            visibility ?? Visibility);
    }

    public TesticlesProfile Clone()
    {
        return With();
    }

    public bool MemberwiseEquals(TesticlesProfile other)
    {
        return Type == other.Type
               && Size == other.Size
               && MatchSkin == other.MatchSkin
               && Color.Equals(other.Color)
               && Visibility == other.Visibility;
    }
}

/// <summary>Vagina configuration. The womb is a separate flag on GenitalProfile.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class VaginaProfile
{
    [DataField(required: true)]
    public ProtoId<GenitalShapePrototype> Shape { get; private set; }

    [DataField]
    public bool MatchSkin { get; private set; } = true;

    [DataField]
    public Color Color { get; private set; } = Color.White;

    [DataField]
    public GenitalVisibility Visibility { get; private set; } = GenitalVisibility.Normal;

    private VaginaProfile()
    {
    }

    public VaginaProfile(ProtoId<GenitalShapePrototype> shape, bool matchSkin = true, Color? color = null,
        GenitalVisibility visibility = GenitalVisibility.Normal)
    {
        Shape = shape;
        MatchSkin = matchSkin;
        Color = color ?? Color.White;
        Visibility = visibility;
    }

    /// <summary>Copy with the given values changed.</summary>
    public VaginaProfile With(ProtoId<GenitalShapePrototype>? shape = null, bool? matchSkin = null, Color? color = null,
        GenitalVisibility? visibility = null)
    {
        return new VaginaProfile(
            shape ?? Shape,
            matchSkin ?? MatchSkin,
            color ?? Color,
            visibility ?? Visibility);
    }

    public VaginaProfile Clone()
    {
        return With();
    }

    public bool MemberwiseEquals(VaginaProfile other)
    {
        return Shape == other.Shape
               && MatchSkin == other.MatchSkin
               && Color.Equals(other.Color)
               && Visibility == other.Visibility;
    }
}

/// <summary>Breasts configuration.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class BreastsProfile
{
    [DataField(required: true)]
    public ProtoId<GenitalShapePrototype> Shape { get; private set; }

    /// <summary>1-19: cups A-O, then oversize grades 1-4.</summary>
    [DataField]
    public int Cup { get; private set; } = 3;

    [DataField]
    public bool Lactation { get; private set; }

    [DataField]
    public bool MatchSkin { get; private set; } = true;

    [DataField]
    public Color Color { get; private set; } = Color.White;

    [DataField]
    public GenitalVisibility Visibility { get; private set; } = GenitalVisibility.Normal;

    private BreastsProfile()
    {
    }

    public BreastsProfile(ProtoId<GenitalShapePrototype> shape, int cup = 3, bool lactation = false, bool matchSkin = true,
        Color? color = null, GenitalVisibility visibility = GenitalVisibility.Normal)
    {
        Shape = shape;
        Cup = cup;
        Lactation = lactation;
        MatchSkin = matchSkin;
        Color = color ?? Color.White;
        Visibility = visibility;
    }

    /// <summary>Copy with the given values changed.</summary>
    public BreastsProfile With(ProtoId<GenitalShapePrototype>? shape = null, int? cup = null, bool? lactation = null,
        bool? matchSkin = null, Color? color = null, GenitalVisibility? visibility = null)
    {
        return new BreastsProfile(
            shape ?? Shape,
            cup ?? Cup,
            lactation ?? Lactation,
            matchSkin ?? MatchSkin,
            color ?? Color,
            visibility ?? Visibility);
    }

    public BreastsProfile Clone()
    {
        return With();
    }

    public bool MemberwiseEquals(BreastsProfile other)
    {
        return Shape == other.Shape
               && Cup == other.Cup
               && Lactation == other.Lactation
               && MatchSkin == other.MatchSkin
               && Color.Equals(other.Color)
               && Visibility == other.Visibility;
    }
}
