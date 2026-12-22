using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Companies;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.BankLedger;

/// <summary>
/// Writes every bank and company transaction of a round to <c>/wg_economy/round-N/</c> in the server data folder, as
/// JSON Lines that staff and their tools can parse, with a summary at round end (#1347). Off unless
/// <see cref="WGEconomyCVars.DumpEnabled"/> is set, and without anyone's name or account unless
/// <see cref="WGEconomyCVars.DumpNames"/> is. It also keeps the running
/// totals behind <c>economyreport</c> and alerts staff when a character takes in a lot of money quickly.
/// </summary>
public sealed partial class WGEconomyDumpSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameMapManager _maps = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Where the dumps go, in the server data folder.</summary>
    public static readonly ResPath Folder = new("/wg_economy");

    /// <summary>Raised to 2 and up only when a field changes meaning or goes away.</summary>
    public const int SchemaVersion = 1;

    private const int TopCharacters = 10;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(10);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonSerializerOptions JsonIndented = new(Json) { WriteIndented = true };

    private int _round;
    /// <summary>Whether a round is being dumped; round 0 is a real round id before the first round starts.</summary>
    private bool _active;
    private DateTime _started;
    private TimeSpan _startedAt;
    private int _peakPlayers;
    private TimeSpan _nextFlush;
    private readonly StringBuilder _bankLines = new();
    private readonly StringBuilder _companyLines = new();
    private readonly Dictionary<WGBankLedgerKind, WGEconomyKindTotal> _kinds = new();
    private readonly Dictionary<WGCompanyLedgerKind, WGEconomyKindTotal> _companyKinds = new();
    private readonly Dictionary<(Guid User, int Slot), WGEconomyCharacterTotal> _characters = new();
    private readonly Dictionary<int, WGEconomyCompanyTotal> _companies = new();
    private readonly Dictionary<(Guid User, int Slot), List<(TimeSpan At, WGBankLedgerKind Kind, long Amount)>> _income = new();
    private readonly Dictionary<(Guid User, int Slot), TimeSpan> _alertedUntil = new();
    private readonly List<WGEconomyAlert> _alerts = new();

    /// <summary>The random id that stands for each player in this round's dump while names are off.</summary>
    private readonly Dictionary<Guid, Guid> _aliases = new();

    /// <summary>Rows of finished rounds that couldn't be written yet, with the file they belong in.</summary>
    private readonly List<(ResPath Path, string Text)> _late = new();

    /// <summary>Files a failed write may have left part of a batch in, and how long they were before it.</summary>
    private readonly Dictionary<ResPath, long> _torn = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartedEvent>(ev => Begin(ev.RoundId));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Finish());
        Subs.CVar(_cfg, WGEconomyCVars.DumpEnabled, OnDumpEnabled, true);
    }

    /// <summary>
    /// Prepares the folder once the dump is on, and starts on the round in progress if there is one. Turned off, it
    /// writes the rows recorded until then.
    /// </summary>
    private void OnDumpEnabled(bool enabled)
    {
        if (!enabled)
        {
            WriteRows();
            return;
        }

        Try(() =>
        {
            _resources.UserData.CreateDir(Folder);
            _resources.UserData.WriteAllText(Folder / "SCHEMA.md", WGEconomySchema.Text);
            Prune();
        }, "prepare the economy dump folder");
        WriteMeta(null);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Finish();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextFlush)
            return;

        _nextFlush = _timing.CurTime + FlushInterval;
        Flush();
    }

    /// <summary>Counts a change to a character's bank account, called by the bank ledger for every row it records.</summary>
    public void Personal(WGBankLedgerWrite write)
    {
        EnsureRound();
        var key = (write.UserId, write.Slot);
        var user = new NetUserId(write.UserId);
        if (!_characters.TryGetValue(key, out var character))
        {
            character = new WGEconomyCharacterTotal
            {
                UserId = write.UserId,
                Username = Username(user),
                Slot = write.Slot,
                Character = CharacterName(user, write.Slot),
                BalanceStart = write.BalanceAfter - write.Amount,
            };
            _characters[key] = character;
        }

        character.BalanceEnd = write.BalanceAfter;
        character.Count++;
        if (write.Amount > 0)
            character.In += write.Amount;
        else
            character.Out -= write.Amount;
        Count(_kinds, write.Kind, write.Amount);

        // A note can name someone too, such as the player a warrant was paid for.
        var names = _cfg.GetCVar(WGEconomyCVars.DumpNames);
        AppendLine(_bankLines, new WGEconomyBankLine(write.Time, RoundSeconds(), _round, names ? write.UserId : Alias(write.UserId),
            names ? character.Username : string.Empty, write.Slot, names ? character.Character : string.Empty, write.Kind,
            names ? write.Note : string.Empty, write.Amount, write.BalanceAfter));
        CheckIncome(key, character, write.Kind, write.Amount);
    }

    /// <summary>Counts a change to a company's account, called for every company ledger row.</summary>
    public void Company(int companyId, string name, WolfgateCompanyLedger entry)
    {
        EnsureRound();
        if (!_companies.TryGetValue(companyId, out var company))
        {
            company = new WGEconomyCompanyTotal
            {
                CompanyId = companyId,
                Company = name,
                BalanceStart = entry.BalanceAfter - entry.Amount,
            };
            _companies[companyId] = company;
        }

        var kind = (WGCompanyLedgerKind) entry.Kind;
        company.Company = name;
        company.BalanceEnd = entry.BalanceAfter;
        company.Count++;
        if (entry.Amount > 0)
            company.In += entry.Amount;
        else
            company.Out -= entry.Amount;
        Count(_companyKinds, kind, entry.Amount);

        // Company notes can name members, as the actor does.
        var names = _cfg.GetCVar(WGEconomyCVars.DumpNames);
        AppendLine(_companyLines, new WGEconomyCompanyLine(entry.Time, RoundSeconds(), _round, companyId, name, kind,
            names ? entry.ActorName : string.Empty, names ? entry.Note : string.Empty, entry.Amount, entry.BalanceAfter));
    }

    /// <summary>The round so far: money in and out by label, the biggest winners and losers, companies and alerts.</summary>
    public WGEconomyReport Report()
    {
        var gainers = _characters.Values.OrderByDescending(c => c.Net).Where(c => c.Net > 0).Take(TopCharacters).ToList();
        var losers = _characters.Values.OrderBy(c => c.Net).Where(c => c.Net < 0).Take(TopCharacters).ToList();
        return new WGEconomyReport
        {
            Round = _round,
            Started = _started,
            DurationSeconds = RoundSeconds(),
            PeakPlayers = _peakPlayers,
            Characters = _characters.Count,
            MoneyIn = _kinds.Values.Sum(k => k.In),
            MoneyOut = _kinds.Values.Sum(k => k.Out),
            ByKind = _kinds.OrderByDescending(k => k.Value.In + k.Value.Out)
                .Select(k => k.Value with { Kind = k.Key.ToString() }).ToList(),
            CompanyByKind = _companyKinds.OrderByDescending(k => k.Value.In + k.Value.Out)
                .Select(k => k.Value with { Kind = k.Key.ToString() }).ToList(),
            TopGainers = gainers,
            TopLosers = losers,
            Companies = _companies.Values.OrderByDescending(c => c.In + c.Out).ToList(),
            Alerts = _alerts.ToList(),
        };
    }

    /// <summary>The report as the dump holds it: without names or accounts unless they are turned on.</summary>
    private WGEconomyReport DumpReport()
    {
        var report = Report();
        if (_cfg.GetCVar(WGEconomyCVars.DumpNames))
            return report;

        return report with
        {
            TopGainers = report.TopGainers.Select(Nameless).ToList(),
            TopLosers = report.TopLosers.Select(Nameless).ToList(),
            Alerts = report.Alerts.Select(a => a with
            {
                UserId = Alias(a.UserId), Username = string.Empty, Character = string.Empty,
            }).ToList(),
        };
    }

    private WGEconomyCharacterTotal Nameless(WGEconomyCharacterTotal character)
    {
        return character with { UserId = Alias(character.UserId), Username = string.Empty, Character = string.Empty };
    }

    private Guid Alias(Guid user)
    {
        if (!_aliases.TryGetValue(user, out var alias))
            _aliases[user] = alias = Guid.NewGuid();
        return alias;
    }

    /// <summary>Writes the rows waiting since the last flush. Rows that fail to write are kept and tried again.</summary>
    public void Flush()
    {
        _peakPlayers = Math.Max(_peakPlayers, _players.PlayerCount);
        if (!_cfg.GetCVar(WGEconomyCVars.DumpEnabled))
        {
            _bankLines.Clear();
            _companyLines.Clear();
            _late.Clear();
            return;
        }

        WriteRows();
    }

    private void WriteRows()
    {
        _late.RemoveAll(late => Append(late.Path, late.Text));
        if (Append(BankFile, _bankLines.ToString()))
            _bankLines.Clear();
        if (Append(CompanyFile, _companyLines.ToString()))
            _companyLines.Clear();
    }

    private ResPath BankFile => RoundFolder(_round) / "bank.jsonl";
    private ResPath CompanyFile => RoundFolder(_round) / "company.jsonl";

    /// <summary>The folder a round's dump is written to.</summary>
    public static ResPath RoundFolder(int round) => Folder / $"round-{round}";

    private void EnsureRound()
    {
        if (!_active)
            Begin(_ticker.RoundId);
    }

    private void Begin(int round)
    {
        if (_active && round == _round)
            return;

        Finish();
        _active = true;
        _round = round;
        _started = DateTime.UtcNow;
        _startedAt = _timing.CurTime;
        _peakPlayers = _players.PlayerCount;
        WriteMeta(null);
    }

    /// <summary>Writes what is left of the round, its summary and its final metadata, then starts afresh.</summary>
    private void Finish()
    {
        if (!_active)
            return;

        Flush();
        if (_cfg.GetCVar(WGEconomyCVars.DumpEnabled))
        {
            var report = DumpReport();
            Try(() => _resources.UserData.WriteAllText(RoundFolder(_round) / "summary.json",
                JsonSerializer.Serialize(report, JsonIndented)), $"write the economy summary of round {_round}");
            WriteMeta(DateTime.UtcNow);
            if (_bankLines.Length > 0)
                _late.Add((BankFile, _bankLines.ToString()));
            if (_companyLines.Length > 0)
                _late.Add((CompanyFile, _companyLines.ToString()));
        }

        _active = false;
        _round = 0;
        _peakPlayers = 0;
        _bankLines.Clear();
        _companyLines.Clear();
        _kinds.Clear();
        _companyKinds.Clear();
        _characters.Clear();
        _companies.Clear();
        _income.Clear();
        _alertedUntil.Clear();
        _alerts.Clear();
        _aliases.Clear();
    }

    private void WriteMeta(DateTime? ended)
    {
        if (!_active || !_cfg.GetCVar(WGEconomyCVars.DumpEnabled))
            return;

        var meta = new WGEconomyMeta(SchemaVersion, _round, _maps.GetSelectedMap()?.MapName, _ticker.CurrentPreset?.ID,
            _started, ended, RoundSeconds(), _peakPlayers);
        Try(() =>
        {
            _resources.UserData.CreateDir(RoundFolder(_round));
            _resources.UserData.WriteAllText(RoundFolder(_round) / "meta.json", JsonSerializer.Serialize(meta, JsonIndented));
        }, $"write the economy metadata of round {_round}");
    }

    private void CheckIncome((Guid User, int Slot) key, WGEconomyCharacterTotal character, WGBankLedgerKind kind, long amount)
    {
        var threshold = _cfg.GetCVar(WGEconomyCVars.AlertAmount);
        var minutes = _cfg.GetCVar(WGEconomyCVars.AlertMinutes);
        if (threshold <= 0 || minutes <= 0 || amount <= 0 || kind == WGBankLedgerKind.Admin)
            return;

        var now = _timing.CurTime;
        var window = TimeSpan.FromMinutes(minutes);
        if (!_income.TryGetValue(key, out var income))
            _income[key] = income = new List<(TimeSpan, WGBankLedgerKind, long)>();
        income.Add((now, kind, amount));
        income.RemoveAll(i => now - i.At > window);

        var total = income.Sum(i => i.Amount);
        if (total < threshold || _alertedUntil.TryGetValue(key, out var until) && now < until)
            return;

        _alertedUntil[key] = now + window;
        var byKind = income.GroupBy(i => i.Kind)
            .ToDictionary(g => g.Key.ToString(), g => g.Sum(i => i.Amount));
        var alert = new WGEconomyAlert(DateTime.UtcNow, RoundSeconds(), character.UserId, character.Username,
            character.Character, total, minutes, byKind);
        _alerts.Add(alert);

        var labels = string.Join(", ", byKind.OrderByDescending(k => k.Value).Take(3).Select(k =>
            Loc.GetString("wg-economy-alert-label", ("kind", KindName(k.Key)), ("amount", k.Value))));
        _chat.SendAdminAlert(Loc.GetString("wg-economy-alert", ("character", character.Character),
            ("player", character.Username), ("total", total), ("minutes", minutes), ("labels", labels)));

        var ev = new WGEconomyAlertEvent(alert);
        RaiseLocalEvent(ref ev);
    }

    private string KindName(string kind) =>
        Loc.GetString("wg-bank-ledger-kind-" + kind.ToLowerInvariant());

    private static void Count<T>(Dictionary<T, WGEconomyKindTotal> totals, T kind, long amount) where T : notnull
    {
        if (!totals.TryGetValue(kind, out var total))
            totals[kind] = total = new WGEconomyKindTotal();
        total.Count++;
        if (amount > 0)
            total.In += amount;
        else
            total.Out -= amount;
    }

    private void AppendLine<T>(StringBuilder lines, T line)
    {
        if (!_cfg.GetCVar(WGEconomyCVars.DumpEnabled))
            return;
        lines.Append(JsonSerializer.Serialize(line, Json)).Append('\n');
    }

    /// <summary>Adds lines to a file, all or none. False when they have to be tried again.</summary>
    private bool Append(ResPath path, string lines)
    {
        return lines.Length == 0 || Try(() =>
        {
            _resources.UserData.CreateDir(path.Directory);
            if (_torn.TryGetValue(path, out var whole) && _resources.UserData.Exists(path))
            {
                using var torn = _resources.UserData.Open(path, FileMode.Open, FileAccess.Write, FileShare.Read);
                torn.SetLength(whole);
            }

            using (var stream = _resources.UserData.Open(path, FileMode.Append, FileAccess.Write, FileShare.Read))
            {
                _torn[path] = stream.Position;
                stream.Write(Encoding.UTF8.GetBytes(lines));
            }

            _torn.Remove(path);
        }, $"append to {path}");
    }

    /// <summary>Deletes the oldest round folders beyond the number kept.</summary>
    private void Prune()
    {
        var keep = _cfg.GetCVar(WGEconomyCVars.DumpRounds);
        if (keep <= 0)
            return;

        var rounds = _resources.UserData.DirectoryEntries(Folder)
            .Select(entry => entry.TrimEnd('/'))
            .Where(entry => entry.StartsWith("round-", StringComparison.Ordinal))
            .Select(entry => int.TryParse(entry["round-".Length..], out var round) ? round : -1)
            .Where(round => round >= 0)
            .OrderByDescending(round => round)
            .Skip(keep);
        foreach (var round in rounds)
            _resources.UserData.Delete(RoundFolder(round));
    }

    private double RoundSeconds() => !_active ? 0 : Math.Round((_timing.CurTime - _startedAt).TotalSeconds, 1);

    private string Username(NetUserId user)
    {
        if (_players.TryGetSessionById(user, out var session))
            return session.Name;
        return _players.TryGetPlayerData(user, out var data) ? data.UserName : user.ToString();
    }

    private string CharacterName(NetUserId user, int slot)
    {
        return _prefs.GetPreferencesOrNull(user) is { } prefs && prefs.Characters.TryGetValue(slot, out var profile)
            ? profile.Name
            : string.Empty;
    }

    private bool Try(Action action, string what)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to {what}: {e}");
            return false;
        }
    }
}

