using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Content.Server.Symphony;

/// <summary>
/// Remembers the answer to each request by its id until the server restarts, so a request sent twice runs once. An id
/// that comes back with other contents is refused: the first answer would pass for an answer to those.
/// </summary>
public sealed class SymphonyRequestLog<T>
{
    private readonly Dictionary<string, (string Contents, Task<T> Answer)> _answers = new();

    /// <summary>Runs a request, or gives the answer it got before.</summary>
    /// <param name="changed">The answer to a known id with other contents.</param>
    public Task<T> Once(string id, string contents, Func<Task<T>> run, Func<T> changed)
    {
        if (_answers.TryGetValue(id, out var earlier))
            return earlier.Contents == contents ? earlier.Answer : Task.FromResult(changed());
        var answer = run();
        _answers[id] = (contents, answer);
        return answer;
    }
}