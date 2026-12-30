# Inspector

The staff window that shows and changes the components of any entity. It replaces the engine's View Variables window
everywhere staff used to open it: the verb on an entity, Alt+V, the Players and Objects tabs of the admin menu, the
results of a Toolshed query and the Log Investigator. `inspect <entity number>` opens it too. Typing `vv` still opens
the engine's window, as does the View Variables button in the Inspector.

Components are listed on the left, the values of the picked one on the right, the server's beside the client's. The
search covers components, fields and values, and opens the first component it finds. What the engine keeps of every
component (ticks, life stage, owner) is folded into a group at the bottom and isn't searched. Only Different leaves what isn't as the entity's prototype has it. Pinned
values stay on top. Your Changes lists what was changed from the window, with an undo for each step.

## Who may do what

`WGInspectorPermissions`: Debug or VarEdit to look, VarEdit to change. The server keeps nothing open for a window. Each
refresh and each change is a request of its own, and each one is checked. Someone without either flag gets no answer.
Putting a new item into a container also needs Spawn.

- A text that can't be read as the value's type is refused before anything is written, with the reason on the field.
  Prototypes, entities, enum names, number ranges and NaN are checked. If a setter doesn't take the value, or fails, the
  old one stays.
- Every change is in the admin log (`LogType.WGInspector`) with path, old and new value.
- `WGInspectorMembers` decides what is sent: only what View Variables shows, and never sessions, connections, addresses,
  hardware IDs, tokens, database records or the game's services. Objects are named by their type, not by their
  `ToString`. Only components of entities can be reached, so no cvar can.
- A field of a component is written through the engine's View Variables path. Systems that registered a handler for it
  (a stack's count, a singularity's level) run it.

## Limits

- Take Out isn't offered for what belongs to its holder: things without a physical body (a solution's own entity, actions,
  status effects), organs and limbs of a body, the board and parts of a machine or computer, and what is marked
  unremoveable or only stands for a held item (`IsPartOf` in `Cards/WGInspectorContainerCard.cs`).
- The client's values are read only, through `IViewVariablesManager`, since client code may not use reflection.
  Dictionaries are compared by size, and entries of dictionaries and sets have no client value.
- Fields the engine keeps in step with its own trees, contacts and grids can only be looked at: all of a transform,
  containers, fixtures, joints and user interfaces, and most of physics, maps, grids and metadata (`Guarded` in
  `WGInspectorSystem.Path.cs`). Move an entity with the teleport commands, and change containers from their card.
- Removing a component can't be undone. Put Back adds it again with the prototype's values.
- Undo is kept until the round ends, 100 steps for each member of staff. A list that changed since isn't put back.
- A change to many entities reaches at most 500, 20 in each tick, and one runs at a time for each member of staff. It is
  logged as one entry with the count and the selection, and further ones with the entities.

## Opening it from code

On the client, `WGInspectorSystem.Open(NetEntity)`, or run the command `inspect`.

## Adding a card

A card shows a component readably, with buttons that go through the system in charge. One class on the server is enough;
it is found by itself. The Inspector checks flags, writes the log and keeps the undo.

```csharp
public sealed partial class WGInspectorGateCard : WGInspectorCard
{
    public override string Component => "Gate";              // the component's registered name
    public override string Title => "wg-gate-inspector-card"; // a Fluent key

    public override void Fill(EntityUid uid, List<WGInspectorCardLine> lines)
    {
        lines.Add(new WGInspectorCardLine
        {
            Text = Loc.GetString("wg-gate-inspector-state"),
            Buttons = { Button("open", string.Empty, "wg-gate-inspector-open", "door-open") },
        });
    }

    public override WGInspectorCardOutcome Act(EntityUid uid, WGInspectorCardRequest request)
    {
        var gates = Sys<GateSystem>();
        gates.Open(uid);
        return new WGInspectorCardOutcome(true, Loc.GetString("wg-gate-inspector-opened"), "shut", "open", () => gates.Shut(uid));
    }
}
```

A button can ask for a number or a prototype first (`Input`), need another flag (`Needs`) or ask twice (`Warning`).

## Adding an editor

An editor is the control for values of a type. Two classes on the client; the first is found by itself. The server reads
the text that is submitted the way prototypes are read, so the type needs no code there.

