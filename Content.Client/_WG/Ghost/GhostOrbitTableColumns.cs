using System.Linq;

namespace Content.Client._WG.Ghost;

/// <summary>A column of the ghost menu's wide table.</summary>
public enum GhostOrbitColumn : byte
{
    Character,
    Username,
    Job,
    Faction,
    Company,
    Ship,
    Place,
    Distance,
    Health,
    Watching,
    Playtime,
    Balance,
    Actions,
}

/// <summary>Which columns the wide table has and in what order, as the player set it.</summary>
public static class GhostOrbitTableColumns
{
    /// <summary>The columns in their usual order, with the share of the width each gets.</summary>
    public static readonly (GhostOrbitColumn Column, float Share, bool Staff, bool Default)[] All =
    {
        (GhostOrbitColumn.Character, 150, false, true),
        (GhostOrbitColumn.Username, 120, true, true),
        (GhostOrbitColumn.Job, 120, false, true),
        (GhostOrbitColumn.Faction, 72, false, true),
        (GhostOrbitColumn.Company, 84, false, true),
        (GhostOrbitColumn.Ship, 150, false, true),
        (GhostOrbitColumn.Place, 90, false, true),
        (GhostOrbitColumn.Distance, 80, false, false),
        (GhostOrbitColumn.Health, 80, false, true),
        (GhostOrbitColumn.Watching, 80, false, false),
        (GhostOrbitColumn.Playtime, 84, true, true),
        (GhostOrbitColumn.Balance, 100, true, false),
        (GhostOrbitColumn.Actions, 92, true, false),
    };

    public static bool Staff(GhostOrbitColumn column) => All.First(known => known.Column == column).Staff;

    public static float Share(GhostOrbitColumn column) => All.First(known => known.Column == column).Share;

    /// <summary>What a column is called.</summary>
    public static string Name(GhostOrbitColumn column) => Loc.GetString($"wg-ghost-orbit-column-{column.ToString().ToLowerInvariant()}");

    /// <summary>Reads the setting. A name it doesn't know is skipped, and the characters are always there.</summary>
    public static List<GhostOrbitColumn> Parse(string setting)
    {
        var columns = new List<GhostOrbitColumn>();
        foreach (var name in setting.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var known in All)
            {
                if (known.Column.ToString().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase) && !columns.Contains(known.Column))
                    columns.Add(known.Column);
            }
        }

        if (columns.Count == 0)
            columns.AddRange(All.Where(known => known.Default).Select(known => known.Column));
        if (!columns.Contains(GhostOrbitColumn.Character))
            columns.Insert(0, GhostOrbitColumn.Character);

        return columns;
    }

    public static string Write(IEnumerable<GhostOrbitColumn> columns)
    {
        return string.Join(',', columns.Select(column => column.ToString().ToLowerInvariant()));
    }

    /// <summary>Shows a column, where it usually is, or takes it away.</summary>
    public static void Toggle(List<GhostOrbitColumn> columns, GhostOrbitColumn column)
    {
        if (column == GhostOrbitColumn.Character || columns.Remove(column))
            return;

        // Behind the last of those that usually come before it.
        var before = All.TakeWhile(known => known.Column != column).Select(known => known.Column).ToHashSet();
        columns.Insert(columns.FindLastIndex(before.Contains) + 1, column);
    }

    /// <summary>Moves a column before another, or to the end for null. Columns the player can't see keep their place.</summary>
    public static void Move(List<GhostOrbitColumn> columns, GhostOrbitColumn column, GhostOrbitColumn? before)
    {
        if (column == before || !columns.Remove(column))
            return;

        var at = before is { } next ? columns.IndexOf(next) : -1;
        columns.Insert(at < 0 ? columns.Count : at, column);
    }
}
