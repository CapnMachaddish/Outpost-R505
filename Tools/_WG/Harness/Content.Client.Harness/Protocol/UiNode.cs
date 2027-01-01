#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Content.Client.Harness.Protocol;

/// <summary>One control as an agent sees it: a copy of what is on screen, free of the engine.</summary>
public sealed class UiNode
{
    /// <summary>A short number that stays with the control for as long as it lives.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = "";

    /// <summary>The child numbers from the first root down to this control, such as 0.2.1.</summary>
    [JsonPropertyName("path")]
    public string Path { get; init; } = "";

    [JsonPropertyName("type")]
    public string Type { get; init; } = "";

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("text")]
    public string? Text { get; init; }

    /// <summary>x, y, width and height in window pixels.</summary>
    [JsonPropertyName("rect")]
    public int[] Rect { get; init; } = [0, 0, 0, 0];

    /// <summary>Anything else worth knowing: disabled, pressed, selected, scrolled out of view.</summary>
    [JsonPropertyName("is")]
    public string? Flags { get; set; }

    /// <summary>The names of the classes the control inherits from, its own first.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Types { get; init; } = [];

    /// <summary>Whether the control says or does something, rather than only holding others.</summary>
    [JsonIgnore]
    public bool Listed { get; init; }

    /// <summary>Whether the control is a part of a button that already carries its text.</summary>
    [JsonIgnore]
    public bool Folded { get; init; }

    [JsonIgnore]
    public bool Disabled { get; init; }

    /// <summary>Whether it is scrolled away, so nobody looking at the screen sees it.</summary>
    [JsonIgnore]
    public bool OutOfView { get; init; }

    [JsonIgnore]
    public List<UiNode> Children { get; } = [];

    /// <summary>The control itself.</summary>
    [JsonIgnore]
    public object? Source { get; init; }

    /// <summary>This control and everything in it, top down.</summary>
    public IEnumerable<UiNode> All()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var node in child.All())
            {
                yield return node;
            }
        }
    }

    /// <summary>The control in one short line, for a message.</summary>
    public string Describe()
    {
        var text = Text is { Length: > 60 } ? string.Concat(Text.AsSpan(0, 60), "...") : Text;
        return Type + (Name == null ? "" : $" #{Name}") + (text == null ? "" : $" \"{text}\"") + $" @{Id}";
    }
}
