using System.Collections.Generic;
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
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.TitleScreen;

/// <summary>The lobby title's letters as the SSymphony panel runs them, kept over a restart.</summary>
/// <remarks>
/// The panel picks which reactions may come up at random and what a click does. It can also play one for everyone at once,
/// or pass on the clicks made on its own live preview, a few a second at most.
/// Behind the admin API token, as the other lobby endpoints are.
/// </remarks>
public sealed partial class WGLetterSystem : EntitySystem
{
    /// <summary>
    /// GET: the settings and the reactions. POST {"trigger": id} plays one now; {"press": {"letter", "reaction"}} clicks
    /// one letter; {"settings": {...}} changes them.
    /// </summary>
    public const string Path = "/symphony/lobby/letters";

    /// <summary>What the panel calls a click that plays the visit's random pick.</summary>
    public const string RandomClick = "random";

    /// <summary>Most clicks passed on to players in a second, whoever makes them.</summary>
    public const int PressesPerSecond = 10;

    /// <summary>How long after one logged click the next is logged, so a session of them is a line or two.</summary>
    private static readonly TimeSpan PressLogGap = TimeSpan.FromMinutes(1);

    private static readonly ResPath SavedDir = new("/symphony/lobby");
    private static readonly ResPath SavedFile = new("/symphony/lobby/letters.json");

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Queue<TimeSpan> _presses = new();
    private TimeSpan _pressLogged = TimeSpan.MinValue;
    private WGLetterSettings _settings = new();

