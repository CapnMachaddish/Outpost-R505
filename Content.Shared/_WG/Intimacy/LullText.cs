namespace Content.Shared._WG.Intimacy;

/// <summary>How Lull's words look in chat: slow and heavy, from dusky violet to rose.</summary>
public static class LullText
{
    public static readonly Color Dusk = Color.FromHex("#9a72c9");
    public static readonly Color Rose = Color.FromHex("#e39ab4");

    /// <summary>The colour of a letter some way through a line, from 0 to 1.</summary>
    public static Color At(float along) => Color.InterpolateBetween(Dusk, Rose, Math.Clamp(along, 0f, 1f));

    /// <summary>Plain text as styled markup. Players who turned chat styling off get it in one colour.</summary>
    public static string Markup(string text) => TranceText.Markup(text, Dusk, At);
}
