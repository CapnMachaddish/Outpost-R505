using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden.Events;
using Content.Server._WG.Wolfden.Homes;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared._WG.WolfWeather;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Panel;

/// <summary>How an action went.</summary>
/// <param name="Text">The line the viewer reads.</param>
/// <param name="Log">What the admin log says of it, or null if nothing was changed.</param>
public sealed record WGDenPanelAnswer(bool Done, string Text, string? Log = null)
{
    public LogImpact Impact { get; init; } = LogImpact.High;

    /// <summary>The plan the viewer asked for.</summary>
    public WGDenPanelPlanMessage? Plan { get; init; }
}

/// <summary>What the panels do. The functions are the ones the staff's boards and commands use.</summary>
public sealed partial class WGDenPanelSystem
{
    /// <summary>How far from the middle of a zone a free place is looked for, in tiles.</summary>
    private const int FarthestPlace = 24;

    /// <summary>
    /// Does what a viewer wants done, if they may and it can be done. Everything in the wish is whatever their client sent.
    /// </summary>
    public async Task<WGDenPanelAnswer> Run(ICommonSession admin, WGDenPanelWish wish)
    {
        WGShard? shard = null;
        var gone = wish.Zone is { } id && (!_shards.TryGetShard(id, out shard) || shard.Goal == WGShardGoal.Gone);
        if (!Enum.IsDefined(wish.Action))
            return Fail("wg-den-panel-unknown");
        if (!WGDenPanelPermissions.Allowed(Flags(admin), wish.Action, shard != null && shard == _den.HubZone))
            return Fail("wg-den-panel-no-permission");
        if (!Enabled)
            return Fail("wg-den-panel-off");
        if (!wish.Confirmed && WGDenPanelPermissions.Warns(wish.Action, wish.Home))
            return Fail("wg-den-panel-unconfirmed");
        if (gone)
            return Fail("wg-den-panel-gone");

        // Read before the action, which may leave nothing to name.
        var about = shard == null ? "" : $" on {_homes.NameOf(shard)} ({shard})";
        var text = (wish.Text ?? "").Trim();
        if (text.Length > WGDenLimits.LongestText || !float.IsFinite(wish.Minutes) || !float.IsFinite(wish.Strength))
            return Fail("wg-den-panel-bad-value");

        ICommonSession? player = null;
        WGDenPanelAnswer answer;
        switch (wish.Action)
        {
            case WGDenPanelAction.PreviewHub:
                answer = await Preview(wish);
                break;
            case WGDenPanelAction.BuildHub or WGDenPanelAction.Stir or WGDenPanelAction.Calm:
                answer = ForHub(wish, text);
                break;
            case WGDenPanelAction.BeginEvent or WGDenPanelAction.ForgetEvent or WGDenPanelAction.Say or WGDenPanelAction.SetWeather:
                answer = ForEvents(shard, wish, text);
                break;
            case WGDenPanelAction.ToHub or WGDenPanelAction.ToHome or WGDenPanelAction.ToPlayer or WGDenPanelAction.MakeHome:
                if (!_players.TryGetSessionById(new NetUserId(wish.Who), out player))
                    return Fail("wg-den-panel-player-gone");

                answer = ForPlayer(player, wish.Action, text);
                break;
            case WGDenPanelAction.FillShelves or WGDenPanelAction.BuyAgain:
                answer = ForShop(wish);
                break;
            default:
                answer = shard == null ? Fail("wg-den-panel-gone") : ForZone(admin, shard, wish, text);
                break;
        }

        if (!answer.Done || answer.Log == null)
            return answer;

        if (player != null)
            _adminLog.Add(LogType.AdminCommands, answer.Impact, $"{admin:actor} used the Wolfden panel on {player:subject}: {answer.Log}");
        else
            _adminLog.Add(LogType.AdminCommands, answer.Impact, $"{admin:actor} used the Wolfden panel{about}: {answer.Log}");
        return answer;
    }

    private WGDenPanelAnswer Fail(LocId why, params (string, object)[] args) => new(false, Loc.GetString(why, args));