```csharp
public sealed class WGInspectorAngleEditor : WGInspectorEditor
{
    public override int Priority => 10;                                  // over the Inspector's own
    public override bool Fits(WGInspectorRow row) => row.Type == "Angle";
    public override WGInspectorEditorControl Create() => new WGInspectorAngleControl();
}

public sealed class WGInspectorAngleControl : WGInspectorEditorControl
{
    private readonly Button _turn = new() { Text = Loc.GetString("wg-turn-inspector-reset") };

    public WGInspectorAngleControl()
    {
        _turn.OnPressed += _ => Submit("0 rad");
        AddChild(_turn);
    }

    public override void Display(WGInspectorRow row) => _turn.Disabled = !row.Editable;
}
```

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Inspector/Cards/WGInspectorBatteryCard.cs`](Cards/WGInspectorBatteryCard.cs)
- [`Content.Server/_WG/Inspector/Cards/WGInspectorContainerCard.cs`](Cards/WGInspectorContainerCard.cs)
- [`Content.Server/_WG/Inspector/Cards/WGInspectorDoorCard.cs`](Cards/WGInspectorDoorCard.cs)
- [`Content.Server/_WG/Inspector/Cards/WGInspectorSolutionCard.cs`](Cards/WGInspectorSolutionCard.cs)
- [`Content.Server/_WG/Inspector/WGInspectorCard.cs`](WGInspectorCard.cs)
- [`Content.Server/_WG/Inspector/WGInspectorMembers.cs`](WGInspectorMembers.cs)
- [`Content.Server/_WG/Inspector/WGInspectorSystem.Cards.cs`](WGInspectorSystem.Cards.cs)
- [`Content.Server/_WG/Inspector/WGInspectorSystem.Change.cs`](WGInspectorSystem.Change.cs)
- [`Content.Server/_WG/Inspector/WGInspectorSystem.cs`](WGInspectorSystem.cs)
- [`Content.Server/_WG/Inspector/WGInspectorSystem.Many.cs`](WGInspectorSystem.Many.cs)
- [`Content.Server/_WG/Inspector/WGInspectorSystem.Parse.cs`](WGInspectorSystem.Parse.cs)
- [`Content.Server/_WG/Inspector/WGInspectorSystem.Path.cs`](WGInspectorSystem.Path.cs)
- [`Content.Server/_WG/Inspector/WGInspectorSystem.Rows.cs`](WGInspectorSystem.Rows.cs)

### Shared

- [`Content.Shared/_WG/Inspector/WGInspectorFormat.cs`](../../../Content.Shared/_WG/Inspector/WGInspectorFormat.cs)
- [`Content.Shared/_WG/Inspector/WGInspectorMessages.cs`](../../../Content.Shared/_WG/Inspector/WGInspectorMessages.cs)
- [`Content.Shared/_WG/Inspector/WGInspectorPermissions.cs`](../../../Content.Shared/_WG/Inspector/WGInspectorPermissions.cs)

### Client

- [`Content.Client/_WG/Inspector/Editors/WGInspectorBasicEditors.cs`](../../../Content.Client/_WG/Inspector/Editors/WGInspectorBasicEditors.cs)
- [`Content.Client/_WG/Inspector/Editors/WGInspectorEditor.cs`](../../../Content.Client/_WG/Inspector/Editors/WGInspectorEditor.cs)
- [`Content.Client/_WG/Inspector/WGInspectCommand.cs`](../../../Content.Client/_WG/Inspector/WGInspectCommand.cs)
- [`Content.Client/_WG/Inspector/WGInspectorCardControl.cs`](../../../Content.Client/_WG/Inspector/WGInspectorCardControl.cs)
- [`Content.Client/_WG/Inspector/WGInspectorClientValues.cs`](../../../Content.Client/_WG/Inspector/WGInspectorClientValues.cs)
- [`Content.Client/_WG/Inspector/WGInspectorManyWindow.cs`](../../../Content.Client/_WG/Inspector/WGInspectorManyWindow.cs)
- [`Content.Client/_WG/Inspector/WGInspectorPicker.cs`](../../../Content.Client/_WG/Inspector/WGInspectorPicker.cs)
- [`Content.Client/_WG/Inspector/WGInspectorRowControl.cs`](../../../Content.Client/_WG/Inspector/WGInspectorRowControl.cs)
- [`Content.Client/_WG/Inspector/WGInspectorSystem.cs`](../../../Content.Client/_WG/Inspector/WGInspectorSystem.cs)
- [`Content.Client/_WG/Inspector/WGInspectorUi.cs`](../../../Content.Client/_WG/Inspector/WGInspectorUi.cs)
- [`Content.Client/_WG/Inspector/WGInspectorWindow.cs`](../../../Content.Client/_WG/Inspector/WGInspectorWindow.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Inspector/WGInspectorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Inspector/WGInspectorTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/Inspector/inspector.ftl`](../../../Resources/Locale/en-US/_WG/Inspector/inspector.ftl)

## Non-modular edits

- [`Content.Client/Administration/Systems/AdminVerbSystem.cs`](../../../Content.Client/Administration/Systems/AdminVerbSystem.cs)
  - was view-variables
  - was vv
- [`Content.Client/Bql/ToolshedVisualizeWindow.xaml.cs`](../../../Content.Client/Bql/ToolshedVisualizeWindow.xaml.cs): was vv
- [`Content.Client/Gameplay/GameplayStateBase.cs`](../../../Content.Client/Gameplay/GameplayStateBase.cs): opens the Inspector instead of the engine's window
- [`Content.Client/UserInterface/Systems/Admin/AdminUIController.cs`](../../../Content.Client/UserInterface/Systems/Admin/AdminUIController.cs): was vv
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): changes made from the Inspector
- [`Resources/clientCommandPerms.yml`](../../../Resources/clientCommandPerms.yml)
  - opens the Inspector; the server checks the flags on every request
  - the flag that may change values opens it too
- [`Resources/Locale/en-US/bql/bql-select.ftl`](../../../Resources/Locale/en-US/bql/bql-select.ftl): opens the Inspector, was VV

<!-- WOLFGATE-GENERATED END -->
