#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Content.Client.Harness.Protocol;

/// <summary>
/// Picks controls out of a UI tree. A selector is one or more steps with ">" between them, each step inside a match of
/// the step before. A step joins any of #Name, :Type, =exact text, ~part of a text and @id (or @path), and may end in
/// [index]. Plain words are an exact text if some control has it, and a part of a text otherwise.
/// </summary>
public sealed class UiSelector
{
    private const string Marks = "#:=~@";
    private readonly List<Step> _steps = [];
    private readonly string _source;

    private UiSelector(string source)
    {
        _source = source;
    }

    public override string ToString() => _source;

    /// <summary>Reads a selector, or throws with what is wrong with it.</summary>
    public static UiSelector Parse(string source)
    {
        var selector = new UiSelector(source.Trim());
        var text = selector._source;
        var at = 0;
        while (true)
        {
            selector._steps.Add(ParseStep(text, ref at));
            if (at >= text.Length)
                return selector;

            at++; // The ">" the step stopped at.
        }
    }

    private static Step ParseStep(string text, ref int at)
    {
        var step = new Step();
        var any = false;
        while (true)
        {
            while (at < text.Length && char.IsWhiteSpace(text[at]))
            {
                at++;
            }

            if (at >= text.Length || text[at] == '>')
            {
                if (!any)
                    throw new HarnessException($"empty selector in '{text}'");

                return step;
            }

            any = true;
            var mark = text[at];
            if (mark == '[')
            {
                var close = text.IndexOf(']', at);
                if (close < 0 || !int.TryParse(text.AsSpan(at + 1, close - at - 1), out var index) || index < 0)
                    throw new HarnessException($"'{text}' has a bad [index]");

                step.Index = index;
                at = close + 1;
                continue;
            }

            var isMark = Marks.Contains(mark);
            if (isMark)
                at++;

            var value = ParseValue(text, ref at, isMark && mark is '#' or ':' or '@');
            if (value.Length == 0)
                throw new HarnessException($"'{text}' has a {mark} with nothing after it");

            switch (isMark ? mark : ' ')
            {
                case '#':
                    step.Name = value;
                    break;
                case ':':
                    step.Type = value;
                    break;
                case '@':
                    step.Path = value;
                    break;
                case '=':
                    step.Exact = value;
                    break;
                case '~':
                    step.Part = value;
                    break;
                default:
                    step.Words = value;
                    break;
            }
        }
    }

    // A name, type or path ends at the next mark; a text runs on to the next step or index.
    private static string ParseValue(string text, ref int at, bool isWord)
    {
        if (at < text.Length && text[at] == '"')
        {
            var close = text.IndexOf('"', at + 1);
            if (close < 0)
                throw new HarnessException($"'{text}' has a quote that never closes");

            var quoted = text[(at + 1)..close];
            at = close + 1;
            return quoted;
        }

        var start = at;
        while (at < text.Length && text[at] is not ('>' or '[')
               && !(isWord && (Marks.Contains(text[at]) || char.IsWhiteSpace(text[at]))))
        {
            at++;
        }

        return text[start..at].Trim();
    }

    /// <summary>Every control the selector fits, in tree order.</summary>
    public List<UiNode> Find(IEnumerable<UiNode> roots)
    {
        var from = roots.ToList();
        for (var i = 0; i < _steps.Count; i++)
        {
            var step = _steps[i];
            // Later steps look inside the matches, not at them.
            var pool = (i == 0 ? from.SelectMany(n => n.All()) : from.SelectMany(n => n.All().Skip(1))).Distinct().ToList();
            var found = pool.Where(n => step.Fits(n)).ToList();
            if (step.Words is { } words)
            {
                var exact = found.Where(n => Same(n.Text, words)).ToList();
                found = exact.Count > 0 ? exact : found.Where(n => Has(n.Text, words)).ToList();
            }

            if (step.Index is { } index)
                found = index < found.Count ? [found[index]] : [];

            from = found;
        }

        return from;
    }

    /// <summary>The only control the selector fits, or an error that lists what it could have meant.</summary>
    public UiNode One(IEnumerable<UiNode> roots)
    {
        var found = Find(roots);
        switch (found.Count)
        {
            case 0:
                throw new HarnessException($"no visible control matches {_source}");
            case 1:
                return found[0];
            default:
                var list = string.Join("; ", found.Take(10).Select((n, i) => $"[{i}] {n.Describe()}"));
                throw new HarnessException($"{found.Count} controls match {_source}, add an [index]: {list}");
        }
    }

    private static bool Same(string? text, string value)
    {
        return text != null && string.Equals(text.Trim(), value, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Has(string? text, string value)
    {
        return text != null && text.Contains(value, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class Step
    {
        public string? Name;
        public string? Type;
        public string? Path;
        public string? Exact;
        public string? Part;
        public string? Words;
        public int? Index;

        public bool Fits(UiNode node)
        {
            // A label inside a button is the button to someone looking at the screen.
            if ((Exact ?? Part ?? Words) != null && node.Folded)
                return false;

            return (Name == null || node.Name == Name)
                   && (Type == null || node.Types.Contains(Type) || node.Type == Type)
                   && (Path == null || node.Id == Path || node.Path == Path)
                   && (Exact == null || Same(node.Text, Exact))
                   && (Part == null || Has(node.Text, Part));
        }
    }
}
