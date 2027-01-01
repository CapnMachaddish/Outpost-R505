using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Content.Server.GameTicking;
using Content.Server.Symphony;
using Content.Shared._WG.TitleScreen;
using Content.Shared.GameTicking;
using Content.Shared.Symphony;
using Robust.Server.Player;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.TitleScreen;

/// <summary>
/// The lobby title's neon rule as the SSymphony panel runs it: the settings every client's rule follows, kept over a
/// restart, and effects set off for everyone at once. Behind the admin API token, as the other lobby endpoints are.
/// </summary>
public sealed partial class WGNeonRuleSystem : EntitySystem
{
    /// <summary>GET: the settings and the effects. POST {"trigger": id} plays one now; {"settings": {...}} changes them.</summary>
    public const string Path = "/symphony/lobby/neon";

    private static readonly ResPath SavedDir = new("/symphony/lobby");
    private static readonly ResPath SavedFile = new("/symphony/lobby/neon.json");

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private GameTicker _ticker = default!;

    private WGNeonSettings _settings = new();

    /// <summary>The settings every client's rule follows.</summary>
    public WGNeonSettings Settings => _settings;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        Restore();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            RaiseNetworkEvent(new WGNeonSettingsEvent(_settings), args.Session);
    }

    /// <summary>Plays the effect on every client now, enabled or not.</summary>
    public void Trigger(WGNeonEffect effect)
    {
        RaiseNetworkEvent(new WGNeonTriggerEvent(effect), Filter.Empty().AddPlayers(_players.NetworkedSessions));
    }

    /// <summary>
    /// Takes new settings, clamped to their ranges, tells every client and saves them. False when they couldn't be
    /// saved: they still hold until the next restart.
    /// </summary>
    public bool Apply(WGNeonSettings settings, bool save = true)
    {
        settings.DriftSeconds = Math.Clamp(settings.DriftSeconds, WGNeonTimings.MinDriftSeconds, WGNeonTimings.MaxDriftSeconds);
        settings.RandomRate = Math.Clamp(settings.RandomRate, 0f, WGNeonTimings.MaxRandomRate);
        _settings = settings;
        RaiseNetworkEvent(new WGNeonSettingsEvent(_settings), Filter.Empty().AddPlayers(_players.NetworkedSessions));
        return !save || Save();
    }

    // Runs on the status host's thread; the work itself hops to the main thread.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        if (context.Url.AbsolutePath != Path)
            return false;
        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;

        if (context.RequestMethod == HttpMethod.Get)
        {
            await context.RespondJsonAsync(await _tasks.OnMainThread(State));
            return true;
        }

        if (context.RequestMethod != HttpMethod.Post)
        {
            await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
            return true;
        }

        NeonBody? body;
        try
        {
            body = await context.RequestBodyJsonAsync<NeonBody>();
        }
        catch (Exception)
        {
            body = null;
        }

        WGNeonEffect effect = default;
        var triggering = body?.Trigger != null;
        if (body == null || triggering == (body.Settings != null) || (triggering && !WGNeonTimings.TryParse(body.Trigger!, out effect)))
        {
            var ids = string.Join("|", WGNeonTimings.All.Select(WGNeonTimings.Id));
            await context.RespondAsync($"expected {{\"trigger\": \"{ids}\"}} or {{\"settings\": {{\"drift\", \"drift_seconds\", \"glow\", \"random_rate\", \"effects\": {{\"<id>\": true|false}}}}}}", HttpStatusCode.BadRequest);
            return true;
        }

        var state = await _tasks.OnMainThread(() =>
        {
            bool? saved = null;
            if (triggering)
                Trigger(effect);
            else
                saved = Apply(Merge(_settings, body.Settings!));
            var current = State();
            // The settings are live either way; "saved": false says they won't outlast a restart.
            current.Saved = saved;
            return current;
        });
        Log.Info(triggering
            ? $"{body.Actor ?? "The panel"} played the lobby rule's {body.Trigger} for everyone ({state.InLobby} in the lobby)"
            : $"{body.Actor ?? "The panel"} changed the lobby rule's settings{(state.Saved == false ? ", but they couldn't be saved and last only until the next restart" : "")}");
        await context.RespondJsonAsync(state);
        return true;
    }

    /// <summary>The current settings with only the fields the panel sent changed.</summary>
    private static WGNeonSettings Merge(WGNeonSettings current, SettingsBody sent)
    {
        var merged = current.Clone();
        if (sent.Drift is { } drift)
            merged.Drift = drift;
        if (sent.DriftSeconds is { } seconds)
            merged.DriftSeconds = seconds;
        if (sent.Glow is { } glow)
            merged.Glow = glow;
        if (sent.RandomRate is { } rate)
            merged.RandomRate = rate;
        foreach (var (id, on) in sent.Effects ?? new Dictionary<string, bool>())
        {
            if (!WGNeonTimings.TryParse(id, out var effect))
                continue;
            if (on)
                merged.Enabled.Add(effect);
            else
                merged.Enabled.Remove(effect);
        }

        return merged;
    }

    private NeonState State()
    {
        return new NeonState
        {
            SymphonyModule = SharedSymphony.ModuleVersion,
            Players = _players.PlayerCount,
            InLobby = _players.Sessions.Count(s =>
                !_ticker.PlayerGameStatuses.TryGetValue(s.UserId, out var status) || status != PlayerGameStatus.JoinedGame),
            Settings = ToBody(_settings),
            Effects = WGNeonTimings.All.Select(effect => new EffectChoice
            {
                Id = WGNeonTimings.Id(effect),
                Name = Loc.GetString($"wg-title-screen-neon-{WGNeonTimings.Id(effect)}"),
                Description = Loc.GetString($"wg-title-screen-neon-{WGNeonTimings.Id(effect)}-description"),
                Kind = WGNeonTimings.IsRandom(effect) ? "random" : "interaction",
            }).ToList(),
        };
    }

    private static SettingsBody ToBody(WGNeonSettings settings)
    {
        return new SettingsBody
        {
            Drift = settings.Drift,
            DriftSeconds = settings.DriftSeconds,
            Glow = settings.Glow,
            RandomRate = settings.RandomRate,
            Effects = WGNeonTimings.All.ToDictionary(WGNeonTimings.Id, settings.Enabled.Contains),
        };
    }

    /// <summary>Writes the settings out; false, with the error logged, when they couldn't be written.</summary>
    private bool Save()
    {
        try
        {
            _resources.UserData.CreateDir(SavedDir);
            WGSafeFile.Write(_resources.UserData, SavedFile, JsonSerializer.Serialize(ToBody(_settings)));
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Could not write {SavedFile}, so the last saved settings come back at the next restart: {e.Message}");
            return false;
        }
    }

    private void Restore()
    {
        try
        {
            var data = _resources.UserData;
            if (WGSafeFile.Pick(data, SavedFile) is not { } file)
                return;
            if (JsonSerializer.Deserialize<SettingsBody>(data.ReadAllText(file)) is { } saved)
                Apply(Merge(new WGNeonSettings(), saved), save: false);
        }
        catch (Exception e)
        {
            Log.Error($"Could not read {SavedFile}, so the lobby rule uses its defaults: {e.Message}");
        }
    }

    private sealed class NeonBody
    {
        [JsonPropertyName("trigger")] public string? Trigger { get; set; }
        [JsonPropertyName("settings")] public SettingsBody? Settings { get; set; }
        [JsonPropertyName("actor")] public string? Actor { get; set; }
    }

    private sealed class SettingsBody
    {
        [JsonPropertyName("drift")] public bool? Drift { get; set; }
        [JsonPropertyName("drift_seconds")] public float? DriftSeconds { get; set; }
        [JsonPropertyName("glow")] public bool? Glow { get; set; }
        [JsonPropertyName("random_rate")] public float? RandomRate { get; set; }
        [JsonPropertyName("effects")] public Dictionary<string, bool>? Effects { get; set; }
    }

    private sealed class NeonState
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; }
        [JsonPropertyName("players")] public int Players { get; set; }
        [JsonPropertyName("in_lobby")] public int InLobby { get; set; }
        [JsonPropertyName("settings")] public SettingsBody Settings { get; set; } = new();
        [JsonPropertyName("effects")] public List<EffectChoice> Effects { get; set; } = new();

        /// <summary>After a settings change: whether it was saved to outlast a restart. Absent otherwise.</summary>
        [JsonPropertyName("saved")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Saved { get; set; }
    }

    private sealed class EffectChoice
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("description")] public string Description { get; set; } = "";
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    }
}