    private WGDenPanelAnswer Ok(string log, LocId text, params (string, object)[] args) => new(true, Loc.GetString(text, args), log);

    #region A zone

    private WGDenPanelAnswer ForZone(ICommonSession admin, WGShard shard, WGDenPanelWish wish, string text)
    {
        switch (wish.Action)
        {
            case WGDenPanelAction.Jump:
                return Jump(admin, shard);
            case WGDenPanelAction.Wake:
                if (shard.State != WGShardState.Stored)
                    return Fail("wg-den-panel-not-asleep");

                _shards.Wake(shard);
                return Ok("woke it", "wg-den-panel-woken");
            case WGDenPanelAction.Sleep:
                return _shards.Store(shard) ? Ok("put it to sleep", "wg-den-panel-sleeps") : Fail("wg-den-panel-sleep-refused");
            case WGDenPanelAction.Save:
                return _shards.Blink(shard) ? Ok("had it saved", "wg-den-panel-saves") : Fail("wg-den-panel-save-refused");
            case WGDenPanelAction.Empty:
                if (shard == _den.HubZone || !_shards.IsOpen(shard) || _den.HubMap == null)
                    return Fail("wg-den-panel-empty-refused");

                var (gone, left) = _homes.BringAllToHub(shard);
                return gone > 0 || left == 0
                    ? Ok($"took {gone} people there to the hub, {left} could not go", "wg-den-panel-emptied", ("count", gone), ("left", left))
                    : Fail("wg-den-board-not-now");
            case WGDenPanelAction.Rewind:
                var was = shard.File;
                return text.Length > 0 && text != was && _shards.Rewind(shard, text)
                    ? Ok($"put it back from {was} to {text}", "wg-den-panel-rewound", ("file", text))
                    : Fail("wg-den-panel-rewind-refused");
            case WGDenPanelAction.Delete:
                return Delete(shard);
            case WGDenPanelAction.ForOwner:
                return ForOwner(shard, wish, text);
            case WGDenPanelAction.GiveAway:
                _homes.TryGetHome(shard, out var home);
                return text.Length > 0 && _homes.GiveAway(shard, text)
                    ? Ok($"gave it from {home?.OwnerName} ({home?.Owner}) to {text}", "wg-den-panel-given", ("player", text))
                    : Fail("wg-den-board-give-refused");
            case WGDenPanelAction.NewLand:
                return _homes.DueNow(shard) ? Ok("had new land made the next time somebody comes home", "wg-den-panel-new-land-due") : Fail("wg-den-panel-new-land-refused");
            case WGDenPanelAction.EndEvents:
                var ended = _events.EndIn(shard);
                return ended > 0 ? Ok($"ended the events there, {ended} things go", "wg-den-panel-ended", ("count", ended)) : Fail("wg-den-panel-nothing-to-end");
            default:
                return Fail("wg-den-panel-unknown");
        }
    }

    /// <summary>A zone is deleted with nobody in it, asleep or not. The hub isn't; another is built in its place.</summary>
    private WGDenPanelAnswer Delete(WGShard shard)
    {
        if (shard == _den.HubZone || shard == _den.NextHubZone)
            return Fail("wg-den-panel-delete-hub");

        var what = _homes.TryGetHome(shard, out var home) ? $"deleted it, the home of {home.OwnerName} ({home.Owner})" : "deleted it";
        if (home != null)
            return _homes.Remove(shard) ? Ok(what, "wg-den-panel-deleted") : Fail("wg-den-board-delete-refused");
        if (_shards.CountPeople(shard) > 0)
            return Fail("wg-den-board-delete-refused");

        _shards.Delete(shard);
        return Ok(what, "wg-den-panel-deleted");
    }