/// <summary>Raised when staff are alerted that a character took in a lot of money quickly.</summary>
[ByRefEvent]
public readonly record struct WGEconomyAlertEvent(WGEconomyAlert Alert);

/// <summary>Money in and out under one label.</summary>
public sealed record WGEconomyKindTotal
{
    public string Kind { get; init; } = string.Empty;
    public long In { get; set; }
    public long Out { get; set; }
    public int Count { get; set; }
    public long Net => In - Out;
}

/// <summary>One character's money over the round.</summary>
public sealed record WGEconomyCharacterTotal
{
    public Guid UserId { get; init; }
    public string Username { get; init; } = string.Empty;
    public int Slot { get; init; }
    public string Character { get; init; } = string.Empty;
    public long BalanceStart { get; init; }
    public long BalanceEnd { get; set; }
    public long In { get; set; }
    public long Out { get; set; }
    public int Count { get; set; }
    public long Net => In - Out;
}

/// <summary>One company's money over the round.</summary>
public sealed class WGEconomyCompanyTotal
{
    public int CompanyId { get; init; }
    public string Company { get; set; } = string.Empty;
    public long BalanceStart { get; init; }
    public long BalanceEnd { get; set; }
    public long In { get; set; }
    public long Out { get; set; }
    public int Count { get; set; }
    public long Net => In - Out;
}

