using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Content.Shared._WG.Dials;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Dials;

/// <summary>A change that is in force: what staff set a dial to, who and when.</summary>
public sealed record WGDialSetting(string Value, string By, DateTime At);

/// <summary>
/// One setting that says what it is: its name and help, what it may be, and from when on a change counts. Values travel as
/// text, the same everywhere: in the database, in the history and to the panel.
/// </summary>
public abstract class WGDial(string id, string key, Type type, WGDialAttribute about)
{
    /// <summary>The longest text a dial can hold.</summary>
    public const int MaxLength = 500;

    public readonly string Id = id;
    public readonly WGDialAttribute About = about;
    public readonly Type Type = type;

    /// <summary>What its Fluent strings go by.</summary>
    public readonly string Key = key;

    /// <summary>What it was when it was found, which staff have not changed yet.</summary>
    protected object Standard { get; init; } = "";

    /// <summary>What it is when staff have changed nothing.</summary>
    public string Default => Text(Standard);

    /// <summary>What staff set it to, or null. An older setting that this build no longer allows is kept here and not in force.</summary>
    public WGDialSetting? Setting { get; internal set; }

    /// <summary>The entry of a list it belongs to, by id and by name. Null for a setting that stands by itself.</summary>
    public virtual (string Id, string Name)? Row => null;

    public string Name => Loc.GetString($"wg-dial-{Key}");
    public string Help => Loc.GetString($"wg-dial-{Key}-help");
    public string Group => Loc.GetString($"wg-dial-group-{About.Group}");
    public string Effect => Loc.GetString($"wg-dial-effect-{About.Effect}");

    /// <summary>The words it may be, or null if it isn't a choice. Only a text can be given a list of them.</summary>
    public IReadOnlyList<string>? Choices => Type.IsEnum ? Enum.GetNames(Type) : Type == typeof(string) ? About.Choices : null;

    /// <summary>What kind of value it holds, for whoever draws it: bool, int, float, text or choice.</summary>
    public string Kind => Choices != null ? "choice"
        : Type == typeof(bool) ? "bool"
        : Type == typeof(int) ? "int"
        : Type == typeof(float) ? "float"
        : "text";

    /// <summary>What it is now, whoever set it.</summary>
    public string Value => Text(Read());

    protected abstract object Read();
    protected abstract void Write(object value);

    /// <summary>Whether a dial can hold this type.</summary>
    public static bool Holds(Type type)
    {
        return type == typeof(bool) || type == typeof(int) || type == typeof(float) || type == typeof(string) || type.IsEnum;
    }

    /// <summary>Turns the dial. The text has to be one <see cref="TryParse"/> takes.</summary>
    internal void Turn(string text)
    {
        if (!TryParse(text, out var value, out var refusal))
            throw new ArgumentException($"{Id} can't be \"{text}\": {refusal}");

        Write(value);
    }

    /// <summary>Goes back to the default. That is what the server came with, so it is not held to what staff may ask for.</summary>
    internal void Reset() => Write(Standard);

    /// <summary>Reads a value out of a text, or says why the dial can't be that.</summary>
    public bool TryParse(string text, [NotNullWhen(true)] out object? value, [NotNullWhen(false)] out string? refusal)
    {
        value = null;
        refusal = null;
        if (text.Length > MaxLength)
        {
            refusal = Loc.GetString("wg-dial-refused-length", ("most", MaxLength));
            return false;
        }

        if (Choices is { } choices)
        {
            var choice = choices.FirstOrDefault(c => c.Equals(text, StringComparison.OrdinalIgnoreCase));
            if (choice != null)
                value = Type.IsEnum ? Enum.Parse(Type, choice) : choice;
            else
                refusal = Loc.GetString("wg-dial-refused-choice", ("choices", string.Join(", ", choices)));
            return value != null;
        }

        if (Type == typeof(string))
            value = text;
        else if (Type == typeof(bool) && bool.TryParse(text, out var yes))
            value = yes;
        else if (Type == typeof(int) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
            value = whole;
        else if (Type == typeof(float) && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number))
            value = number;

        if (value == null)
        {
            refusal = Loc.GetString("wg-dial-refused-kind", ("kind", Kind));
            return false;
        }

        if (value is int or float && Convert.ToDouble(value, CultureInfo.InvariantCulture) is var at && (at < About.Min || at > About.Max))
        {
            refusal = Loc.GetString("wg-dial-refused-range", ("least", Bound(About.Min)), ("most", Bound(About.Max)));
            return false;
        }

        return true;
    }

    public static string Text(object value)
    {
        return value switch
        {
            bool yes => yes ? "true" : "false",
            IFormattable number and not Enum => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
    }

    private static string Bound(double bound)
    {
        return double.IsInfinity(bound) ? Loc.GetString("wg-dial-no-bound") : bound.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>A dial that is a CVar. Without a change it is what the server's configuration says.</summary>
public sealed class WGCVarDial : WGDial
{
    private readonly IConfigurationManager _cfg;

    public WGCVarDial(IConfigurationManager cfg, CVarDef def, WGDialAttribute about)
        : base(def.Name, def.Name.Replace('.', '-').Replace('_', '-'), cfg.GetCVarType(def.Name), about)
    {
        _cfg = cfg;
        Standard = Read();
    }

    protected override object Read() => _cfg.GetCVar(Id);
    protected override void Write(object value) => _cfg.SetCVar(Id, value);
}

/// <summary>A dial that is a field of one prototype. Without a change it is what the prototype's file says.</summary>
public sealed class WGPrototypeDial : WGDial
{
    private readonly ILocalizationManager _loc;
    private readonly IPrototype _prototype;
    private readonly MemberInfo _member;

    public WGPrototypeDial(ILocalizationManager loc, string kind, IPrototype prototype, MemberInfo member, Type type, WGDialAttribute about)
        : base($"{kind}/{prototype.ID}/{Camel(member.Name)}", $"{kind}-{Camel(member.Name)}", type, about)
    {
        _loc = loc;
        _prototype = prototype;
        _member = member;
        Standard = Read();
    }

    /// <summary>Whether it turns this very prototype, and not the one that stood in its place before a reload.</summary>
    public bool IsOf(IPrototype prototype) => ReferenceEquals(_prototype, prototype);

    public override (string Id, string Name)? Row => (_prototype.ID, RowName());

    /// <summary>The prototype's own name if it has one, else its id.</summary>
    private string RowName()
    {
        var type = _prototype.GetType();
        var name = type.GetField("Name")?.GetValue(_prototype) ?? type.GetProperty("Name")?.GetValue(_prototype);
        return name switch
        {
            LocId loc => _loc.GetString(loc),
            string text when text != "" => _loc.TryGetString(text, out var found) ? found : text,
            _ => _prototype.ID,
        };
    }

    protected override object Read()
    {
        return (_member is FieldInfo field ? field.GetValue(_prototype) : ((PropertyInfo) _member).GetValue(_prototype)) ?? "";
    }

    protected override void Write(object value)
    {
        if (_member is FieldInfo field)
            field.SetValue(_prototype, value);
        else
            ((PropertyInfo) _member).SetValue(_prototype, value);
    }

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