    private WGDenPanelAnswer ForOwner(WGShard shard, WGDenPanelWish wish, string text)
    {
        if (wish.Home is not (WGDenHomeAction.Rename or WGDenHomeAction.Door or WGDenHomeAction.NewCode or WGDenHomeAction.Invite or WGDenHomeAction.Accept
                or WGDenHomeAction.Refuse or WGDenHomeAction.Remove or WGDenHomeAction.Rank)
            || wish.Number is < 0 or > byte.MaxValue)
            return Fail("wg-den-panel-unknown");
        if (!_homes.TryGetHome(shard, out var old) || !_homes.ChangeForOwner(shard, new WGDenHomesMessage(wish.Home, shard.Id, wish.Who, text, (byte) wish.Number))
                                                   || !_homes.TryGetHome(shard, out var now))
            return Fail("wg-den-panel-home-refused");

        var who = old.Members.GetValueOrDefault(wish.Who)?.Name ?? old.Asked.GetValueOrDefault(wish.Who) ?? old.Invited.GetValueOrDefault(wish.Who) ?? text;
        var what = wish.Home switch
        {
            WGDenHomeAction.Rename => $"renamed it from '{old.Name}' to '{now.Name}'",
            WGDenHomeAction.Door => $"set its door from {old.Door} to {now.Door}",
            WGDenHomeAction.NewCode => "gave it a new code",
            WGDenHomeAction.Invite => $"invited {who}",
            WGDenHomeAction.Accept => $"let {who} live there",
            WGDenHomeAction.Refuse => $"refused {who}, who wanted to live there",
            WGDenHomeAction.Rank => $"made {who} a {(WGDenRank) wish.Number} there",
            _ => $"sent {who} away from it",
        };
        return Ok(what, "wg-den-panel-home-changed");
    }

    /// <summary>Puts the admin into a zone: on the road in the hub, by the fire at a home, and near the middle anywhere else.</summary>
    private WGDenPanelAnswer Jump(ICommonSession admin, WGShard shard)
    {
        if (admin.AttachedEntity is not { Valid: true } body)
            return Fail("wg-den-panel-no-own-body");
        if (shard.State != WGShardState.Awake || shard.Map is not { } map || TerminatingOrDeleted(map))
            return Fail("wg-den-panel-not-awake");

        if (shard != _den.HubZone)
            _transform.SetCoordinates(body, PlaceIn(shard, map, HasComp<GhostComponent>(body)));
        else if (!_den.Arrive(body))
            return Fail("cmd-wgden-no-hub");

        return Ok("jumped there", "wg-den-panel-jumped", ("zone", _homes.NameOf(shard))) with { Impact = LogImpact.Low };
    }

    private EntityCoordinates PlaceIn(WGShard shard, EntityUid map, bool anywhere)
    {
        var middle = shard.Kind == WGDenHomeSystem.HomeKind ? WGDenHomeSystem.Arrival : new Vector2(0.5f, 0.5f);
        if (anywhere)
            return new EntityCoordinates(map, middle);

        var from = new Vector2i((int) MathF.Floor(middle.X), (int) MathF.Floor(middle.Y));
        for (var reach = 0; reach <= FarthestPlace; reach++)
        for (var x = -reach; x <= reach; x++)
        for (var y = -reach; y <= reach; y++)
        {
            var tile = from + new Vector2i(x, y);
            if (Math.Max(Math.Abs(x), Math.Abs(y)) == reach && !_turf.IsTileBlocked(map, tile, CollisionGroup.MobMask))
                return new EntityCoordinates(map, tile + new Vector2(0.5f, 0.5f));
        }

        return new EntityCoordinates(map, middle);
    }

    #endregion

    #region The hub

