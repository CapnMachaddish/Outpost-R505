# UserInterface

Client controls other Wolfgate UI is built from.

- `WolfgateColorPicker`: an inline colour input (current colour, swatches and a Custom button that opens
  `WolfgateColorPopup`, with a saturation/value box, a hue bar and RGB, HSV and hex fields) with the same surface as
  `ColorSelectorSliders`, so it can replace it.
- `WGWarnButton`: a button for something that can't be undone. The first press shakes it, turns it red and opens a
  popup under it with its `Warning`; a second press within `ResetTime` raises `OnConfirmed`. Its label stays the
  same, so a long warning never runs out of the button. "Buttons that can't be undone" in `Wolfgate Guidelines.md`
  says when to use it.
- `WGWheelPlacement`: `Open(wheel, source)` opens a radial menu that an action asked for. A click on the action's button opens it in
  the middle of the screen, since the mouse is then on a bar at the edge; a hotkey opens it at the mouse. The action's event is an `IWGWheelActionEvent` and `source` the entity the action comes from. How it was used is kept until its wheel opens, however long the server takes and whatever else is used meanwhile. Give the wheel a
  `MinSize`, which is what keeps all of it on the screen.
- `WolfgateNestedScrollContainer`: a vertical scroll box for use inside a scrolling page. It hands the wheel back to
  the page when it is at its top or bottom, so the page never gets stuck behind it (the marking pickers use it).
- `WGStableScrollContainer`: a scroll box for long lists, used by the changelog. Use it when a long list in a tab lags.
  The engine's `ScrollContainer` can get stuck wrapping all of its text again every frame at UI scales such as 90%,
  because the width it is first offered and the width it ends up with differ by a fraction of a pixel. This one waits
  for the final width and wraps the text once.
- Window pop-out: `WindowPopoutUIController` puts a button next to the close button of every in-game window, and
  `WolfgatePopoutButton` moves the window into a `WolfgatePopoutWindow`, its own OS window, so players can put it on
  another monitor. No window has to opt in; `wg.ui_window_popout` switches it off. A window with a title bar of its own can put
  a `WolfgatePopoutButton` there that calls `Toggle`, and name its OS window with `IWGPopoutTitle`, as the ghost menu does.
- Header buttons: the close, help and pop-out textures are 22 px, which filled or overran the header strip's inner
  band. On every FancyWindow and DefaultWindow, `WGWindowHeaderButtons` (called by the pop-out controller as each
  window opens) draws them at 15 px with 2 px clear above and below. A FancyWindow's title row overlays the strip
  down to its bottom edge, so there the buttons also clear the strip's 3 px bottom border.
- Resize edges: a press goes to the topmost control under the pointer, so a window's contents used to cover all but
  the 2 or 3 pixels of bare frame of its 7-pixel resize margin, and the chat box's drag edges the same way.
  `WGResizeEdgesUIController` puts an invisible `WGResizeEdge` on top of every window that resizes from its margins,
  3 px inside the frame and 6 px past it; a left press and the drag after it pass through to the window, whose own
  drag code does the resize. The strip is a hit target only while a key bound to the click is held: the engine sends
  the wheel to the topmost control under the pointer and content can't forward it, so at rest the wheel still reaches
  a scroll bar under the strip or the game past the frame. The strip tracks the hover itself each frame and sets the
  resize cursor from a deferred UI action, after the engine has set the hovered control's cursor for that frame, with
  the diagonal within 7 px of a corner as the windows' drag code has it, and keeps it through a drag. While the pointer is on the strip it widens to 6 px inside and 10 px out, so a hand drifting a pixel
  across its edge doesn't flip the cursor back and forth. `ResizableChatBox` adds one on its left and bottom edges.
  Move-only windows and windows with `Resizable` off get no grab, and a window with `RectClipContent` on itself gets
  no band past its frame, since the engine skips its children outside it. Clients run the stock engine, so this
  can't be fixed there.
