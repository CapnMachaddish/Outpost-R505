namespace Content.Shared._WG.Dials;

/// <summary>
/// Makes a setting a dial: staff can find it by name, read what it does and change it from the panel while the server
/// runs. Goes on a CVar's definition, or on a data field of a server-only prototype, which gives one dial for each
/// prototype of that kind.
/// </summary>
/// <remarks>
/// Its name and help are Fluent strings, "wg-dial-(key)" and "wg-dial-(key)-help". The key is the CVar's name with dashes
/// for dots and underscores, or the prototype's kind and the field, as in "wgHubForm-weight".
/// </remarks>
/// <param name="group">What it is listed under. Its name is the Fluent string "wg-dial-group-(group)".</param>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class WGDialAttribute(string group) : Attribute
{
    /// <summary>A change counts at once.</summary>
    public const string Now = "now";

    /// <summary>A change counts from the next round restart.</summary>
    public const string Restart = "restart";

    public readonly string Group = group;

    /// <summary>The least and the most it may be, for a number.</summary>
    public double Min { get; set; } = double.NegativeInfinity;

    public double Max { get; set; } = double.PositiveInfinity;

    /// <summary>The only texts it may be, for a text. An enum lists its own.</summary>
    public string[]? Choices { get; set; }

    /// <summary>
    /// From when on a change counts: <see cref="Now"/>, <see cref="Restart"/> or a word of the feature's own. Its name is
    /// the Fluent string "wg-dial-effect-(effect)".
    /// </summary>
    public string Effect { get; set; } = Now;
}
