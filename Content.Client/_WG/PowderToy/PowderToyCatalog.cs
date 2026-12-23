using Content.Client._WG.PowderToy.Engine;

namespace Content.Client._WG.PowderToy;

/// <summary>Something a tile offers to paint with.</summary>
public sealed class PowderToyItem
{
    public required PowderMenu Section { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required Color Colour { get; init; }
    public required PowderToyBrush Brush { get; init; }
}

/// <summary>Every element, wall, tool and Game of Life rule, with its name and colour.</summary>
public sealed class PowderToyCatalog
{
    // Wall numbers with no button: 17 erases everything and isn't a wall.
    private static readonly string[] WallKeys =
    {
        "erase", "conductive", "electric", "detector", "stream", "fan", "liquid", "absorb", "solid", "air", "powder",
        "conductor", "hole", "gas", "gravity", "energy", "airtight", "", "stasis",
    };

    private readonly PowderElement[] _elements = PowderElements.Create();
    private readonly PowderToyItem?[] _walls = new PowderToyItem?[WallKeys.Length];

    public readonly List<PowderToyItem> Items = new();

    /// <summary>What right click does until it is given something else.</summary>
    public readonly PowderToyItem Eraser = new()
    {
        Section = PowderMenu.Tool,
        Name = Loc.GetString("wg-powder-toy-wall-erase"),
        Description = Loc.GetString("wg-powder-toy-erase-desc"),
        Colour = Color.Black,
        Brush = PowderToyBrush.Eraser,
    };

    public PowderToyCatalog()
    {
        for (var i = 0; i < WallKeys.Length; i++)
        {
            if (WallKeys[i].Length == 0)
                continue;

            var look = PowderTables.WallLooks[i].Colour;
            _walls[i] = Add(PowderMenu.Wall, $"wg-powder-toy-wall-{WallKeys[i]}", i == PowderWall.None ? 0 : look,
                new PowderToyBrush(PowderToyBrushKind.Wall, i));
        }

        for (var i = 0; i < _elements.Length; i++)
        {
            var element = _elements[i];
            if (!element.Enabled || !element.MenuVisible)
                continue;

            Items.Add(new PowderToyItem
            {
                Section = element.MenuSection,
                Name = element.Name,
                Description = Loc.GetString($"wg-powder-toy-element-{element.Key}"),
                Colour = ToColour(element.Colour),
                Brush = new PowderToyBrush(PowderToyBrushKind.Element, i),
            });
        }

        for (var i = 0; i < PowderTables.GolRules.Length; i++)
        {
            Items.Add(new PowderToyItem
            {
                Section = PowderMenu.Life,
                Name = PowderTables.GolRules[i].Name,
                Description = Loc.GetString("wg-powder-toy-life-desc"),
                Colour = ToColour(PowderTables.GolRules[i].Colour),
                Brush = new PowderToyBrush(PowderToyBrushKind.Element, Pt.LIFE, i),
            });
        }

        foreach (var tool in Enum.GetValues<PowderTool>())
        {
            Add(PowderMenu.Tool, $"wg-powder-toy-tool-{tool.ToString().ToLowerInvariant()}", 0,
                new PowderToyBrush(PowderToyBrushKind.Tool, (int) tool));
        }
    }

    /// <summary>The item that paints with this brush.</summary>
    public PowderToyItem Find(PowderToyBrush brush)
    {
        foreach (var item in Items)
        {
            if (item.Brush == brush)
                return item;
        }

        return Eraser;
    }

    /// <summary>Items whose name or description has the text, those whose name starts with it first.</summary>
    public List<PowderToyItem> Search(string text)
    {
        var ranked = new List<PowderToyItem>[] { new(), new(), new() };
        foreach (var item in Items)
        {
            if (item.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                ranked[0].Add(item);
            else if (item.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
                ranked[1].Add(item);
            else if (item.Description.Contains(text, StringComparison.OrdinalIgnoreCase))
                ranked[2].Add(item);
        }

        var found = ranked[0];
        found.AddRange(ranked[1]);
        found.AddRange(ranked[2]);
        return found;
    }

    /// <summary>The name and colour of whatever a reading found, or null for empty space.</summary>
    public (string Name, Color Colour)? Describe(PowderToyReading reading)
    {
        if (reading.Type == Pt.LIFE && reading.Ctype >= 0 && reading.Ctype < PowderTables.GolRules.Length)
        {
            var rule = PowderTables.GolRules[reading.Ctype];
            return (rule.Name, ToColour(rule.Colour));
        }

        if (reading.Type > 0 && reading.Type < _elements.Length)
            return (_elements[reading.Type].Name, ToColour(_elements[reading.Type].Colour));

        if (reading.Wall > 0 && reading.Wall < _walls.Length && _walls[reading.Wall] is { } wall)
            return (wall.Name, wall.Colour);

        return null;
    }

    private PowderToyItem Add(PowderMenu section, string key, uint colour, PowderToyBrush brush)
    {
        var item = new PowderToyItem
        {
            Section = section,
            Name = Loc.GetString(key),
            Description = Loc.GetString($"{key}-desc"),
            Colour = ToColour(colour),
            Brush = brush,
        };
        Items.Add(item);
        return item;
    }

    private static Color ToColour(uint colour)
    {
        return new Color((byte) (colour >> 16), (byte) (colour >> 8), (byte) colour);
    }
}
