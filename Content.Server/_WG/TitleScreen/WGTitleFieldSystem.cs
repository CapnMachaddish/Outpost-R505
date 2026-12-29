using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Content.Server.Symphony;
using Content.Shared._WG.TitleScreen;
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
/// The size, colour, shadow and visibility of the title screen's text fields as the SSymphony panel sets them: the same
/// for every client and kept over a restart. Behind the admin API token, as the other lobby endpoints are.
/// </summary>
public sealed partial class WGTitleFieldSystem : EntitySystem
{
    /// <summary>
    /// GET: every field with its ranges, defaults and values. POST {"fields": {"id": {"size", "color", "shadow",
    /// "shown"}}} sets the properties sent, null for the default; {"reset": true} or {"reset": ["id"]} clears fields.
    /// A body takes one of the two, and may name the admin in "actor" for the log. The answer to a POST is the GET
    /// body, with "saved": false when the values could not be written and so last only until the next restart.
    /// </summary>
    public const string Path = "/symphony/lobby/fields";

    private static readonly ResPath SavedDir = new("/symphony/lobby");
    private static readonly ResPath SavedFile = new("/symphony/lobby/fields.json");

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IPlayerManager _players = default!;

    private WGTitleFieldSettings _settings = new();
    private bool _saved = true;

