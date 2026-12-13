#nullable enable
using System.IO;
using NUnit.Framework.Interfaces;

[assembly: Content.IntegrationTests.Tests._WG.Ci.WGTestMemoryLog]

namespace Content.IntegrationTests.Tests._WG.Ci;

/// <summary>
/// Appends the test host's memory after every test to the file <c>WG_TEST_MEMORY_LOG</c> names, so a CI shard that
/// outgrows its runner shows which tests grew it. Does nothing when the variable is unset.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class WGTestMemoryLogAttribute : Attribute, ITestAction
{
    private static readonly string? LogPath = Environment.GetEnvironmentVariable("WG_TEST_MEMORY_LOG");
    private static readonly object Lock = new();
    private static bool _headerWritten;
    private static bool _failed;

    public ActionTargets Targets => ActionTargets.Test;

    public void BeforeTest(ITest test)
    {
    }

    public void AfterTest(ITest test)
    {
        if (string.IsNullOrEmpty(LogPath))
            return;

        var line = $"{DateTime.UtcNow:HH:mm:ss}\t{Environment.WorkingSet >> 20}\t{GC.GetTotalMemory(false) >> 20}\t"
                   + $"{GC.GetGCMemoryInfo().TotalCommittedBytes >> 20}\t{test.FullName}\n";
        lock (Lock)
        {
            if (_failed)
                return;

            // An exception here would be recorded against the test, so a failed write only stops the log.
            try
            {
                if (!_headerWritten)
                {
                    File.AppendAllText(LogPath, "time\trss_mb\tgc_live_mb\tgc_committed_mb\ttest\n");
                    _headerWritten = true;
                }

                File.AppendAllText(LogPath, line);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _failed = true;
                TestContext.Progress.WriteLine($"Memory log stopped, can't write {LogPath}: {e.Message}");
            }
        }
    }
}
