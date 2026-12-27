# PlayerPanel

Staff's window for one player at a time. The player list is on the left, with search, filters, pinned and recent players.
The header shows the player as they look now, wherever they are. The tabs under it are Overview, This Round, Record and
Tools, and other modules add theirs. The Quick Actions stand at the right edge on every tab. It opens with `playerpanel [player] [tab]`, from the ticket panel,
and from the first entry of the right-click menu on a player's body or ghost, in the place of View Variables. It works for
players who disconnected and for bodies whose player has left: the account of the mind decides whose panel it is.

Entry points: `WGPlayerPanelSystem` (`Open`, `TryOpen`, `Run`, `Refresh`, `Subject`) is the frame, `WGPlayerPanelSection` and
the client's `WGPlayerPanelSectionControl` are the two halves of a section, and `WGPlayerPanelHistorySystem` keeps the
timeline and the handover notes.

## Adding a section

A section is one class on the server and one on the client, linked by their id. Both are found by themselves, so a new one
goes into its own module's folder and no file of the panel changes. The frame does the rest: it checks the flags on every
request, asks for a second press where there is a warning, writes the admin log and the player's timeline, shows the result,
greys the buttons, and sends the section again when something changed.

This is a whole one: a tab that shows somebody's thirst and lets staff set it.

`Content.Shared/_WG/Thirsty/WGThirstPanelData.cs`

```cs
using Content.Shared._WG.PlayerPanel;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Thirsty;

[Serializable, NetSerializable]
public sealed class WGThirstPanelData(float thirst) : WGPlayerPanelData
{
    public readonly float Thirst = thirst;
}
```

`Content.Server/_WG/Thirsty/WGThirstSection.cs`

```cs
using Content.Server._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.Thirsty;
using Content.Shared.Administration;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;

namespace Content.Server._WG.Thirsty;

public sealed partial class WGThirstSection : WGPlayerPanelSection
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private ThirstSystem _thirst = default!;

    public override string Id => "Thirst";
    public override LocId Name => "wg-thirst-section";
    public override string Icon => "droplet";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 450;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new("Quench", "wg-thirst-quench", AdminFlags.Admin),
        new("Parch", "wg-thirst-parch", AdminFlags.Fun) { Warning = "wg-thirst-parch-warning" },
    };

    // A cyborg has no thirst, so it gets no such tab.
    public override bool Applies(WGPlayerPanelSubject subject)
    {
        return _entMan.HasComponent<ThirstComponent>(subject.Body);
    }

    public override WGPlayerPanelData GetData(WGPlayerPanelRequest request, object? loaded)
    {
        return new WGThirstPanelData(_entMan.GetComponent<ThirstComponent>(request.Body).CurrentThirst);
    }

    public override WGPlayerPanelResult Run(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        var thirst = _entMan.GetComponent<ThirstComponent>(request.Body);
        var old = thirst.CurrentThirst;
        var now = action == "Quench" ? 600f : 0f;
        _thirst.SetThirst(request.Body, thirst, now);
        return WGPlayerPanelResult.Ok(Loc.GetString("wg-thirst-set"), $"thirst from {old} to {now}");
    }
}
```

`Content.Client/_WG/Thirsty/WGThirstControl.cs`

```cs
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.Thirsty;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Thirsty;

public sealed class WGThirstControl : WGPlayerPanelSectionControl
{
    private readonly Label _thirst = new();

    public override string Id => "Thirst";

    protected override void Build()
    {
        var block = Block(Loc.GetString("wg-thirst-section"), ActionButton("Quench", "droplet"), ActionButton("Parch", "sun"));
        block.AddChild(_thirst);
        AddChild(block);
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is WGThirstPanelData thirst)
            _thirst.Text = Loc.GetString("wg-thirst-value", ("thirst", (int) thirst.Thirst));
    }
}
```

`Resources/Locale/en-US/_WG/Thirsty/thirst-panel.ftl`

```ftl
wg-thirst-section = Thirst
wg-thirst-value = Thirst: { $thirst }
wg-thirst-quench = Quench
wg-thirst-parch = Parch
wg-thirst-parch-warning = They are dying of thirst at once.
wg-thirst-set = Thirst set.
```

`PlayerPanelSectionsTest` fails if a section has no name, no flag or no client side, so there is nothing to add there.

### What a section can say

- `Works`: what has to be open. `Round` is a body in the round and the default, `Saved` is a saved character, `Account` is the
  account alone. They can be combined. `request.Subject.Slot` tells a saved character from the round. A section that doesn't
  fit stays in the list and says what is missing.
