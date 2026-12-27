using System.Linq;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.Verbs;

namespace Content.Server._WG.PlayerPanel.Sections;

/// <summary>
/// Every staff verb and smite the viewer may use on the player's body, by name. It asks the verb system for them, as
/// the right-click menu does, so a new verb is in the list without a line here.
/// </summary>
public sealed partial class WGToolsSection : WGPlayerPanelSection
{
    [Dependency] private SharedVerbSystem _verbs = default!;

    public const string Use = "Use";

    private static readonly List<Type> Types = new() { typeof(Verb) };

    public override string Id => WGPlayerPanelIds.Tools;
    public override LocId Name => "wg-player-panel-section-tools";
    public override string Icon => "toolbox";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 1000;

    /// <summary>Asking every system for its verbs is too much for every two seconds.</summary>
    public override bool Refreshes => false;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        // Each verb checks its own flag when it is listed, and the timeline hears of it from the verb system.
        new(Use, "wg-player-panel-use-tool", AdminFlags.Admin) { Quiet = true },
    };

    public override WGPlayerPanelData GetData(WGPlayerPanelRequest request, object? loaded)
    {
        var data = new WGPlayerPanelToolsData();
        if (request.Viewer.AttachedEntity is not { } viewer)
        {
            data.NoBody = true;
            return data;
        }

        foreach (var (key, verb) in ListTools(viewer, request.Body))
        {
            data.Tools.Add(new WGPlayerPanelTool
            {
                Key = key,
                Name = WGStaffVerbs.NameOf(verb),
                Group = WGStaffVerbs.CategoryOf(verb)!.Text,
                Description = verb.Message ?? string.Empty,
                Warns = WGStaffVerbs.Warns(verb),
            });
        }

        return data;
    }

    public override WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        if (action != Use || args is not WGPlayerPanelTextArgs wanted)
            return base.Run(request, action, args);

        if (request.Viewer.AttachedEntity is not { } viewer)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-body"));

        // Listed anew, so a verb the viewer lost the flag for, or that no longer fits, isn't found.
        Verb? verb = null;
        foreach (var (key, listed) in ListTools(viewer, request.Body))
        {
            if (key == wanted.Text)
                verb = listed;
        }

        if (verb == null)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-tool"));

        if (verb.Disabled)
            return WGPlayerPanelResult.Fail(verb.Message ?? Loc.GetString("wg-player-panel-result-no-tool"));

        if (WGStaffVerbs.Warns(verb) && !request.Confirmed)
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-unconfirmed"));

        var name = WGStaffVerbs.NameOf(verb);
        _verbs.ExecuteVerb(verb, viewer, request.Body);
        return WGPlayerPanelResult.Ok(Loc.GetString("wg-player-panel-result-used", ("tool", name), ("player", request.Subject.Username)), name);
    }

    /// <summary>
    /// The staff verbs on a body with their keys, by group and name. Two verbs with one name get a number, so each key
    /// means one verb.
    /// </summary>
    private List<(string Key, Verb Verb)> ListTools(EntityUid viewer, EntityUid body)
    {
        var tools = new List<(string Key, Verb Verb)>();
        var used = new Dictionary<string, int>();
        var staff = _verbs.GetLocalVerbs(body, viewer, Types, true)
            .Where(verb => WGStaffVerbs.CategoryOf(verb) != null)
            .OrderBy(verb => Array.IndexOf(WGStaffVerbs.Categories, WGStaffVerbs.CategoryOf(verb)!))
            .ThenBy(verb => WGStaffVerbs.NameOf(verb), StringComparer.CurrentCultureIgnoreCase);

        foreach (var verb in staff)
        {
            var key = $"{WGStaffVerbs.CategoryOf(verb)!.Text}/{verb.Text}";
            var count = used.GetValueOrDefault(key) + 1;
            used[key] = count;
            tools.Add((count == 1 ? key : $"{key}#{count}", verb));
        }

        return tools;
    }
}