    /// <summary>The settings every client's title follows.</summary>
    public WGLetterSettings Settings => _settings;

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
            RaiseNetworkEvent(new WGLetterSettingsEvent(_settings), args.Session);
    }

    /// <summary>Plays the reaction on every client's title now, in the pool or not.</summary>
    public void Trigger(WGLetterReaction reaction)
    {
        RaiseNetworkEvent(new WGLetterTriggerEvent(reaction), Filter.Empty().AddPlayers(_players.NetworkedSessions));
    }

    /// <summary>Clicks a letter on every client's title now; false when too many have come in the last second.</summary>
    public bool Press(WGLetterReaction reaction, int letter)
    {
        var now = _timing.RealTime;
        while (_presses.TryPeek(out var first) && now - first >= TimeSpan.FromSeconds(1))
            _presses.Dequeue();
        if (_presses.Count >= PressesPerSecond)
            return false;

        _presses.Enqueue(now);
        RaiseNetworkEvent(new WGLetterPressEvent(reaction, letter), Filter.Empty().AddPlayers(_players.NetworkedSessions));
        return true;
    }

    /// <summary>Takes new settings, tells every client and saves them; false when they couldn't be saved.</summary>
    public bool Apply(WGLetterSettings settings, bool save = true)
    {
        settings.IdleRate = Math.Clamp(settings.IdleRate, 0f, WGLetterSettings.MaxIdleRate);
        _settings = settings;
        RaiseNetworkEvent(new WGLetterSettingsEvent(_settings), Filter.Empty().AddPlayers(_players.NetworkedSessions));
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

        LettersBody? body;
        try
        {
            body = await context.RequestBodyJsonAsync<LettersBody>();
        }
        catch (Exception)
        {
            body = null;
        }

        WGLetterReaction reaction = default;
        var triggering = body?.Trigger != null;
        var asked = (triggering ? 1 : 0) + (body?.Settings != null ? 1 : 0) + (body?.Press != null ? 1 : 0);
        if (body == null
            || asked != 1
            || triggering && !WGLetterReactions.TryParse(body.Trigger!, out reaction)
            || body.Press is { } sent && (sent.Letter is < 0 or >= WGLetterReactions.Letters || !WGLetterReactions.TryParse(sent.Reaction, out reaction))
            || body.Settings?.Click is { } click && click != RandomClick && !WGLetterReactions.TryParse(click, out _))
        {
            var ids = string.Join("|", WGLetterReactions.All.Select(WGLetterReactions.Id));
            await context.RespondAsync($"expected {{\"trigger\": \"{ids}\"}}, {{\"press\": {{\"letter\": 0 to {WGLetterReactions.Letters - 1}, \"reaction\": one of them}}}} or {{\"settings\": {{\"click\": \"{RandomClick}\" or one of them, \"idle_rate\", \"reactions\": {{\"<id>\": true|false}}}}}}", HttpStatusCode.BadRequest);
            return true;
        }

        if (body.Press is { } press)
        {
            await HandlePress(context, body.Actor, reaction, press.Letter);
            return true;
        }

        var state = await _tasks.OnMainThread(() =>
        {
            bool? saved = null;
            if (triggering)
                Trigger(reaction);
            else
                saved = Apply(Merge(_settings, body.Settings!));
            var current = State();
            current.Saved = saved;
            return current;
        });
        Log.Info(triggering
            ? $"{body.Actor ?? "The panel"} played the lobby title's {body.Trigger} for everyone ({state.InLobby} in the lobby)"
            : $"{body.Actor ?? "The panel"} changed the lobby title's letters{(state.Saved == false ? ", but the settings couldn't be saved and last only until the next restart" : "")}");
        await context.RespondJsonAsync(state);
        return true;
    }

    /// <summary>Passes a click on the panel's live preview on to everyone, or says there have been too many.</summary>
    private async Task HandlePress(IStatusHandlerContext context, string? actor, WGLetterReaction reaction, int letter)
    {
        var state = await _tasks.OnMainThread(() =>
        {
            if (!Press(reaction, letter))
                return null;

            if (_pressLogged == TimeSpan.MinValue || _timing.RealTime - _pressLogged >= PressLogGap)
            {
                _pressLogged = _timing.RealTime;
                Log.Info($"{actor ?? "The panel"} is clicking the lobby title for everyone ({WGLetterReactions.Id(reaction)})");
            }

            return State();
        });

        if (state == null)
            await context.RespondAsync("too many clicks at once", HttpStatusCode.TooManyRequests);
        else
            await context.RespondJsonAsync(state);
    }

    /// <summary>The current settings with only the fields the panel sent changed.</summary>
    private static WGLetterSettings Merge(WGLetterSettings current, SettingsBody sent)
    {
        var merged = current.Clone();
        if (sent.IdleRate is { } rate)
            merged.IdleRate = rate;
        if (sent.Click is { } click)
            merged.Click = WGLetterReactions.TryParse(click, out var forced) ? forced : null;
        foreach (var (id, on) in sent.Reactions ?? new Dictionary<string, bool>())
        {
            if (!WGLetterReactions.TryParse(id, out var reaction))
                continue;
            if (on)
                merged.Pool.Add(reaction);
            else
                merged.Pool.Remove(reaction);
        }

        return merged;
    }

    private LettersState State()
    {
        return new LettersState
        {
            SymphonyModule = SharedSymphony.ModuleVersion,
            Players = _players.PlayerCount,
            InLobby = _players.Sessions.Count(s =>
                !_ticker.PlayerGameStatuses.TryGetValue(s.UserId, out var status) || status != PlayerGameStatus.JoinedGame),
            Settings = ToBody(_settings),
            Reactions = WGLetterReactions.All.Select(reaction => new ReactionChoice
            {
                Id = WGLetterReactions.Id(reaction),
                Name = Loc.GetString($"wg-title-screen-letters-{WGLetterReactions.Id(reaction)}"),
                Description = Loc.GetString($"wg-title-screen-letters-{WGLetterReactions.Id(reaction)}-description"),
            }).ToList(),
        };
    }

    private static SettingsBody ToBody(WGLetterSettings settings)
    {
        return new SettingsBody
        {
            Click = settings.Click is { } click ? WGLetterReactions.Id(click) : RandomClick,
            IdleRate = settings.IdleRate,
            Reactions = WGLetterReactions.All.ToDictionary(WGLetterReactions.Id, settings.Pool.Contains),
        };
    }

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
                Apply(Merge(new WGLetterSettings(), saved), save: false);
        }
        catch (Exception e)
        {
            Log.Error($"Could not read {SavedFile}, so the lobby title's letters use their defaults: {e.Message}");
        }
    }

    private sealed class LettersBody
    {
        [JsonPropertyName("trigger")] public string? Trigger { get; set; }
        [JsonPropertyName("press")] public PressBody? Press { get; set; }
        [JsonPropertyName("settings")] public SettingsBody? Settings { get; set; }
        [JsonPropertyName("actor")] public string? Actor { get; set; }
    }

    private sealed class PressBody
    {
        [JsonPropertyName("letter")] public int Letter { get; set; } = -1;
        [JsonPropertyName("reaction")] public string Reaction { get; set; } = "";
    }

    private sealed class SettingsBody
    {
        [JsonPropertyName("click")] public string? Click { get; set; }
        [JsonPropertyName("idle_rate")] public float? IdleRate { get; set; }
        [JsonPropertyName("reactions")] public Dictionary<string, bool>? Reactions { get; set; }
    }

    private sealed class LettersState
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; }
        [JsonPropertyName("players")] public int Players { get; set; }
        [JsonPropertyName("in_lobby")] public int InLobby { get; set; }
        [JsonPropertyName("settings")] public SettingsBody Settings { get; set; } = new();
        [JsonPropertyName("reactions")] public List<ReactionChoice> Reactions { get; set; } = new();

        /// <summary>After a settings change: whether it was saved to outlast a restart. Absent otherwise.</summary>
        [JsonPropertyName("saved")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Saved { get; set; }
    }

    private sealed class ReactionChoice
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("description")] public string Description { get; set; } = "";
    }
}
