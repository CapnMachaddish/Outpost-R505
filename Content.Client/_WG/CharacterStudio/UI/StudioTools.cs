using System.Linq;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>The studio's rooms, one for each kind of work. The panel on the right holds the tools of the one that is open.</summary>
public enum StudioRoom : byte
{
    Paint,
    Build,
    Dress,
    Animate,
    Check,
}

/// <summary>The halves that some rooms are split in.</summary>
public enum StudioTab : byte
{
    None,
    Shape,
    Abilities,
    Items,
    Clothes,
}

/// <summary>What has to be picked for a tool to have something to work on.</summary>
public enum StudioFor : byte
{
    Any,
    Body,
    Part,
    Marking,
    Walk,
    Pose,
    Loop,
    Frame,
}

/// <summary>One tool of the studio, as Find a Tool lists it and as its row in the panel is named.</summary>
/// <param name="Id">Its Fluent id after wg-studio-tool-: the name, with what it was called before under -was and what it does under -about.</param>
/// <param name="Room">The room it is in, or null for one that is always in sight.</param>
/// <param name="Near">The tool to point at while this one has nothing to work on.</param>
public sealed record StudioTool(string Id, StudioRoom? Room = null, StudioTab Tab = StudioTab.None, StudioFor For = StudioFor.Any, string? Near = null)
{
    private string Key => $"wg-studio-tool-{Id}";

    public string Name => Loc.GetString(Key);

    /// <summary>What it says on the tool itself, where its place says the rest of the name.</summary>
    public string Label => Find("label") ?? Name;

    /// <summary>What it was called before the studio had rooms, or null if it is new.</summary>
    public string? Was => Find("was");

    public string About => Loc.GetString($"{Key}-about");

    private string? Find(string which)
    {
        return IoCManager.Resolve<ILocalizationManager>().TryGetString($"{Key}-{which}", out var text) ? text : null;
    }
}

/// <summary>Every tool of the studio, once. The panels name their rows from this list, and Find a Tool searches it.</summary>
public static class StudioTools
{
    /// <summary>Most tools that a search lists.</summary>
    public const int MaxFound = 8;