- `Allows`: a rule for who may see and use it that flags alone can't say, such as who may answer this player's ahelp.
- `Tab`: the section whose tab it stands in. Its own id makes it a tab. `WGAssistSection` stands in Tools and
  `WGBankLedgerSection` in Record. `Header` puts it under the Quick Actions, where the pinned tools are; that is never a tab.
- `Order`: lower comes first. Overview is 100, This Round 150, Record 900, Tools 1000.
- `Load`: the slow part, such as the database. It runs when the tab is opened and after an action, and `GetData` gets its
  result every time. Read the game in `GetData`, not after an `await`. Return times from `Load` and compare them with
  `request.Now` in `GetData`, so a ban that runs out while the panel is open stops showing as running.
- `Refreshes`: a shown section is built again every two seconds and sent if it changed. Turn that off for one that is costly
  to build; it is still loaded again when the viewer or the player changes body. One that fails is tried again three times. Another system can call `WGPlayerPanelSystem.Refresh(user, id)` when it knows better.
- An action's `Or` holds flags that are enough by themselves, `Works` narrows it down, and `Quiet` keeps one that only opens
  something off the timeline. Text or numbers come in a class derived from `WGPlayerPanelArgs`; treat them as untrusted.
- An action that waits asks `WGPlayerPanelSystem.StillAllowed` after the `await`, before it changes or returns anything.
- An action that throws is logged as uncertain, since it may have saved something before.
- On the client, `ActionButton` with `section:` is a button for another section's action, with that action's rights.
- What stands on the page is made of `Block` (a heading with its buttons on the same line), `Lines` with `Line` (names in one
  column), `Buttons`, `Text`, `Note` and `Small`. `Wide` says whether there is room for two columns, and `WidthChanged` when
  that changes. Sizes are in `WGPlayerPanelSizes`, fonts and colors in `StyleWolfgate.PlayerPanel.cs`.
- When another player is opened, the section keeps what it shows, dimmed, until the new data is in. `SubjectChanged` only
  empties what was typed. In `Show`, leave rows alone that say the same as before.
- A result's `Data` goes to `Show` of the viewer who asked, for something too costly to load with the tab.
- `request.Confirmed` is for warnings the section works out itself, as Tools does for each verb.

A section has one instance for all viewers and all players. Keep nothing about them in its fields.

## Sections of this module

- **Header and Quick Actions** (`Header`): the state, job, company, place, ping, time connected and time since the last
  input, in the band over the tabs. Go To, Follow and Inspect, then AHelp, Bring, Freeze and Second Chance, in a column at
  the right edge that never moves. The tools the staff member pinned scroll under them (`wg.player_panel.favorites`, on
  their own machine); one that warns asks first there too. Inspect opens View Variables.
- **Overview:** what is wrong first (injuries, open ticket, handover note, running bans, notes of the last two weeks,
  disconnected), then the account and the character, notes and bans with their buttons, and the two full heals. Shared
  connections are only counted, and no address reaches a client.
- **This Round** (`Round`): the timeline, newest first, and the newest 50 log entries of the current round, which load on a
  button (Load Latest) from the database. Open Full Search has the earlier rounds. The timeline runs on round time and the
  log entries on the clock.
- **Record:** the handover note, the last notes, bans and role bans, Kick, whitelists and playtime. Notes and bans are
  written in the windows they have always been written in. A part that needs a flag the viewer doesn't have says so.
- **Tools:** every verb of the staff's categories the viewer may use on the body, by name, the pinned ones first. The list
  comes from the verb system, so a new verb is in it at once. Smites, antagonist verbs, those in `WGStaffVerbs.Harmful` and
  verbs that ask in the right-click menu ask here, and the server refuses them unconfirmed.

Opened without a player, the panel has the keyboard in the list's search. Opened for one it leaves the keyboard alone, and
a click or Ctrl+F goes to the search. There the arrow keys move through the players, Enter opens one and Escape empties the field. Below 1100
pixels the list narrows, below 1040 the Quick Actions become icons, and below 880 the tabs do.

## Second Chance and Rejuvenate

Both end in `RejuvenateSystem.PerformRejuvenate`. Second Chance asks the player first and puts them back in the body;
Rejuvenate heals the body as it stands. `WolfmedFullHealTest` has a test for each state that must be gone afterwards. Heals in the game, such as a shrine, the Choir or a Coda bed, leave the
stomach, an open surgery and stuck items alone (`RejuvenateEvent.WGStaff` is off for them).

