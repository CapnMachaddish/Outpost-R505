#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Content.Client.Harness.Protocol;

/// <summary>Reads the words of one command line.</summary>
public sealed class CommandLine
{
    private string _rest;

    /// <summary>What has not been read yet.</summary>
    public string Rest => _rest;

    public CommandLine(string text)
    {
        _rest = text.Trim();
    }

    /// <summary>Whether a name can be a folder of its own under the harness folder.</summary>
    public static bool IsValidName(string name)
    {
        return name.Length is > 0 and <= 32 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    }

    /// <summary>Takes the next word. Quotes keep spaces in a word and stay in it.</summary>
    public string? Next()
    {
        if (_rest.Length == 0)
            return null;

        var quoted = false;
        var end = 0;
        for (; end < _rest.Length; end++)
        {
            if (_rest[end] == '"')
                quoted = !quoted;
            else if (char.IsWhiteSpace(_rest[end]) && !quoted)
                break;
        }

        var word = _rest[..end];
        _rest = _rest[end..].TrimStart();
        return word;
    }

    /// <summary>Takes the next word, or throws with what was expected.</summary>
    public string Need(string what)
    {
        return Next() ?? throw new HarnessException($"missing {what}");
    }

    /// <summary>Takes a selector with more words after it. Quotes around the whole of it hold its spaces together.</summary>
    public string NeedSelector()
    {
        var word = Need("a selector (put quotes around one with spaces)");
        return word.IndexOf('"', 1) == word.Length - 1 ? Unquote(word) : word;
    }

    /// <summary>Takes the rest of the line, or throws with what was expected.</summary>
    public string NeedRest(string what)
    {
        var rest = _rest;
        _rest = "";
        return rest.Length > 0 ? rest : throw new HarnessException($"missing {what}");
    }

    /// <summary>Takes the next word as a number, or gives the default when there is none.</summary>
    public float Number(string what, float? fallback = null)
    {
        if (_rest.Length == 0 && fallback is { } value)
            return value;

        return ParseNumber(Need(what), what);
    }

    /// <summary>Takes "--name value" out of the line, wherever it is outside quotes.</summary>
    public string? Option(string name)
    {
        return TakeOption(name, true);
    }

    /// <summary>Takes "--name" out of the line, wherever it is outside quotes.</summary>
    public bool Flag(string name)
    {
        return TakeOption(name, false) != null;
    }

    private string? TakeOption(string name, bool hasValue)
    {
        var line = new CommandLine(_rest);
        var kept = new StringBuilder();
        while (line._rest.Length > 0)
        {
            var before = line._rest;
            var word = line.Next()!;
            if (word == $"--{name}")
            {
                var value = hasValue ? line.Need($"a value for --{name}") : "";
                _rest = (kept.ToString() + line._rest).Trim();
                return value;
            }

            kept.Append(before, 0, before.Length - line._rest.Length);
        }

        return null;
    }

    /// <summary>Reads a number with a point for decimals, whatever the computer's language.</summary>
    public static float ParseNumber(string text, string what)
    {
        if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && float.IsFinite(value))
            return value;

        throw new HarnessException($"{what}: '{text}' is not a number");
    }

    /// <summary>Reads "x,y".</summary>
    public static bool TryParsePair(string text, out float x, out float y)
    {
        x = y = 0;
        var parts = text.Split(',');
        return parts.Length == 2
               && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
               && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y);
    }

    /// <summary>Drops the quotes around a word.</summary>
    public static string Unquote(string text)
    {
        return text.Length >= 2 && text[0] == '"' && text[^1] == '"' ? text[1..^1] : text;
    }
}

/// <summary>A command that could not be done, with the reason the agent reads.</summary>
public sealed class HarnessException : Exception
{
    public HarnessException(string message) : base(message)
    {
    }
}