    public static readonly StudioTool[] All =
    {
        // Always in sight.
        new("wear"),
        new("save"),
        new("save-copy"),
        new("undo"),
        new("rules"),
        new("eye"),
        new("drag"),
        new("add-part", Near: "make-custom"),
        new("add-marking"),
        new("add-species", Near: "make-custom"),
        new("add-library"),
        new("duplicate"),
        new("mirror-copy"),
        new("merge"),
        new("remove"),
        new("views"),
        new("zoom"),
        new("pick"),
        new("show-body"),
        new("show-hair"),
        new("underwear"),
        new("show-clothes"),
        new("show-joints", Near: "make-custom"),
        new("show-only", For: StudioFor.Part),
        new("show-fade", StudioRoom.Dress, StudioTab.Items),
        new("show-grid"),
        new("library-saved"),
        new("library-open"),
        new("library-all"),
        new("library-delete"),
        new("library-browse"),
        new("import-body"),

        new("pencil", StudioRoom.Paint),
        new("eraser", StudioRoom.Paint),
        new("fill", StudioRoom.Paint),
        new("color-pick", StudioRoom.Paint),
        new("brush", StudioRoom.Paint),
        new("both-halves", StudioRoom.Paint),
        new("both-sides", StudioRoom.Paint),
        new("colors", StudioRoom.Paint),
        new("strength", StudioRoom.Paint),
        new("marking-name", StudioRoom.Paint, For: StudioFor.Marking, Near: "add-marking"),
        new("placement", StudioRoom.Paint, For: StudioFor.Marking, Near: "add-marking"),
        new("painting", StudioRoom.Paint, For: StudioFor.Marking, Near: "add-marking"),
        new("placement-views", StudioRoom.Paint, For: StudioFor.Marking, Near: "placement"),
        new("fade", StudioRoom.Paint, For: StudioFor.Part, Near: "add-marking"),
        new("shift", StudioRoom.Paint),
        new("flip", StudioRoom.Paint),
        new("copy-side", StudioRoom.Paint),
        new("middle-line", StudioRoom.Paint, Near: "both-halves"),
        new("clear", StudioRoom.Paint),
        new("large-canvas", StudioRoom.Paint, For: StudioFor.Marking, Near: "add-marking"),
        new("import", StudioRoom.Paint),
        new("export", StudioRoom.Paint),

        new("make-custom", StudioRoom.Build, StudioTab.Shape, StudioFor.Body),
        new("body-name", StudioRoom.Build, StudioTab.Shape, StudioFor.Body),
        new("canvas", StudioRoom.Build, StudioTab.Shape, StudioFor.Body),
        new("name", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("kind", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("side", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("attached", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("color-from", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("move-all", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("move-attached", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("depth", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("order", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("depth-same", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("visor", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("visor-edit", StudioRoom.Build, StudioTab.Shape, StudioFor.Part, "visor"),
        new("to-underwear", StudioRoom.Build, StudioTab.Shape, StudioFor.Part, "kind"),
        new("keep-part", StudioRoom.Build, StudioTab.Shape, StudioFor.Part),
        new("standing-spot", StudioRoom.Build, StudioTab.Shape, StudioFor.Body, "canvas"),
        new("species-body", StudioRoom.Build, StudioTab.Shape, StudioFor.Body),
        new("export-body", StudioRoom.Build, StudioTab.Shape, StudioFor.Body),

        new("holds", StudioRoom.Build, StudioTab.Abilities, StudioFor.Part),
        new("place-held", StudioRoom.Build, StudioTab.Abilities, StudioFor.Part, "holds"),
        new("moves", StudioRoom.Build, StudioTab.Abilities, StudioFor.Part),
        new("wing", StudioRoom.Build, StudioTab.Abilities, StudioFor.Part),
        new("gear", StudioRoom.Build, StudioTab.Abilities, StudioFor.Part),
        new("place-gear", StudioRoom.Build, StudioTab.Abilities, StudioFor.Part, "gear"),
        new("organs", StudioRoom.Build, StudioTab.Abilities),
        new("organ-search", StudioRoom.Build, StudioTab.Abilities),
        new("organ-move", StudioRoom.Build, StudioTab.Abilities),

        new("item", StudioRoom.Dress, StudioTab.Items),
        new("item-position", StudioRoom.Dress, StudioTab.Items),
        new("item-angle", StudioRoom.Dress, StudioTab.Items),
        new("item-flip", StudioRoom.Dress, StudioTab.Items),
        new("item-behind", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-all-views", StudioRoom.Dress, StudioTab.Items),
        new("item-mirror", StudioRoom.Dress, StudioTab.Items),
        new("item-reset", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-kind", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-size", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-hide", StudioRoom.Dress, StudioTab.Items, Near: "item-sight"),
        new("item-sight", StudioRoom.Dress, StudioTab.Items, StudioFor.Frame, "item-hide"),
        new("item-view", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-level", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-box", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-box-place", StudioRoom.Dress, StudioTab.Items, Near: "item-box"),
        new("item-hold", StudioRoom.Dress, StudioTab.Items, Near: "item-box"),
        new("item-stretch", StudioRoom.Dress, StudioTab.Items, Near: "item-box"),
        new("item-tail", StudioRoom.Dress, StudioTab.Items, Near: "item-box"),
        new("item-carrier", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-fit", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-draw", StudioRoom.Dress, StudioTab.Items, Near: "item"),
        new("item-own", StudioRoom.Dress, StudioTab.Items, Near: "item"),

        new("wears", StudioRoom.Dress, StudioTab.Clothes, StudioFor.Part),
        new("cloth", StudioRoom.Dress, StudioTab.Clothes, StudioFor.Part),
        new("dress-all", StudioRoom.Dress, StudioTab.Clothes, StudioFor.Body),
        new("test-outfits", StudioRoom.Dress, StudioTab.Clothes),
        new("per-garment", StudioRoom.Dress, StudioTab.Clothes, StudioFor.Part),
        new("cloth-side", StudioRoom.Dress, StudioTab.Clothes, StudioFor.Part, "wears"),
        new("cloth-turn", StudioRoom.Dress, StudioTab.Clothes, StudioFor.Part, "wears"),
        new("cloth-shadow", StudioRoom.Dress, StudioTab.Clothes, StudioFor.Part, "wears"),

        new("outfit", StudioRoom.Dress),
        new("helmet", StudioRoom.Dress),
        new("garments", StudioRoom.Dress),

        new("animation", StudioRoom.Animate),
        new("new-pose", StudioRoom.Animate),
        new("new-loop", StudioRoom.Animate, For: StudioFor.Part),
        new("make-frames", StudioRoom.Animate, Near: "frames"),
        new("frames", StudioRoom.Animate, For: StudioFor.Frame, Near: "make-frames"),
        new("play", StudioRoom.Animate, For: StudioFor.Frame, Near: "make-frames"),
        new("edit-frames", StudioRoom.Animate, For: StudioFor.Frame, Near: "make-frames"),
        new("frame-time", StudioRoom.Animate, For: StudioFor.Frame, Near: "make-frames"),
        new("last-frame", StudioRoom.Animate, For: StudioFor.Frame, Near: "make-frames"),
        new("stride", StudioRoom.Animate, For: StudioFor.Walk, Near: "make-frames"),
        new("try", StudioRoom.Animate),
        new("try-path", StudioRoom.Animate, Near: "try"),
        new("try-speed", StudioRoom.Animate, Near: "try"),
        new("try-rate", StudioRoom.Animate, Near: "try"),
        new("try-floor", StudioRoom.Animate, Near: "try"),
        new("try-stance", StudioRoom.Animate, Near: "try"),
        new("try-marks", StudioRoom.Animate, Near: "try"),
        new("pose-name", StudioRoom.Animate, For: StudioFor.Pose, Near: "new-pose"),
        new("pose-from", StudioRoom.Animate, For: StudioFor.Pose, Near: "new-pose"),
        new("pose-end", StudioRoom.Animate, For: StudioFor.Pose, Near: "new-pose"),
        new("pose-stays", StudioRoom.Animate, For: StudioFor.Pose, Near: "new-pose"),
        new("pose-walk", StudioRoom.Animate, For: StudioFor.Pose, Near: "pose-stays"),
        new("loop-name", StudioRoom.Animate, For: StudioFor.Loop, Near: "new-loop"),
        new("loop-when", StudioRoom.Animate, For: StudioFor.Loop, Near: "new-loop"),
        new("loop-wait", StudioRoom.Animate, For: StudioFor.Loop, Near: "new-loop"),
        new("loop-follow", StudioRoom.Animate, For: StudioFor.Loop, Near: "new-loop"),
        new("animation-delete", StudioRoom.Animate, For: StudioFor.Pose, Near: "new-pose"),
        new("reset-part", StudioRoom.Animate, For: StudioFor.Frame, Near: "make-frames"),
        new("turn-items", StudioRoom.Animate, For: StudioFor.Frame, Near: "make-frames"),
        new("frame-items", StudioRoom.Animate, For: StudioFor.Frame, Near: "make-frames"),
        new("marking-frames", StudioRoom.Animate, For: StudioFor.Marking, Near: "add-marking"),
        new("marking-order", StudioRoom.Animate, For: StudioFor.Marking, Near: "add-marking"),

        new("must-fix", StudioRoom.Check),
        new("worth-look", StudioRoom.Check),
        new("on-purpose", StudioRoom.Check, Near: "worth-look"),
        new("stats", StudioRoom.Check),
        new("used", StudioRoom.Check),
    };

    private static readonly Dictionary<string, StudioTool> ById = All.ToDictionary(tool => tool.Id);

    public static StudioTool Get(string id)
    {
        return ById[id];
    }

    /// <summary>What a room is called, or where a tool without one is.</summary>
    public static string RoomName(StudioRoom? room)
    {
        return Loc.GetString($"wg-studio-room-{room?.ToString().ToLowerInvariant() ?? "always"}");
    }

    public static string TabName(StudioTab tab)
    {
        return Loc.GetString($"wg-studio-tab-{tab.ToString().ToLowerInvariant()}");
    }

    /// <summary>The tools that have every word in their name, their old one or what they do, those named so first.</summary>
    public static List<StudioTool> Find(string text, Func<StudioTool, bool> offered)
    {
        text = text.Trim();
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return new List<StudioTool>();

        return All.Where(offered)
            .Select(tool => (Tool: tool, Rank: RankOf(tool, text, words)))
            .Where(found => found.Rank >= 0)
            .OrderBy(found => found.Rank)
            .Take(MaxFound)
            .Select(found => found.Tool)
            .ToList();
    }

    private static int RankOf(StudioTool tool, string text, string[] words)
    {
        var name = tool.Name;
        var was = tool.Was ?? string.Empty;
        var all = $"{name} {was} {tool.About} {RoomName(tool.Room)}";
        if (!words.All(word => all.Contains(word, StringComparison.CurrentCultureIgnoreCase)))
            return -1;

        return name.Equals(text, StringComparison.CurrentCultureIgnoreCase) ? 0
            : was.Equals(text, StringComparison.CurrentCultureIgnoreCase) ? 1
            : name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase) ? 2
            : name.Contains(text, StringComparison.CurrentCultureIgnoreCase) ? 3
            : was.Contains(text, StringComparison.CurrentCultureIgnoreCase) ? 4
            : 5;
    }
}