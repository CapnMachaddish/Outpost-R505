#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Shared._WG.BalanceClasses;
using Robust.Shared;
using Robust.Shared.Log;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.BalanceClasses;

/// <summary>
/// Not a check: measures how fast every weapon brings its targets down and writes the results. Run by hand, see the
/// README of <c>BalanceClasses</c>.
/// </summary>
[TestFixture, Explicit, NonParallelizable]
public sealed class WGBalanceArenaTest
{
    /// <summary>
    /// Set to <c>write</c> to write the results, or to <c>list</c> to print what would be measured and which components
    /// nobody has looked at. Anything else measures and prints.
    /// </summary>
    private const string ModeVariable = "WG_BALANCE";

    /// <summary>Item IDs, comma-separated, to measure only those, changed or not.</summary>
    private const string ItemsVariable = "WG_BALANCE_ITEMS";

    /// <summary>Set to <c>1</c> to measure everything again.</summary>
    private const string AllVariable = "WG_BALANCE_ALL";

    private const string Folder = "Resources/Prototypes/_WG/BalanceClasses";
    private const int Lanes = 100;

    [Test]
    public async Task Measure()
    {
        var watch = Stopwatch.StartNew();
        var items = (Environment.GetEnvironmentVariable(ItemsVariable) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        var all = Environment.GetEnvironmentVariable(AllVariable) == "1";

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        // Some joke items log errors when used. That is their fault and must not end a run.
        server.CfgMan.SetCVar(RTCVars.FailureLogLevel, LogLevel.Fatal);
        server.ResolveDependency<ILogManager>().RootSawmill.Level = LogLevel.Fatal;

        var subjects = new List<WGBalanceSubject>();
        var groups = new List<WGBalanceGroupPrototype>();
        var known = new Dictionary<string, WGBalanceResultPrototype>();
        var previous = new Dictionary<string, int>();
        var leftAlone = new HashSet<string>();
        var catalogue = new WGBalanceCatalogue(pair);
        await server.WaitPost(() =>
        {
            foreach (var result in server.ProtoMan.EnumeratePrototypes<WGBalanceResultPrototype>())
            {
                known[result.Hash] = result;
                foreach (var item in result.Items.Concat(result.NotWeapons))
                {
                    if (result.ByHand == WGBalanceByHand.None)
                        previous[item] = result.Class;
                }
            }

            leftAlone.UnionWith(server.ProtoMan.EnumeratePrototypes<WGBalanceEntryPrototype>().Where(e => e.LeaveAlone).SelectMany(e => e.Items).Select(i => i.Id));
            groups.AddRange(server.ProtoMan.EnumeratePrototypes<WGBalanceGroupPrototype>().OrderBy(g => g.ID, StringComparer.Ordinal));
            groups.ForEach(g => subjects.AddRange(catalogue.Subjects(g)));
        });

        var missing = items.Where(i => !subjects.Any(s => s.Items.Any(o => o.Id == i))).ToList();
        Assert.That(missing, Is.Empty, "no group holds these");

        var rows = new List<WGBalanceRow>();
        var wanted = new List<WGBalanceSubject>();
        foreach (var subject in subjects)
        {
            var asked = items.Count > 0 && subject.Items.Any(i => items.Contains(i.Id));
            if (asked || items.Count == 0 && (all || !known.ContainsKey(subject.Hash)))
                wanted.Add(subject);
            else if (known.TryGetValue(subject.Hash, out var old))
                rows.Add(new WGBalanceRow { Subject = subject, Seconds = new(old.Seconds), InjurySeconds = new(old.InjurySeconds), ByHand = old.ByHand });
        }

        if (items.Count == 0 && catalogue.Unknown.Count > 0)
        {
            TestContext.Out.WriteLine("Not looked at, add each to the group's relevant or ignored list:\n" +
                                      string.Join("\n", catalogue.Unknown.Select(u => $"  {u.Key} ({u.Value})")));
        }

        if (Environment.GetEnvironmentVariable(ModeVariable) == "list")
        {
            foreach (var subject in wanted)
            {
                TestContext.Out.WriteLine($"{subject.Group.ID} {subject.ByHand} {string.Join(" ", subject.Items)}");
            }

            TestContext.Out.WriteLine($"{wanted.Count} of {subjects.Count} rows to measure");
            await pair.CleanReturnAsync();
            return;
        }

        var measured = await Measure(pair, wanted, Math.Min(Lanes, Math.Max(wanted.Count * 5, 10)));
        rows.AddRange(measured);
        WGBalanceReport.Grade(rows, previous, leftAlone);

        foreach (var group in groups)
        {
            TestContext.Out.WriteLine(items.Count > 0
                ? string.Join("\n", measured.Where(r => r.Subject.Group == group).Select(WGBalanceReport.Line))
                : WGBalanceReport.Summary(group, rows));
        }

        foreach (var row in measured.Where(r => r.Fault != null))
        {
            TestContext.Out.WriteLine($"FAULT {row.Subject.First}: {row.Fault}");
        }

        TestContext.Out.WriteLine($"{measured.Count} of {subjects.Count} rows measured in {watch.Elapsed.TotalSeconds:0} s");
        if (Environment.GetEnvironmentVariable(ModeVariable) == "write")
        {
            var folder = Path.Combine(RepoRoot(), Folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "results.yml"), WGBalanceReport.Yaml(rows));
            await File.WriteAllTextAsync(Path.Combine(folder, "results.csv"),
                WGBalanceReport.Csv(rows, server.ProtoMan, server.ResolveDependency<ILocalizationManager>()));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Measures each subject in every situation of its group. Each way to use a weapon is tried once, and the quickest
    /// is then fought five times; the median counts.
    /// </summary>
    public static async Task<List<WGBalanceRow>> Measure(TestPair pair, IReadOnlyList<WGBalanceSubject> subjects, int lanes, int repeats = 5)
    {
        var rows = subjects.Select(s => new WGBalanceRow { Subject = s, ByHand = s.ByHand, Measured = true }).ToList();
        var arena = new WGBalanceArena(pair);
        await arena.Build(lanes);

        var tries = new List<WGBalanceFight>();
        var styles = new Dictionary<WGBalanceRow, List<WGBalanceStyle>>();
        var hopeless = new HashSet<WGBalanceRow>();
        // The screening situations go first. A book that takes forever to down a bare target needn't try the armored one.
        foreach (var screen in new[] { true, false })
        {
            var round = new List<WGBalanceFight>();
            await pair.Server.WaitPost(() =>
            {
                foreach (var row in rows.Where(r => r.ByHand == WGBalanceByHand.None && !hopeless.Contains(r)))
                {
                    if (!styles.TryGetValue(row, out var known))
                        styles[row] = known = arena.Styles(row.Subject);
                    foreach (var situation in row.Subject.Group.Situations.Keys.Where(s => row.Subject.Group.Screen.Contains(s) == screen))
                    {
                        foreach (var style in known)
                        {
                            round.Add(new WGBalanceFight
                            {
                                Subject = row.Subject,
                                Situation = pair.Server.ProtoMan.Index(situation),
                                Style = style,
                            });
                        }
                    }
                }
            });
            await arena.Run(round);
            tries.AddRange(round);
            if (!screen)
                break;

            foreach (var fought in round.Where(f => f.Fault == null).GroupBy(f => f.Subject))
            {
                var best = fought.Max(f => WGBalanceMath.Strength(f.Subject.Group.Situations[f.Situation.ID], f.Seconds));
                if (best < fought.Key.Group.Floor * 0.5f)
                    hopeless.Add(rows.First(r => r.Subject == fought.Key));
            }
        }

        var fights = new List<WGBalanceFight>();
        foreach (var row in rows.Where(r => r.ByHand == WGBalanceByHand.None))
        {
            var mine = tries.Where(f => f.Subject == row.Subject).ToList();
            // One way that doesn't work leaves the others; a situation where none does leaves nothing to grade.
            if (mine.GroupBy(f => f.Situation).FirstOrDefault(g => g.All(f => f.Fault != null)) is { } broken)
            {
                row.Fault = $"{broken.Key.ID}: {broken.First().Fault}";
                row.ByHand = broken.All(f => f.Fault == WGBalanceArena.NoAmmunition)
                    ? WGBalanceByHand.NoAmmunition
                    : WGBalanceByHand.WouldNotWork;
                continue;
            }

            // The quickest way to win by any means isn't always the quickest to injure.
            var quickest = new HashSet<WGBalanceFight>();
            foreach (var tried in mine.Where(f => f.Fault == null).GroupBy(f => f.Situation))
            {
                var any = tried.MinBy(f => f.Seconds)!;
                var injury = tried.MinBy(f => f.InjurySeconds)!;
                quickest.Add(any);
                if (injury.InjurySeconds < any.InjurySeconds)
                    quickest.Add(injury);
                Note(row, tried.Key.ID, any.Seconds, injury.InjurySeconds);
            }

            // What is nowhere near a weapon after one look needs no five more.
            if (WGBalanceMath.Strength(row.Subject.Group, row.Seconds).Strength < row.Subject.Group.Floor * 0.6f)
                continue;

            foreach (var best in quickest)
            {
                for (var i = 1; i <= repeats; i++)
                {
                    fights.Add(new WGBalanceFight { Subject = row.Subject, Situation = best.Situation, Style = best.Style, Repeat = i });
                }
            }
        }

        await arena.Run(fights);
        foreach (var fought in fights.GroupBy(f => (f.Subject, f.Situation)))
        {
            var row = rows.First(r => r.Subject == fought.Key.Subject);
            var ways = fought.Where(f => f.Fault == null).GroupBy(f => f.Style).ToList();
            if (ways.Count > 0)
                Note(row, fought.Key.Situation.ID, ways.Min(w => Median(w.Select(f => f.Seconds))), ways.Min(w => Median(w.Select(f => f.InjurySeconds))));
            else
                row.Fault = fought.First().Fault;
        }

        return rows;
    }

    /// <summary>Keeps the time by injury only where a knockout was quicker.</summary>
    private static void Note(WGBalanceRow row, string situation, float any, float injury)
    {
        row.Seconds[situation] = MathF.Round(any, 1);
        if (MathF.Round(injury, 1) > MathF.Round(any, 1))
            row.InjurySeconds[situation] = MathF.Round(injury, 1);
        else
            row.InjurySeconds.Remove(situation);
    }

    private static float Median(IEnumerable<float> times)
    {
        var sorted = times.Order().ToList();
        return sorted[sorted.Count / 2];
    }

    /// <summary>The folder the repository is in, found upward from the test's own.</summary>
    private static string RepoRoot()
    {
        for (var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); folder != null; folder = folder.Parent)
        {
            if (Directory.Exists(Path.Combine(folder.FullName, Folder)))
                return folder.FullName;
        }

        throw new DirectoryNotFoundException(Folder);
    }
}
