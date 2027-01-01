#nullable enable
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Content.Client.Harness.Protocol;

/// <summary>The one answer to a command.</summary>
public sealed record HarnessResult(
    [property: JsonPropertyName("seq")] int Seq,
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("data")] object? Data,
    [property: JsonPropertyName("error")] string? Error)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static HarnessResult Done(int seq, object? data) => new(seq, true, data, null);

    public static HarnessResult Failed(int seq, string error) => new(seq, false, null, error);

    /// <summary>The result as one line of JSON.</summary>
    public string ToLine() => JsonSerializer.Serialize(this, Options);
}
