namespace Content.Shared._WG.Reconnect;

/// <summary>Names of the extra values the server puts in a refusal, next to its text.</summary>
public static class ReconnectKeys
{
    /// <summary>Which check refused the player: the name of the server's <c>ConnectionDenyReason</c>.</summary>
    public const string Refusal = "wg_refusal";
}