Three things stay as they are. A lost augment comes back as the natural limb or organ. A synth that switched itself to low
power, or isolated a limb, stays that way, since that is the player's choice. An IV line, a ventilator and a splint
item are things outside the body.

## How it stays cheap

- The list is read once every three seconds for all open panels together, and only while one is open. Rows that changed are
  sent. Each player's ship is compared with their last one every five seconds, for the timeline.
- The picture in the header is the real body. While a panel shows somebody, the server sends that one body, with what it
  wears and carries, to that one viewer (a PVS session override), plus the grid it stands on if the viewer doesn't have it.
  For a player on a planet that grid is the planet's surface, which costs as much as going there once.
- Database queries run when a tab opens, at the same time, and the viewer's flags are checked again when the answers are in.

## Persistence

Rollback: nothing to do. The timeline and the handover notes live in memory and end with the round. The favorites are a
setting on the staff member's own machine.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/PlayerPanel/AfkManager.WGIdleTime.cs`](AfkManager.WGIdleTime.cs)
- [`Content.Server/_WG/PlayerPanel/JobWhitelistManager.WGGlobal.cs`](JobWhitelistManager.WGGlobal.cs)
- [`Content.Server/_WG/PlayerPanel/Sections/WGHeaderSection.cs`](Sections/WGHeaderSection.cs)
- [`Content.Server/_WG/PlayerPanel/Sections/WGOverviewSection.cs`](Sections/WGOverviewSection.cs)
- [`Content.Server/_WG/PlayerPanel/Sections/WGRecordSection.cs`](Sections/WGRecordSection.cs)
- [`Content.Server/_WG/PlayerPanel/Sections/WGRoundSection.cs`](Sections/WGRoundSection.cs)
- [`Content.Server/_WG/PlayerPanel/Sections/WGToolsSection.cs`](Sections/WGToolsSection.cs)
- [`Content.Server/_WG/PlayerPanel/WGLogAccount.cs`](WGLogAccount.cs)
- [`Content.Server/_WG/PlayerPanel/WGPlayerPanelEui.cs`](WGPlayerPanelEui.cs)
- [`Content.Server/_WG/PlayerPanel/WGPlayerPanelHistorySystem.cs`](WGPlayerPanelHistorySystem.cs)
- [`Content.Server/_WG/PlayerPanel/WGPlayerPanelSection.cs`](WGPlayerPanelSection.cs)
- [`Content.Server/_WG/PlayerPanel/WGPlayerPanelSystem.Bodies.cs`](WGPlayerPanelSystem.Bodies.cs)
- [`Content.Server/_WG/PlayerPanel/WGPlayerPanelSystem.cs`](WGPlayerPanelSystem.cs)
- [`Content.Server/_WG/PlayerPanel/WGPlayerPanelSystem.Roster.cs`](WGPlayerPanelSystem.Roster.cs)
- [`Content.Server/_WG/PlayerPanel/WGStaffVerbs.cs`](WGStaffVerbs.cs)

### Shared

- [`Content.Shared/_WG/PlayerPanel/WGPlayerPanelCVars.cs`](../../../Content.Shared/_WG/PlayerPanel/WGPlayerPanelCVars.cs)
- [`Content.Shared/_WG/PlayerPanel/WGPlayerPanelEvents.cs`](../../../Content.Shared/_WG/PlayerPanel/WGPlayerPanelEvents.cs)
- [`Content.Shared/_WG/PlayerPanel/WGPlayerPanelMessages.cs`](../../../Content.Shared/_WG/PlayerPanel/WGPlayerPanelMessages.cs)
- [`Content.Shared/_WG/PlayerPanel/WGPlayerPanelSections.cs`](../../../Content.Shared/_WG/PlayerPanel/WGPlayerPanelSections.cs)

### Client

