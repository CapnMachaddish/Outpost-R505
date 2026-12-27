namespace Content.Shared._WG.AdultContent;

/// <summary>
/// The Fluent function <c>WGADULT("real text", "plain text")</c>, for names that aren't an entity's, such as a reagent's.
/// A third argument is a consent toggle the real text needs besides Adult content.
/// The server and a client with Adult content off read the plain message. Only WGAdultContentSystem on the client of a
/// player who may see adult content switches it over.
/// </summary>
public static class WGAdultText
{
    public const string Function = "WGADULT";

    /// <summary>The message the function's arguments name: the first one shown, the second one plain.</summary>
    public static ILocValue Pick(ILocalizationManager loc, LocArgs args, Func<string?, bool> mayShow)
    {
        var shown = mayShow(args.Args.Count > 2 ? ((LocValueString) args.Args[2]).Value : null);
        return new LocValueString(loc.GetString(((LocValueString) args.Args[shown ? 0 : 1]).Value));
    }
}
