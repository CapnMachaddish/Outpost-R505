using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Prototypes;

namespace Content.Server._WG.Genitals;

/// <summary>DB mapping for GenitalProfile, stored as versioned JSON in profile.genitals. Reading never throws.</summary>
/// <remarks>Private DTOs keep the DB format independent of DataField names. Enums are written as names and parsed per field.</remarks>
public static class GenitalProfileJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Schema of a column without "v"; stays 1 when CurrentVersion moves, so unversioned data is still upgraded.</summary>
    private const int UnversionedSchema = 1;

    /// <summary>
    /// "" for an untouched unmigrated (version 0) profile, so the column stays unmigrated; otherwise JSON with the profile's
    /// own version. An edited version-0 profile is written as the current schema, so the edit is not lost.
    /// </summary>
    public static string Serialize(GenitalProfile? profile)
    {
        if (profile == null || (profile.Version <= 0 && IsUntouched(profile)))
            return string.Empty;

        var dto = new GenitalProfileDto
        {
            V = profile.Version > 0 ? profile.Version : GenitalProfile.CurrentVersion,
            Reveal = profile.RevealMode.ToString(),
            Penis = profile.Penis is { } penis
                ? new PenisDto
                {
                    Shape = penis.Shape.Id,
                    LengthCm = penis.LengthCm,
                    Sheath = penis.Sheath.ToString(),
                    MatchSkin = penis.MatchSkin,
                    Color = ToHex(penis.Color),
                    SheathMatchSkin = penis.SheathMatchSkin,
                    SheathColor = ToHex(penis.SheathColor),
                    Visibility = Stored(penis.Visibility),
                    UnderClothing = IsUnder(penis.Visibility),
                }
                : null,
            Testicles = profile.Testicles is { } testicles
                ? new TesticlesDto
                {
                    Type = testicles.Type.ToString(),
                    Size = testicles.Size,
                    MatchSkin = testicles.MatchSkin,
                    Color = ToHex(testicles.Color),
                    Visibility = Stored(testicles.Visibility),
                    UnderClothing = IsUnder(testicles.Visibility),
                }
                : null,
            Vagina = profile.Vagina is { } vagina
                ? new VaginaDto
                {
                    Shape = vagina.Shape.Id,
                    MatchSkin = vagina.MatchSkin,
                    Color = ToHex(vagina.Color),
                    Visibility = Stored(vagina.Visibility),
                    UnderClothing = IsUnder(vagina.Visibility),
                }
                : null,
            Womb = profile.Womb,
            Sensitivity = profile.Physiology.Sensitivity,
            DecayPerMinute = profile.Physiology.DecayPerMinute,
            RecoverySeconds = profile.Physiology.RecoverySeconds,
            ProductionPerMinute = profile.Physiology.ProductionPerMinute,
            Capacity = profile.Physiology.Capacity,
            KnotSeconds = profile.Physiology.KnotSeconds,
            PreferredIntensity = profile.Physiology.PreferredIntensity.ToString(),
            Expression = profile.Physiology.Reactions.Expression.ToString(),
            Voice = profile.Physiology.Reactions.Voice.ToString(),
            Motion = profile.Physiology.Reactions.Motion.ToString(),
            ReactionStyle = profile.Physiology.Reactions.Style.ToString(),
            SpeciesReactions = profile.Physiology.Reactions.Species,
            AutoEmotes = profile.Physiology.Reactions.Emotes,
            PauseAt = profile.Physiology.Reactions.PauseAt,
            Ejaculate = profile.Ejaculate.ToString(),
            CanKnot = profile.CanKnot,
            CanBeKnotted = profile.CanBeKnotted,
            LayEggs = profile.LayEggs,
            EggColor = profile.EggColor.ToString(),
            EggsFrom = profile.EggsFrom,
            EggsTo = profile.EggsTo,
            EggSize = profile.EggSize.ToString(),
            Fertile = profile.Fertile,
            Chance = profile.PregnancyChance,
            Routes = profile.Routes.ToString(),
            Breasts = profile.Breasts is { } breasts
                ? new BreastsDto
                {
                    Shape = breasts.Shape.Id,
                    Cup = breasts.Cup,
                    Lactation = breasts.Lactation,
                    MatchSkin = breasts.MatchSkin,
                    Color = ToHex(breasts.Color),
                    Visibility = Stored(breasts.Visibility),
                    UnderClothing = IsUnder(breasts.Visibility),
                }
                : null,
            Nsfw = string.IsNullOrEmpty(profile.NsfwText) ? null : profile.NsfwText,
            Headshot = string.IsNullOrEmpty(profile.NsfwHeadshotUrl) ? null : profile.NsfwHeadshotUrl,
            BorgNsfw = string.IsNullOrEmpty(profile.BorgNsfwText) ? null : profile.BorgNsfwText,
            Legacy = profile.LegacyMarkings,
        };

        return JsonSerializer.Serialize(dto, Options);
    }

    /// <summary>null when the column is empty; a LoadFailed profile holding what could be read when it cannot be fully read.</summary>
    public static GenitalProfile? Deserialize(string? json, ISawmill log, int profileId)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                log.Error($"Profile {profileId}: anatomy column is not a JSON object; kept unchanged until anatomy is edited.");
                return GenitalProfile.Failed(GenitalProfile.Empty);
            }

            return Read(root, log, profileId);
        }
        catch (JsonException e)
        {
            log.Error($"Profile {profileId}: anatomy column is not valid JSON ({e.Message}); kept unchanged until anatomy is edited.");
            return GenitalProfile.Failed(GenitalProfile.Empty);
        }
        catch (Exception e)
        {
            log.Error($"Profile {profileId}: anatomy column could not be read; kept unchanged until anatomy is edited. {e}");
            return GenitalProfile.Failed(GenitalProfile.Empty);
        }
    }

    /// <summary>Reads each property on its own, so one bad organ never discards the others.</summary>
    private static GenitalProfile Read(JsonElement root, ISawmill log, int profileId)
    {
        var failures = new List<string>();

        var version = UnversionedSchema;
        if (root.TryGetProperty("v", out var v))
        {
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var parsed) && parsed >= 0)
                version = parsed;
            else
                failures.Add("v");
        }

        var reveal = GenitalRevealMode.UndergarmentRemoval;
        if (root.TryGetProperty("reveal", out var revealElement)
            && (revealElement.ValueKind != JsonValueKind.String || !TryParseEnum(revealElement.GetString(), GenitalRevealMode.UndergarmentRemoval, out reveal)))
        {
            reveal = GenitalRevealMode.UndergarmentRemoval;
            failures.Add("reveal");
        }

        var penis = ReadOrgan<PenisDto, PenisProfile>(root, "penis", ToPenis, failures);
        var testicles = ReadOrgan<TesticlesDto, TesticlesProfile>(root, "testicles", ToTesticles, failures);
        var vagina = ReadOrgan<VaginaDto, VaginaProfile>(root, "vagina", ToVagina, failures);
        var breasts = ReadOrgan<BreastsDto, BreastsProfile>(root, "breasts", ToBreasts, failures);

        bool ReadToggle(string key)
        {
            if (!root.TryGetProperty(key, out var value))
                return false;
            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return value.GetBoolean();

            failures.Add(key);
            return false;
        }

        int ReadNumber(string key, int fallback)
        {
            if (!root.TryGetProperty(key, out var value))
                return fallback;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
                return number;

            failures.Add(key);
            return fallback;
        }

        T ReadChoice<T>(string key) where T : struct, Enum
        {
            if (!root.TryGetProperty(key, out var item))
                return default;
            if (item.ValueKind == JsonValueKind.String && TryParseEnum(item.GetString(), default(T), out var choice))
                return choice;
            failures.Add(key);
            return default;
        }

        var settings = new InteractionPhysiology();
        var intensity = settings.PreferredIntensity;
        if (root.TryGetProperty("preferredIntensity", out var preferred)
            && (preferred.ValueKind != JsonValueKind.String
                || !TryParseEnum(preferred.GetString(), settings.PreferredIntensity, out intensity)))
        {
            intensity = settings.PreferredIntensity;
            failures.Add("preferredIntensity");
        }

        var ejaculate = EjaculateType.Cum;
        if (root.TryGetProperty("ejaculate", out var fluid)
            && (fluid.ValueKind != JsonValueKind.String || !TryParseEnum(fluid.GetString(), EjaculateType.Cum, out ejaculate)))
        {
            ejaculate = EjaculateType.Cum;
            failures.Add("ejaculate");
        }

        var eggColor = EggColor.White;
        if (root.TryGetProperty("eggColor", out var shell)
            && (shell.ValueKind != JsonValueKind.String || !TryParseEnum(shell.GetString(), EggColor.White, out eggColor)))
        {
            eggColor = EggColor.White;
            failures.Add("eggColor");
        }

        var eggSize = EggSize.Medium;
        if (root.TryGetProperty("eggSize", out var girth)
            && (girth.ValueKind != JsonValueKind.String || !TryParseEnum(girth.GetString(), EggSize.Medium, out eggSize)))
        {
            eggSize = EggSize.Medium;
            failures.Add("eggSize");
        }

        var womb = ReadToggle("womb");
        var fertile = ReadToggle("fertile");
        var chance = 100;
        var routes = ConceptionRoute.None;
        if (root.TryGetProperty("chance", out var percent)
            && (percent.ValueKind != JsonValueKind.Number || !percent.TryGetInt32(out chance) || chance is < 0 or > 100))
        {
            chance = 0;
            failures.Add("chance");
        }

        if (root.TryGetProperty("routes", out var allowed)
            && (allowed.ValueKind != JsonValueKind.String
                || !Enum.TryParse(allowed.GetString(), out routes) || (routes & ~ConceptionRoute.All) != 0))
        {
            routes = ConceptionRoute.None;
            failures.Add("routes");
        }

        var nsfw = string.Empty;
        if (root.TryGetProperty("nsfw", out var nsfwElement) && nsfwElement.ValueKind != JsonValueKind.Null)
        {
            if (nsfwElement.ValueKind == JsonValueKind.String)
                nsfw = nsfwElement.GetString() ?? string.Empty;
            else
                failures.Add("nsfw");
        }

        var headshot = string.Empty;
        if (root.TryGetProperty("headshot", out var headshotElement) && headshotElement.ValueKind != JsonValueKind.Null)
        {
            if (headshotElement.ValueKind == JsonValueKind.String)
                headshot = headshotElement.GetString() ?? string.Empty;
            else
                failures.Add("headshot");
        }

        var borgNsfw = string.Empty;
        if (root.TryGetProperty("borgNsfw", out var borgElement) && borgElement.ValueKind != JsonValueKind.Null)
        {
            if (borgElement.ValueKind == JsonValueKind.String)
                borgNsfw = borgElement.GetString() ?? string.Empty;
            else
                failures.Add("borgNsfw");
        }

        List<string>? legacy = null;
        if (root.TryGetProperty("legacy", out var legacyElement) && legacyElement.ValueKind != JsonValueKind.Null)
        {
            try
            {
                legacy = legacyElement.Deserialize<List<string>>(Options);
            }
            catch (JsonException)
            {
                failures.Add("legacy");
            }
        }

        // With* keeps the version of the instance it starts from; testicles after the penis, the womb after the vagina.
        var profile = (version == 0 ? GenitalProfile.Unmigrated : GenitalProfile.Empty)
            .WithRevealMode(reveal)
            .WithPenis(penis)
            .WithTesticles(testicles)
            .WithVagina(vagina)
            .WithWomb(womb)
            .WithEjaculate(ejaculate)
            .WithPhysiology(settings with
            {
                Sensitivity = ReadNumber("sensitivity", settings.Sensitivity),
                DecayPerMinute = ReadNumber("decayPerMinute", settings.DecayPerMinute),
                RecoverySeconds = ReadNumber("recoverySeconds", settings.RecoverySeconds),
                ProductionPerMinute = ReadNumber("productionPerMinute", settings.ProductionPerMinute),
                Capacity = ReadNumber("capacity", settings.Capacity),
                KnotSeconds = ReadNumber("knotSeconds", settings.KnotSeconds),
                PreferredIntensity = intensity,
                Reactions = new ReactionOptions(ReadChoice<Expression>("expression"), ReadChoice<VocalRate>("voice"),
                    ReadChoice<MotionLevel>("motion"), ReadChoice<ReactionStyle>("reactionStyle"),
                    ReadToggle("speciesReactions"), ReadToggle("autoEmotes"), ReadNumber("pauseAt", 0)).Normalized(),
            })
            .WithKnotting(ReadToggle("canKnot"), ReadToggle("canBeKnotted"))
            .WithOviposition(ReadToggle("layEggs"))
            .WithEggColor(eggColor)
            .WithEggCount(ReadNumber("eggsFrom", GenitalProfile.DefaultEggs), ReadNumber("eggsTo", GenitalProfile.DefaultEggs))
            .WithEggSize(eggSize)
            .WithFertility(fertile, chance, routes)
            .WithBreasts(breasts)
            .WithNsfwText(nsfw)
            .WithNsfwHeadshotUrl(headshot)
            .WithBorgNsfwText(borgNsfw);

        if (legacy != null && version != 0)
            profile = profile.AsMigrated(legacy);

        // A newer schema may hold fields this build cannot read; rewriting it as this schema would drop them.
        if (version > GenitalProfile.CurrentVersion)
        {
            log.Warning($"Profile {profileId}: anatomy schema v{version} is newer than this build; kept unchanged until anatomy is edited.");
            return GenitalProfile.Failed(profile);
        }

        if (failures.Count == 0)
            return profile;

        log.Warning($"Profile {profileId}: anatomy column partly unreadable ({string.Join(", ", failures)}); kept unchanged until anatomy is edited.");
        return GenitalProfile.Failed(profile);
    }

    /// <summary>One organ object, or null when absent. An unreadable object is recorded as a failure and skipped.</summary>
    private static TOrgan? ReadOrgan<TDto, TOrgan>(JsonElement root, string name, Func<TDto, TOrgan?> convert, List<string> failures)
        where TDto : class
        where TOrgan : class
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
            return null;

        try
        {
            if (element.ValueKind == JsonValueKind.Object
                && element.Deserialize<TDto>(Options) is { } dto
                && convert(dto) is { } organ)
            {
                return organ;
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        {
            // Wrong value types; recorded below.
        }

        failures.Add(name);
        return null;
    }

    private static PenisProfile? ToPenis(PenisDto dto)
    {
        if (string.IsNullOrEmpty(dto.Shape)
            || !TryParseEnum(dto.Sheath, SheathType.None, out var sheath)
            || !TryParseVisibility(dto.Visibility, dto.UnderClothing, out var visibility)
            || !TryParseColor(dto.Color, out var color)
            || !TryParseColor(dto.SheathColor, out var sheathColor))
        {
            return null;
        }

        return new PenisProfile(CurrentShape(dto.Shape), dto.LengthCm ?? 15, sheath, dto.MatchSkin ?? true, color,
            dto.SheathMatchSkin ?? true, sheathColor, visibility);
    }

    private static TesticlesProfile? ToTesticles(TesticlesDto dto)
    {
        if (!TryParseEnum(dto.Type, TesticleType.External, out var type)
            || !TryParseVisibility(dto.Visibility, dto.UnderClothing, out var visibility)
            || !TryParseColor(dto.Color, out var color))
        {
            return null;
        }

        return new TesticlesProfile(type, dto.Size ?? 2, dto.MatchSkin ?? true, color, visibility);
    }

    private static VaginaProfile? ToVagina(VaginaDto dto)
    {
        if (string.IsNullOrEmpty(dto.Shape)
            || !TryParseVisibility(dto.Visibility, dto.UnderClothing, out var visibility)
            || !TryParseColor(dto.Color, out var color))
        {
            return null;
        }

        return new VaginaProfile(CurrentShape(dto.Shape), dto.MatchSkin ?? true, color, visibility);
    }

    private static BreastsProfile? ToBreasts(BreastsDto dto)
    {
        if (string.IsNullOrEmpty(dto.Shape)
            || !TryParseVisibility(dto.Visibility, dto.UnderClothing, out var visibility)
            || !TryParseColor(dto.Color, out var color))
        {
            return null;
        }

        return new BreastsProfile(CurrentShape(dto.Shape), dto.Cup ?? 3, dto.Lactation ?? false, dto.MatchSkin ?? true, color, visibility);
    }

    /// <summary>A stored shape id, with renamed ids mapped to the current one.</summary>
    private static string CurrentShape(string id)
    {
        return WGLegacyPrototypeIds.Resolve(WGLegacyPrototypeIds.GenitalShapes, id);
    }

    /// <summary>Holds nothing a player chose: what an empty column loads as. Only an edit changes a version-0 profile.</summary>
    private static bool IsUntouched(GenitalProfile profile)
    {
        return profile.IsEmpty && profile.Ejaculate == EjaculateType.Cum && profile.Physiology == new InteractionPhysiology()
               && !profile.CanKnot && !profile.CanBeKnotted && !profile.LayEggs && profile.EggColor == EggColor.White
               && profile.EggsFrom == GenitalProfile.DefaultEggs && profile.EggsTo == GenitalProfile.DefaultEggs && profile.EggSize == EggSize.Medium && !profile.Fertile && profile.PregnancyChance == 100
               && profile.Routes == ConceptionRoute.None && profile.RevealMode == GenitalRevealMode.UndergarmentRemoval
               && string.IsNullOrEmpty(profile.NsfwText)
               && string.IsNullOrEmpty(profile.NsfwHeadshotUrl)
               && string.IsNullOrEmpty(profile.BorgNsfwText);
    }

    /// <summary>
    /// The name a visibility is stored under. A build that doesn't know the setting drops an organ whose name it can't
    /// read, so showing under clothing is stored as Normal with a mark beside it that such a build skips.
    /// </summary>
    private static string Stored(GenitalVisibility visibility)
    {
        return (visibility == GenitalVisibility.ShowUnderClothing ? GenitalVisibility.Normal : visibility).ToString();
    }

    /// <summary>The mark beside a visibility; null, which isn't written, for every other setting.</summary>
    private static bool? IsUnder(GenitalVisibility visibility)
    {
        return visibility == GenitalVisibility.ShowUnderClothing ? true : null;
    }

    private static bool TryParseVisibility(string? name, bool? under, out GenitalVisibility visibility)
    {
        if (!TryParseEnum(name, GenitalVisibility.Normal, out visibility))
            return false;

        if (under == true && visibility == GenitalVisibility.Normal)
            visibility = GenitalVisibility.ShowUnderClothing;

        return true;
    }

    /// <summary>A defined enum name; null gives the fallback. Unknown names and numbers fail.</summary>
    private static bool TryParseEnum<T>(string? name, T fallback, out T value) where T : struct, Enum
    {
        if (name == null)
        {
            value = fallback;
            return true;
        }

        if (name.Length > 0 && char.IsLetter(name[0]) && Enum.TryParse(name, false, out value) && Enum.IsDefined(value))
            return true;

        value = fallback;
        return false;
    }

    /// <summary>A #RRGGBB colour; null gives white.</summary>
    private static bool TryParseColor(string? hex, out Color color)
    {
        if (hex == null)
        {
            color = Color.White;
            return true;
        }

        if (Color.TryFromHex(hex, out var parsed))
        {
            color = parsed;
            return true;
        }

        color = Color.White;
        return false;
    }

    /// <summary>#RRGGBB with rounded channels; alpha is always opaque for anatomy.</summary>
    private static string ToHex(Color color)
    {
        return $"#{ToByte(color.R):X2}{ToByte(color.G):X2}{ToByte(color.B):X2}";
    }

    private static byte ToByte(float channel)
    {
        return float.IsFinite(channel) ? (byte) MathF.Round(Math.Clamp(channel, 0f, 1f) * 255f) : (byte) 255;
    }

    private sealed record GenitalProfileDto
    {
        [JsonPropertyName("v")] public int V { get; init; }
        [JsonPropertyName("reveal")] public string Reveal { get; init; } = string.Empty;
        [JsonPropertyName("penis")] public PenisDto? Penis { get; init; }
        [JsonPropertyName("testicles")] public TesticlesDto? Testicles { get; init; }
        [JsonPropertyName("vagina")] public VaginaDto? Vagina { get; init; }
        [JsonPropertyName("womb")] public bool Womb { get; init; }
        [JsonPropertyName("sensitivity")] public int Sensitivity { get; init; }
        [JsonPropertyName("decayPerMinute")] public int DecayPerMinute { get; init; }
        [JsonPropertyName("recoverySeconds")] public int RecoverySeconds { get; init; }
        [JsonPropertyName("productionPerMinute")] public int ProductionPerMinute { get; init; }
        [JsonPropertyName("capacity")] public int Capacity { get; init; }
        [JsonPropertyName("knotSeconds")] public int KnotSeconds { get; init; }
        [JsonPropertyName("expression")] public string? Expression { get; init; }
        [JsonPropertyName("voice")] public string? Voice { get; init; }
        [JsonPropertyName("motion")] public string? Motion { get; init; }
        [JsonPropertyName("reactionStyle")] public string? ReactionStyle { get; init; }
        [JsonPropertyName("speciesReactions")] public bool SpeciesReactions { get; init; }
        [JsonPropertyName("autoEmotes")] public bool AutoEmotes { get; init; }
        [JsonPropertyName("pauseAt")] public int PauseAt { get; init; }
        [JsonPropertyName("preferredIntensity")] public string? PreferredIntensity { get; init; }
        [JsonPropertyName("ejaculate")] public string? Ejaculate { get; init; }
        [JsonPropertyName("canKnot")] public bool CanKnot { get; init; }
        [JsonPropertyName("canBeKnotted")] public bool CanBeKnotted { get; init; }
        [JsonPropertyName("layEggs")] public bool LayEggs { get; init; }
        [JsonPropertyName("eggColor")] public string? EggColor { get; init; }
        [JsonPropertyName("eggsFrom")] public int EggsFrom { get; init; }
        [JsonPropertyName("eggsTo")] public int EggsTo { get; init; }
        [JsonPropertyName("eggSize")] public string? EggSize { get; init; }
        [JsonPropertyName("fertile")] public bool Fertile { get; init; }
        [JsonPropertyName("chance")] public int Chance { get; init; }
        [JsonPropertyName("routes")] public string Routes { get; init; } = string.Empty;
        [JsonPropertyName("breasts")] public BreastsDto? Breasts { get; init; }
        [JsonPropertyName("nsfw")] public string? Nsfw { get; init; }
        [JsonPropertyName("headshot")] public string? Headshot { get; init; }
        [JsonPropertyName("borgNsfw")] public string? BorgNsfw { get; init; }
        [JsonPropertyName("legacy")] public List<string>? Legacy { get; init; }
    }

    private sealed record PenisDto
    {
        [JsonPropertyName("shape")] public string? Shape { get; init; }
        [JsonPropertyName("lengthCm")] public int? LengthCm { get; init; }
        [JsonPropertyName("sheath")] public string? Sheath { get; init; }
        [JsonPropertyName("matchSkin")] public bool? MatchSkin { get; init; }
        [JsonPropertyName("color")] public string? Color { get; init; }
        [JsonPropertyName("sheathMatchSkin")] public bool? SheathMatchSkin { get; init; }
        [JsonPropertyName("sheathColor")] public string? SheathColor { get; init; }
        [JsonPropertyName("visibility")] public string? Visibility { get; init; }
        [JsonPropertyName("underClothing")] public bool? UnderClothing { get; init; }
    }

    private sealed record TesticlesDto
    {
        [JsonPropertyName("type")] public string? Type { get; init; }
        [JsonPropertyName("size")] public int? Size { get; init; }
        [JsonPropertyName("matchSkin")] public bool? MatchSkin { get; init; }
        [JsonPropertyName("color")] public string? Color { get; init; }
        [JsonPropertyName("visibility")] public string? Visibility { get; init; }
        [JsonPropertyName("underClothing")] public bool? UnderClothing { get; init; }
    }

    private sealed record VaginaDto
    {
        [JsonPropertyName("shape")] public string? Shape { get; init; }
        [JsonPropertyName("matchSkin")] public bool? MatchSkin { get; init; }
        [JsonPropertyName("color")] public string? Color { get; init; }
        [JsonPropertyName("visibility")] public string? Visibility { get; init; }
        [JsonPropertyName("underClothing")] public bool? UnderClothing { get; init; }
    }

    private sealed record BreastsDto
    {
        [JsonPropertyName("shape")] public string? Shape { get; init; }
        [JsonPropertyName("cup")] public int? Cup { get; init; }
        [JsonPropertyName("lactation")] public bool? Lactation { get; init; }
        [JsonPropertyName("matchSkin")] public bool? MatchSkin { get; init; }
        [JsonPropertyName("color")] public string? Color { get; init; }
        [JsonPropertyName("visibility")] public string? Visibility { get; init; }
        [JsonPropertyName("underClothing")] public bool? UnderClothing { get; init; }
    }
}