/// <summary>A staff alert about fast income, kept for the round summary.</summary>
public sealed record WGEconomyAlert(DateTime Time, double RoundSeconds, Guid UserId, string Username, string Character,
    long Total, int Minutes, Dictionary<string, long> ByKind);

/// <summary>The round's economy, for <c>economyreport</c> and <c>summary.json</c>.</summary>
public sealed record WGEconomyReport
{
    public int SchemaVersion { get; init; } = WGEconomyDumpSystem.SchemaVersion;
    public int Round { get; init; }
    public DateTime Started { get; init; }
    public double DurationSeconds { get; init; }
    public int PeakPlayers { get; init; }
    public int Characters { get; init; }
    public long MoneyIn { get; init; }
    public long MoneyOut { get; init; }
    public long Net => MoneyIn - MoneyOut;
    public List<WGEconomyKindTotal> ByKind { get; init; } = new();
    public List<WGEconomyKindTotal> CompanyByKind { get; init; } = new();
    public List<WGEconomyCharacterTotal> TopGainers { get; init; } = new();
    public List<WGEconomyCharacterTotal> TopLosers { get; init; } = new();
    public List<WGEconomyCompanyTotal> Companies { get; init; } = new();
    public List<WGEconomyAlert> Alerts { get; init; } = new();
}

/// <summary>One line of <c>bank.jsonl</c>.</summary>
public sealed record WGEconomyBankLine(DateTime Time, double RoundSeconds, int Round, Guid UserId, string Username, int Slot,
    string Character, WGBankLedgerKind Kind, string Note, long Amount, long BalanceAfter);

/// <summary>One line of <c>company.jsonl</c>.</summary>
public sealed record WGEconomyCompanyLine(DateTime Time, double RoundSeconds, int Round, int CompanyId, string Company,
    WGCompanyLedgerKind Kind, string Actor, string Note, long Amount, long BalanceAfter);

/// <summary>A round's <c>meta.json</c>.</summary>
public sealed record WGEconomyMeta(int SchemaVersion, int Round, string? Map, string? Preset, DateTime Started, DateTime? Ended,
    double DurationSeconds, int PeakPlayers);
