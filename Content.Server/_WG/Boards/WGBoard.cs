using System.Globalization;
using System.Text.Json.Serialization;

namespace Content.Server._WG.Boards;

/// <summary>
/// A page for staff that the game describes and the panel draws: what there is to know, lists, and what can be done. The
/// panel knows none of them by name.
/// </summary>
public sealed record WGBoard([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("help")] string Help)
{
    [JsonPropertyName("facts")] public List<WGBoardFact> Facts { get; } = new();
    [JsonPropertyName("tables")] public List<WGBoardTable> Tables { get; } = new();
    [JsonPropertyName("actions")] public List<WGBoardAction> Actions { get; } = new();
}

public sealed record WGBoardFact([property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("value")] string Value);

public sealed record WGBoardTable([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("columns")] List<string> Columns)
{
    [JsonPropertyName("rows")] public List<WGBoardRow> Rows { get; } = new();
}

/// <param name="Actions">Which of the board's actions can be done with it now.</param>
public sealed record WGBoardRow([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("cells")] List<string> Cells, [property: JsonPropertyName("actions")] List<string> Actions);

/// <summary>Something staff can do, for the whole board or with one row of a list.</summary>
public sealed record WGBoardAction([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("help")] string Help)
{
    [JsonPropertyName("fields")] public List<WGBoardField> Fields { get; init; } = new();

    /// <summary>Whether it is done with a row, and not for the whole board.</summary>
    [JsonPropertyName("on_row")] public bool OnRow { get; init; }

    /// <summary>What is lost by it, which staff have to agree to.</summary>
    [JsonPropertyName("warning")] public string? Warning { get; init; }

    /// <summary>Whether it only shows something and changes nothing.</summary>
    [JsonPropertyName("looks")] public bool Looks { get; init; }
}

public enum WGBoardKind : byte
{
    Text,
    Whole,
    Number,
    Choice,
}

/// <summary>Something an action wants to know.</summary>
public sealed record WGBoardField([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("name")] string Name, [property: JsonIgnore] WGBoardKind Kind)
{
    [JsonPropertyName("kind")] public string KindName => Kind.ToString().ToLowerInvariant();

    /// <summary>What there is to choose from.</summary>
    [JsonPropertyName("choices")] public List<WGBoardChoice> Choices { get; init; } = new();

    /// <summary>Whether it can be left empty.</summary>
    [JsonPropertyName("optional")] public bool Optional { get; init; }
    [JsonPropertyName("min")] public double? Min { get; init; }
    [JsonPropertyName("max")] public double? Max { get; init; }
    [JsonPropertyName("default")] public string Default { get; init; } = "";
}

public sealed record WGBoardChoice([property: JsonPropertyName("value")] string Value, [property: JsonPropertyName("name")] string Name);

/// <summary>What staff want done, once it was checked against what the board offers.</summary>
public sealed record WGBoardWish(string Actor, string Action, string Row, IReadOnlyDictionary<string, string> Values)
{
    /// <summary>Empty if it was left out.</summary>
    public string Text(string field) => Values.GetValueOrDefault(field, "");

    /// <summary>0 if it was left out.</summary>
    public int Whole(string field) => int.TryParse(Text(field), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;

    public float Number(string field) => float.TryParse(Text(field), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0f;
}

/// <summary>What came of it, in words, and a picture where there is one to show.</summary>
public sealed record WGBoardAnswer([property: JsonPropertyName("ok")] bool Ok, [property: JsonPropertyName("says")] string Says)
{
    [JsonPropertyName("map")] public WGBoardMap? Map { get; init; }

    /// <summary>What the fields were filled in with where staff left it to the game, so that the next action can use it.</summary>
    [JsonPropertyName("values")] public Dictionary<string, string>? Values { get; init; }

    /// <summary>Whether anything was changed. A board sets it only where that is so although what was wanted wasn't done.</summary>
    [JsonPropertyName("changed")] public bool Changed { get; init; }
}

/// <summary>A picture in squares, such as a plan of a town.</summary>
/// <param name="Cells">A letter for each square, row by row from the top left.</param>
public sealed record WGBoardMap([property: JsonPropertyName("width")] int Width, [property: JsonPropertyName("cells")] string Cells, [property: JsonPropertyName("legend")] List<WGBoardColour> Legend);

public sealed record WGBoardColour([property: JsonPropertyName("letter")] string Letter, [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("colour")] string Colour);