    private WGDenPanelAnswer ForHub(WGDenPanelWish wish, string text)
    {
        switch (wish.Action)
        {
            case WGDenPanelAction.BuildHub:
                if (!TryForm(wish, out var form, out var folk) || !_den.Renew(form, folk, wish.Number) || _den.Building is not { } next)
                    return Fail("cmd-wgden-refused");

                return Ok($"is having the hub replaced by {next}", "wg-den-board-renewing", ("hub", _den.HubName(next)));
            case WGDenPanelAction.Stir:
                if (text.Length == 0 || wish.Strength is < (float) WGDenLimits.LeastStir or > (float) WGDenLimits.MostStir || wish.Minutes is < 0 or > WGDenLimits.LongestStir)
                    return Fail("wg-den-panel-bad-value");

                _den.Stir(text, wish.Strength, wish.Minutes > 0 ? TimeSpan.FromMinutes(wish.Minutes) : null);
                return Ok($"gave the hub's stone a reason to stir: {text}, strength {wish.Strength:0.##}, for {(wish.Minutes > 0 ? $"{wish.Minutes:0.#}" : "any number of")} minutes", "wg-den-board-stirred");
            default:
                return _den.Calm(text) ? Ok($"took away why the hub's stone stirs: {text}", "wg-den-board-calmed") : Fail("wg-den-panel-no-cause");
        }
    }

    /// <summary>What was picked for a hub. Nothing at all leaves it to the number. False if that can't be.</summary>
    private static bool TryForm(WGDenPanelWish wish, out ProtoId<WGHubFormPrototype>? form, out WGHubFolk? folk)
    {
        form = string.IsNullOrEmpty(wish.Choice) ? null : wish.Choice;
        folk = null;
        if (wish.Number < 0)
            return false;
        if (string.IsNullOrEmpty(wish.Folk))
            return true;
        if (!WGDenSystem.TryParseFolk(wish.Folk, out var who))
            return false;

        folk = who;
        return true;
    }

    private async Task<WGDenPanelAnswer> Preview(WGDenPanelWish wish)
    {
        if (!TryForm(wish, out var form, out var folk) || await _den.Preview(form, folk, wish.Number) is not { } picture)
            return Fail("wg-den-panel-bad-value");

        var hub = picture.Hub;
        var colours = WGDenSystem.Squares.Select(square => new WGDenPlanColour(Loc.GetString($"wg-den-board-square-{square.Name}"), square.Colour)).ToList();
        return new WGDenPanelAnswer(true, Loc.GetString("wg-den-panel-previewed"))
        {
            Plan = new WGDenPanelPlanMessage(_den.HubName(hub), hub.Form, $"{hub.Folk}", hub.Number, picture.Width, Runs(picture.Squares), colours),
        };
    }

    /// <summary>Squares in pairs of what they are and for how many that goes on. A plan is mostly long rows of the same.</summary>
    private static byte[] Runs(byte[] squares)
    {
        var runs = new List<byte>();
        foreach (var square in squares)
        {
            if (runs.Count > 0 && runs[^2] == square && runs[^1] < byte.MaxValue)
            {
                runs[^1]++;
                continue;
            }

            runs.Add(square);
            runs.Add(1);
        }

        return runs.ToArray();
    }

    #endregion

    #region Events

    private WGDenPanelAnswer ForEvents(WGShard? shard, WGDenPanelWish wish, string text)
    {
        switch (wish.Action)
        {
            case WGDenPanelAction.BeginEvent:
                if (!_proto.TryIndex<WGDenEventPrototype>(wish.Choice ?? "", out var one) || wish.Minutes is < 0 or > WGDenLimits.LongestEvent)
                    return Fail("wg-den-panel-bad-value");

                var what = shard == null ? $"{one.ID} everywhere somebody is" : one.ID;
                if (wish.Minutes > 0)
                {
                    return _events.Plan(one, shard, TimeSpan.FromMinutes(wish.Minutes))
                        ? Ok($"planned {what} in {wish.Minutes:0.#} minutes", "wg-den-board-is-planned")
                        : Fail("wg-den-board-nowhere-to");
                }

                var begun = _events.BeginIn(one, shard);
                return begun > 0
                    ? Ok($"had {what} happen, in {begun} zones", one.Tone == WGDenTone.Dangerous ? "wg-den-board-asked" : "wg-den-board-begun", ("count", begun))
                    : Fail("wg-den-board-nowhere-to");
            case WGDenPanelAction.ForgetEvent:
                var planned = _events.Planned.FirstOrDefault(there => there.Id == wish.Who);
                return planned != null && _events.Forget(wish.Who)
                    ? Ok($"took {planned.Event.ID} off the plan, which was for {_homes.PlaceOf(planned)}", "wg-den-panel-forgotten")
                    : Fail("wg-den-panel-event-gone");
            case WGDenPanelAction.Say:
                var heard = text.Length == 0 ? 0 : _events.Zones(shard).Sum(there => _events.Say(there, text));
                return heard > 0 ? Ok($"had {heard} players there hear: {text}", "wg-den-board-said", ("count", heard)) : Fail("wg-den-board-nowhere-to");
            default:
                ProtoId<WolfWeatherPrototype>? weather = string.IsNullOrEmpty(wish.Choice) ? null : wish.Choice;
                if (weather is { } id && !_proto.HasIndex(id) || wish.Minutes is < 1 or > WGDenLimits.LongestEvent)
                    return Fail("wg-den-panel-bad-value");

                var changed = _events.SetWeather(shard, weather, TimeSpan.FromMinutes(wish.Minutes));
                return changed > 0
                    ? Ok($"set the weather in {changed} zones to {weather?.Id ?? "none"} for {wish.Minutes:0.#} minutes", "wg-den-board-weathered", ("count", changed))
                    : Fail("wg-den-board-nowhere-to");
        }
    }

    #endregion

    #region Players and shops

    /// <summary>Takes a player somewhere, or makes them a home. The Player Panel does the same by this.</summary>
    /// <param name="other">For <see cref="WGDenPanelAction.ToPlayer"/>, the name of the one they are taken to.</param>
    public WGDenPanelAnswer ForPlayer(ICommonSession player, WGDenPanelAction action, string other = "")
    {
        if (action == WGDenPanelAction.MakeHome)
        {
            if (_homes.HomeOf(player.UserId) != null)
                return Fail("wg-den-panel-has-home");

            return _homes.Settle(player.UserId) is { } made ? Ok($"made them a home, {made}", "wg-den-panel-home-made", ("player", player.Name)) : Fail("wg-den-panel-no-new-homes");
        }

        if (player.AttachedEntity is not { } body || HasComp<GhostComponent>(body))
            return Fail("wg-den-panel-no-body");

        var from = ZoneAt(body) is { } zone ? _homes.NameOf(zone) : "no zone";
        switch (action)
        {
            case WGDenPanelAction.ToHub:
                return _homes.BringToHub(body) ? Ok($"took them from {from} to the hub", "wg-den-panel-taken", ("player", player.Name)) : Fail("wg-den-board-not-now");
            case WGDenPanelAction.ToHome:
                if (_homes.HeadOf(player.UserId) is not { } home)
                    return Fail("wg-den-panel-no-home");

                return _homes.BringHome(body, player.UserId)
                    ? Ok($"took them from {from} to {_homes.NameOf(home)}", "wg-den-panel-taken", ("player", player.Name))
                    : Fail("wg-den-board-home-waits");
            case WGDenPanelAction.ToPlayer:
                if (!_players.TryGetSessionByUsername(other, out var host) || host.AttachedEntity is not { } there || there == body)
                    return Fail("wg-den-board-no-player");

                return _homes.BringTo(body, there) ? Ok($"took them from {from} to {host.Name}", "wg-den-panel-taken", ("player", player.Name)) : Fail("wg-den-board-not-now");
            default:
                return Fail("wg-den-panel-unknown");
        }
    }

    private WGDenPanelAnswer ForShop(WGDenPanelWish wish)
    {
        if (!TryGetEntity(wish.Keeper, out var uid) || _shops.Keeper(uid.Value) is not { } keeper)
            return Fail("wg-den-panel-keeper-gone");

        var name = Name(keeper);
        if (wish.Action == WGDenPanelAction.FillShelves)
        {
            _shops.Fill(keeper);
            return Ok($"filled the shelves of {_shops.NameOf(keeper)}", "wg-den-board-filled", ("name", name));
        }

        return _shops.BuyAgain(keeper)
            ? Ok($"had {_shops.NameOf(keeper)} buy everything again", "wg-den-board-is-hungry", ("name", name))
            : Fail("wg-den-panel-buys-nothing");
    }

    #endregion
}