    /// <summary>The values every client's title screen follows.</summary>
    public WGTitleFieldSettings Settings => _settings;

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
            RaiseNetworkEvent(new WGTitleFieldsEvent(_settings), args.Session);
    }

    /// <summary>
    /// Takes new values, held to their ranges, tells every client and saves them. False when they couldn't be saved:
    /// they still hold until the next restart.
    /// </summary>
    public bool Apply(WGTitleFieldSettings settings, bool save = true)
    {
        settings.Clamp();
        _settings = settings;
        RaiseNetworkEvent(new WGTitleFieldsEvent(_settings), Filter.Empty().AddPlayers(_players.NetworkedSessions));
        _saved = !save || Save();
        return _saved;
    }

    /// <summary>
    /// Makes the change a POST body asks for. False, with the reason and nothing changed, when the body names
    /// something that isn't a field or carries a value of the wrong kind.
    /// </summary>
    public bool TryPost(JsonElement body, [NotNullWhen(false)] out string? error)
    {
        if (!TryRead(body, _settings, out var changed, out error))
            return false;

        Apply(changed);
        return true;
    }

    /// <summary>The GET body as the panel reads it.</summary>
    public string StateJson()
    {
        return JsonSerializer.Serialize(State());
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

        JsonElement body;
        try
        {
            body = await context.RequestBodyJsonAsync<JsonElement>();
        }
        catch (Exception)
        {
            body = default;
        }

        var (state, error) = await _tasks.OnMainThread(() =>
            TryPost(body, out var reason) ? ((FieldsState?) PostState(), (string?) null) : (null, reason));
        if (state == null)
        {
            await context.RespondJsonAsync(new ErrorBody { Error = error ?? "" }, HttpStatusCode.BadRequest);
            return true;
        }

        var actor = body.TryGetProperty("actor", out var name) && name.ValueKind == JsonValueKind.String
            ? name.GetString()
            : null;
        Log.Info($"{actor ?? "The panel"} changed the title screen's fields");
        await context.RespondJsonAsync(state);
        return true;
    }

    /// <summary>The current values with what the body sent changed; false with the reason when the body is no good.</summary>
    private static bool TryRead(
        JsonElement body,
        WGTitleFieldSettings current,
        [NotNullWhen(true)] out WGTitleFieldSettings? changed,
        [NotNullWhen(false)] out string? error)
    {
        changed = null;
        var next = current.Clone();
        var hasReset = false;
        var hasFields = false;
        if (body.ValueKind == JsonValueKind.Object)
        {
            hasReset = body.TryGetProperty("reset", out var reset);
            hasFields = body.TryGetProperty("fields", out var fields);
            if (hasReset && hasFields)
            {
                error = "send fields or reset, not both";
                return false;
            }

            if (hasReset && !TryReset(reset, next, out error))
                return false;
            if (hasFields && !TryFields(fields, next, out error))
                return false;
        }

        if (!hasReset && !hasFields)
        {
            var ids = string.Join("|", WGTitleFields.All.Select(field => field.Id));
            error = $"expected {{\"fields\": {{\"{ids}\": {{\"size\", \"color\", \"shadow\", \"shown\"}}}}}} or {{\"reset\": true or [ids]}}";
            return false;
        }

        error = null;
        changed = next;
        return true;
    }

    private static bool TryReset(JsonElement reset, WGTitleFieldSettings next, [NotNullWhen(false)] out string? error)
    {
        error = null;
        switch (reset.ValueKind)
        {
            case JsonValueKind.True:
                next.Fields.Clear();
                return true;
            case JsonValueKind.False:
                return true;
            case JsonValueKind.Array:
                foreach (var entry in reset.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.String || !WGTitleFields.TryGet(entry.GetString()!, out var field))
                    {
                        error = $"unknown field {entry.GetRawText()}";
                        return false;
                    }

                    next.Fields.Remove(field.Id);
                }

                return true;
            default:
                error = "reset must be true or a list of field ids";
                return false;
        }
    }

    private static bool TryFields(JsonElement fields, WGTitleFieldSettings next, [NotNullWhen(false)] out string? error)
    {
        error = null;
        if (fields.ValueKind != JsonValueKind.Object)
        {
            error = "fields must be an object keyed by field id";
            return false;
        }

        foreach (var entry in fields.EnumerateObject())
        {
            if (!WGTitleFields.TryGet(entry.Name, out var field))
            {
                error = $"unknown field \"{entry.Name}\"";
                return false;
            }

            if (entry.Value.ValueKind != JsonValueKind.Object)
            {
                error = $"{field.Id} must be an object";
                return false;
            }

            var style = next.Get(field.Id).Clone();
            foreach (var property in entry.Value.EnumerateObject())
            {
                var value = property.Value;
                var unset = value.ValueKind == JsonValueKind.Null;
                switch (property.Name)
                {
                    case "size" when unset:
                        style.Size = null;
                        break;
                    case "size" when value.ValueKind == JsonValueKind.Number:
                        style.Size = (int) Math.Round(Math.Clamp(value.GetDouble(), WGTitleFields.SizeMin, WGTitleFields.SizeMax));
                        break;
                    case "color" when unset:
                        style.Color = null;
                        break;
                    case "color" when value.ValueKind == JsonValueKind.String && WGTitleFields.TryColor(value.GetString()!, out var color):
                        style.Color = color;
                        break;
                    case "color":
                        error = $"{field.Id}.color must be \"#rrggbb\" or null";
                        return false;
                    case "shadow" when unset:
                        style.Shadow = null;
                        break;
                    case "shadow" when value.ValueKind == JsonValueKind.Number:
                        style.Shadow = (float) Math.Clamp(value.GetDouble(), 0d, 1d);
                        break;
                    case "shown" when unset || value.ValueKind == JsonValueKind.True:
                        style.Shown = true;
                        break;
                    case "shown" when value.ValueKind == JsonValueKind.False:
                        style.Shown = false;
                        break;
                    case "size" or "shadow" or "shown":
                        error = $"{field.Id}.{property.Name} has the wrong kind of value";
                        return false;
                }
            }

            next.Fields[field.Id] = style;
        }

        return true;
    }

    /// <summary>The answer to a POST: the GET body, with "saved": false when the values hold only until the next restart.</summary>
    private FieldsState PostState()
    {
        var state = State();
        if (!_saved)
            state.Saved = false;
        return state;
    }

    private FieldsState State()
    {
        return new FieldsState
        {
            Fields = WGTitleFields.All.Select(field =>
            {
                var style = _settings.Get(field.Id);
                return new FieldState
                {
                    Id = field.Id,
                    SizeMin = WGTitleFields.SizeMin,
                    SizeMax = WGTitleFields.SizeMax,
                    DefaultSize = field.DefaultSize,
                    DefaultShadow = field.DefaultShadow,
                    HasShadow = field.HasShadow,
                    Size = style.Size,
                    Color = style.Color,
                    Shadow = style.Shadow,
                    Shown = style.Shown,
                };
            }).ToList(),
        };
    }

    /// <summary>Writes the values out; false, with the error logged, when they couldn't be written.</summary>
    private bool Save()
    {
        try
        {
            var saved = new SavedBody
            {
                Fields = _settings.Fields.ToDictionary(pair => pair.Key, pair => new SavedField
                {
                    Size = pair.Value.Size,
                    Color = pair.Value.Color,
                    Shadow = pair.Value.Shadow,
                    Shown = pair.Value.Shown,
                }),
            };
            _resources.UserData.CreateDir(SavedDir);
            WGSafeFile.Write(_resources.UserData, SavedFile, JsonSerializer.Serialize(saved));
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Could not write {SavedFile}, so the last saved title screen fields come back at the next restart: {e.Message}");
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
            if (JsonSerializer.Deserialize<SavedBody>(data.ReadAllText(file)) is not { Fields: { } fields })
                return;

            var settings = new WGTitleFieldSettings();
            foreach (var (id, field) in fields)
            {
                if (field == null)
                    continue;

                settings.Fields[id] = new WGTitleFieldStyle
                {
                    Size = field.Size,
                    Color = field.Color,
                    Shadow = field.Shadow,
                    Shown = field.Shown,
                };
            }

            Apply(settings, save: false);
        }
        catch (Exception e)
        {
            Log.Error($"Could not read {SavedFile}, so the title screen's fields use their defaults: {e.Message}");
        }
    }

    private sealed class SavedBody
    {
        [JsonPropertyName("fields")] public Dictionary<string, SavedField>? Fields { get; set; }
    }

    private sealed class SavedField
    {
        [JsonPropertyName("size")] public int? Size { get; set; }
        [JsonPropertyName("color")] public string? Color { get; set; }
        [JsonPropertyName("shadow")] public float? Shadow { get; set; }
        [JsonPropertyName("shown")] public bool Shown { get; set; } = true;
    }

    private sealed class FieldsState
    {
        [JsonPropertyName("fields")] public List<FieldState> Fields { get; set; } = new();

        [JsonPropertyName("saved"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Saved { get; set; }
    }

    private sealed class FieldState
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("sizeMin")] public int SizeMin { get; set; }
        [JsonPropertyName("sizeMax")] public int SizeMax { get; set; }
        [JsonPropertyName("defaultSize")] public int? DefaultSize { get; set; }
        [JsonPropertyName("defaultShadow")] public float? DefaultShadow { get; set; }
        [JsonPropertyName("hasShadow")] public bool HasShadow { get; set; }
        [JsonPropertyName("size")] public int? Size { get; set; }
        [JsonPropertyName("color")] public string? Color { get; set; }
        [JsonPropertyName("shadow")] public float? Shadow { get; set; }
        [JsonPropertyName("shown")] public bool Shown { get; set; }
    }

    private sealed class ErrorBody
    {
        [JsonPropertyName("error")] public string Error { get; set; } = "";
    }
}