- Alerts: `WGAlertsWrapUIController` wraps the status alert column into more columns before it reaches the targeting
  doll. On the default screen, `DefaultGameScreen.WgPlaceAlerts` keeps the column under the chat while the doll and
  every alert fit there no wider than the chat, and otherwise moves it to the chat's left, top-aligned with it, so an
  expanded chat never pushes alerts off screen. On the separated-chat screen the column sits at the top right, over
  the view, so the action bar wraps before it, however wide it has grown (`SeparatedChatGameScreen`).
- Votes: on the default screen the vote popups sit to the right of the action buttons rather than above them, so a
  tall vote can't push a ghost's buttons off screen (`DefaultGameScreen.xaml`). The action bar takes the width of all
  its wrapped columns there (its upstream 64 px cap is lifted in the code-behind), so votes start past the last column
  instead of drawing over it; a vote popup keeps its own 600 px cap. The separated-chat screen already puts them below
  the action row.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Client

- [`Content.Client/_WG/UserInterface/Alerts/DefaultGameScreen.Alerts.cs`](Alerts/DefaultGameScreen.Alerts.cs)
- [`Content.Client/_WG/UserInterface/Alerts/WGAlertsWrapUIController.cs`](Alerts/WGAlertsWrapUIController.cs)
- [`Content.Client/_WG/UserInterface/Controls/WGStableScrollContainer.cs`](Controls/WGStableScrollContainer.cs)
- [`Content.Client/_WG/UserInterface/Controls/WGWarnButton.cs`](Controls/WGWarnButton.cs)
- [`Content.Client/_WG/UserInterface/Controls/WolfgateColorPicker.cs`](Controls/WolfgateColorPicker.cs)
- [`Content.Client/_WG/UserInterface/Controls/WolfgateColorPopup.cs`](Controls/WolfgateColorPopup.cs)
- [`Content.Client/_WG/UserInterface/Controls/WolfgateNestedScrollContainer.cs`](Controls/WolfgateNestedScrollContainer.cs)
- [`Content.Client/_WG/UserInterface/ResizeEdges/WGResizeEdge.cs`](ResizeEdges/WGResizeEdge.cs)
- [`Content.Client/_WG/UserInterface/ResizeEdges/WGResizeEdgesUIController.cs`](ResizeEdges/WGResizeEdgesUIController.cs)
- [`Content.Client/_WG/UserInterface/Wheels/ActionUIController.Wheels.cs`](Wheels/ActionUIController.Wheels.cs)
- [`Content.Client/_WG/UserInterface/Wheels/WGWheelPlacement.cs`](Wheels/WGWheelPlacement.cs)
- [`Content.Client/_WG/UserInterface/WindowHeader/WGWindowHeaderButtons.cs`](WindowHeader/WGWindowHeaderButtons.cs)
- [`Content.Client/_WG/UserInterface/WindowPopout/IWGPopoutTitle.cs`](WindowPopout/IWGPopoutTitle.cs)
- [`Content.Client/_WG/UserInterface/WindowPopout/WindowPopoutUIController.cs`](WindowPopout/WindowPopoutUIController.cs)
- [`Content.Client/_WG/UserInterface/WindowPopout/WolfgatePopoutButton.cs`](WindowPopout/WolfgatePopoutButton.cs)
- [`Content.Client/_WG/UserInterface/WindowPopout/WolfgatePopoutWindow.cs`](WindowPopout/WolfgatePopoutWindow.cs)
- [`Content.Client/_WG/UserInterface/WindowPopout/WolfgateSaveButton.cs`](WindowPopout/WolfgateSaveButton.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/UserInterface/WGResizeEdgeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/UserInterface/WGResizeEdgeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/UserInterface/WGSeparatedActionBarTest.cs`](../../../Content.IntegrationTests/Tests/_WG/UserInterface/WGSeparatedActionBarTest.cs)
- [`Content.IntegrationTests/Tests/_WG/UserInterface/WGStableScrollContainerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/UserInterface/WGStableScrollContainerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/UserInterface/WGWheelPlacementTest.cs`](../../../Content.IntegrationTests/Tests/_WG/UserInterface/WGWheelPlacementTest.cs)
- [`Content.IntegrationTests/Tests/_WG/UserInterface/WGWindowHeaderButtonsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/UserInterface/WGWindowHeaderButtonsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/UserInterface/WolfgateColorPopupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/UserInterface/WolfgateColorPopupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/UserInterface/WolfgateNestedScrollContainerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/UserInterface/WolfgateNestedScrollContainerTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/UserInterface/ui/color-picker.ftl`](../../../Resources/Locale/en-US/_WG/UserInterface/ui/color-picker.ftl)
- [`Resources/Locale/en-US/_WG/UserInterface/ui/warn-button.ftl`](../../../Resources/Locale/en-US/_WG/UserInterface/ui/warn-button.ftl)
- [`Resources/Locale/en-US/_WG/UserInterface/ui/window-popout.ftl`](../../../Resources/Locale/en-US/_WG/UserInterface/ui/window-popout.ftl)

### Textures

- [`Resources/Textures/_WG/UserInterface/Interface/Window/attributions.yml`](../../../Resources/Textures/_WG/UserInterface/Interface/Window/attributions.yml)
- [`Resources/Textures/_WG/UserInterface/Interface/Window/dock.png`](../../../Resources/Textures/_WG/UserInterface/Interface/Window/dock.png)
- [`Resources/Textures/_WG/UserInterface/Interface/Window/popout.png`](../../../Resources/Textures/_WG/UserInterface/Interface/Window/popout.png)
- [`Resources/Textures/_WG/UserInterface/Interface/Window/save.png`](../../../Resources/Textures/_WG/UserInterface/Interface/Window/save.png)

## Non-modular edits

- [`Content.Client/Changelog/ChangelogTab.xaml`](../../Changelog/ChangelogTab.xaml): a scroll box that doesn't rewrap the changelog every frame at a fractional UI scale (xmlns:wg above)
- [`Content.Client/Humanoid/EyeColorPicker.cs`](../../Humanoid/EyeColorPicker.cs): swatches + sliders
- [`Content.Client/Humanoid/MarkingPicker.xaml.cs`](../../Humanoid/MarkingPicker.xaml.cs): swatches + sliders
- [`Content.Client/Humanoid/SingleMarkingPicker.xaml.cs`](../../Humanoid/SingleMarkingPicker.xaml.cs): swatches + sliders
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../Lobby/UI/HumanoidProfileEditor.xaml.cs): swatches + sliders
- [`Content.Client/UserInterface/Screens/DefaultGameScreen.xaml`](../../UserInterface/Screens/DefaultGameScreen.xaml): votes sit right of the action buttons so a tall vote can't push them off screen
- [`Content.Client/UserInterface/Screens/DefaultGameScreen.xaml.cs`](../../UserInterface/Screens/DefaultGameScreen.xaml.cs)
  - wrapped action columns take their width, so votes beside them start past the last one
  - move the alerts beside a chat that leaves no room under it.
- [`Content.Client/UserInterface/Screens/SeparatedChatGameScreen.xaml.cs`](../../UserInterface/Screens/SeparatedChatGameScreen.xaml.cs)
  - let the menu buttons shrink to their icons so the chat panel can be narrower.
  - the alerts column widens as it wraps
  - wrap before the alerts column, which draws over the view's right edge
- [`Content.Client/UserInterface/Systems/Actions/ActionUIController.cs`](../../UserInterface/Systems/Actions/ActionUIController.cs)
  - a wheel opened by hotkey opens at the mouse
  - a wheel opened from its button opens in the middle
- [`Content.Client/UserInterface/Systems/Chat/Widgets/ResizableChatBox.cs`](../../UserInterface/Systems/Chat/Widgets/ResizableChatBox.cs): the drag edges work over the chat's contents and just past its frame

<!-- WOLFGATE-GENERATED END -->