- [`Content.Client/_WG/PlayerPanel/Sections/WGHeaderControl.cs`](../../../Content.Client/_WG/PlayerPanel/Sections/WGHeaderControl.cs)
- [`Content.Client/_WG/PlayerPanel/Sections/WGOverviewControl.cs`](../../../Content.Client/_WG/PlayerPanel/Sections/WGOverviewControl.cs)
- [`Content.Client/_WG/PlayerPanel/Sections/WGRecordControl.cs`](../../../Content.Client/_WG/PlayerPanel/Sections/WGRecordControl.cs)
- [`Content.Client/_WG/PlayerPanel/Sections/WGRoundControl.cs`](../../../Content.Client/_WG/PlayerPanel/Sections/WGRoundControl.cs)
- [`Content.Client/_WG/PlayerPanel/Sections/WGToolsControl.cs`](../../../Content.Client/_WG/PlayerPanel/Sections/WGToolsControl.cs)
- [`Content.Client/_WG/PlayerPanel/StyleWolfgate.PlayerPanel.cs`](../../../Content.Client/_WG/PlayerPanel/StyleWolfgate.PlayerPanel.cs)
- [`Content.Client/_WG/PlayerPanel/WGPlayerPanelClientSystem.cs`](../../../Content.Client/_WG/PlayerPanel/WGPlayerPanelClientSystem.cs)
- [`Content.Client/_WG/PlayerPanel/WGPlayerPanelContainers.cs`](../../../Content.Client/_WG/PlayerPanel/WGPlayerPanelContainers.cs)
- [`Content.Client/_WG/PlayerPanel/WGPlayerPanelEui.cs`](../../../Content.Client/_WG/PlayerPanel/WGPlayerPanelEui.cs)
- [`Content.Client/_WG/PlayerPanel/WGPlayerPanelList.cs`](../../../Content.Client/_WG/PlayerPanel/WGPlayerPanelList.cs)
- [`Content.Client/_WG/PlayerPanel/WGPlayerPanelParts.cs`](../../../Content.Client/_WG/PlayerPanel/WGPlayerPanelParts.cs)
- [`Content.Client/_WG/PlayerPanel/WGPlayerPanelSectionControl.cs`](../../../Content.Client/_WG/PlayerPanel/WGPlayerPanelSectionControl.cs)
- [`Content.Client/_WG/PlayerPanel/WGPlayerPanelSizes.cs`](../../../Content.Client/_WG/PlayerPanel/WGPlayerPanelSizes.cs)
- [`Content.Client/_WG/PlayerPanel/WGPlayerPanelWindow.cs`](../../../Content.Client/_WG/PlayerPanel/WGPlayerPanelWindow.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/PlayerPanel/PlayerPanelLayoutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlayerPanel/PlayerPanelLayoutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/PlayerPanel/PlayerPanelSectionsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlayerPanel/PlayerPanelSectionsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/PlayerPanel/PlayerPanelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/PlayerPanel/PlayerPanelTest.cs)

### Unit tests

- [`Content.Tests/_WG/PlayerPanel/GlobalWhitelistOrderTest.cs`](../../../Content.Tests/_WG/PlayerPanel/GlobalWhitelistOrderTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/PlayerPanel/player-panel.ftl`](../../../Resources/Locale/en-US/_WG/PlayerPanel/player-panel.ftl)

## Non-modular edits

- [`Content.Client/Administration/Systems/AdminVerbSystem.cs`](../../../Content.Client/Administration/Systems/AdminVerbSystem.cs): a player's body or ghost offers the Player Panel in the first place, which has Inspect in its header
- [`Content.Server/Administration/Commands/PlayerPanelCommand.cs`](../../Administration/Commands/PlayerPanelCommand.cs)
  - the module's panel in place of the old one
  - without a player it opens on the search
  - a second argument names the tab
  - opens the module's panel, or turns the one that is open to this player
  - the tabs, by the id of their section
- [`Content.Server/Administration/Logs/AdminLogManager.Json.cs`](../../Administration/Logs/AdminLogManager.Json.cs): a log can name an account that isn't connected
- [`Content.Server/Administration/Systems/AdminVerbSystem.cs`](../../Administration/Systems/AdminVerbSystem.cs): the client's AdminVerbSystem offers the panel, on empty bodies as well
- [`Content.Server/Administration/Systems/AdminVerbSystem.Tools.cs`](../../Administration/Systems/AdminVerbSystem.Tools.cs): the tanks of the one it is used on, not of the staff member
- [`Content.Server/Afk/AfkManager.cs`](../../Afk/AfkManager.cs): the module adds the idle time
- [`Content.Server/Players/JobWhitelist/JobWhitelistManager.cs`](../../Players/JobWhitelist/JobWhitelistManager.cs): one change at a time for each player
- [`Content.Server/Verbs/VerbSystem.cs`](../../Verbs/VerbSystem.cs): what staff do to a player goes on the player's timeline; before the verb, as Control Mob moves both of them
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): what staff do in the Player Panel

<!-- WOLFGATE-GENERATED END -->
