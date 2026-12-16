# QuickSignals

Quick signals over shortband: a word sent with two clicks, shown to everyone in radio reach as a notice rather than
said on the channel. The signal key (`WGOpenQuickSignals`, `=` by default) opens a wheel under the mouse, as the
emote key does; each sector shows the signal's icon over a short word, and picking one sends it. The signals are `wgQuickSignal` prototypes in
`Resources/Prototypes/_WG/QuickSignals/signals.yml`: Affirmative, Negative, Stand by, Pay attention, Warning,
Concern, Need assistance, Rally on me, Hold fire, Greetings and Thanks.

- **Who gets it:** whoever would hear the sender speak on shortband (`Traffic`). The sender needs a worn headset or a
  built-in radio with the channel, and each listener a headset or built-in radio that hears it: same map, inside the
  channel's range, same frequency. The radio's own `RadioSendAttemptEvent` and `RadioReceiveAttemptEvent` are raised,
  so jammers, EMP, planet comms blackouts, solar flares and deafness stop a signal exactly where they stop speech.
  Intercoms and handheld radios don't relay signals, and nothing is spoken, so languages don't matter.
- **What a listener gets:** a notice for a few seconds, at the top of the screen, above the hands or beside the chat as
  the player sets it (`WGQuickSignalPlacement`), in the signal's colour with its icon, along with a tone and a line in the chat log on the Radio channel. The same sender repeating a signal counts up on the
  notice already there. At most four notices show, besides the busy one, and one tone plays every 1.5 seconds. Notices never take the
  mouse. Ghosts get the chat line only. The sender gets all three, with no arrow or radar mark.
- **Over their head:** the signal's icon pops up over the sender, springs in, drifts up and fades in about two seconds
  (`WGQuickSignalHeadOverlay`), still under the reduced motion setting. Only those who got the signal see it, the
  sender included, and only within `WGQuickSignalSystem.HeadRange` of them, as no one further off is told whose body
  it is. A folded signal pops nothing up, and a sender who is cloaked or shut in a container shows no icon to others.
- **Who it says it is from:** the name the radio would give, so a voice changer holds. The ship or station the sender
  is aboard follows in brackets unless the grid hides its IFF label or the sender's voice is disguised.
- **Locating signals** (`locate: true`; Need assistance and Rally on me) also carry where the sender was. The notice
  shows an arrow that points there on the listener's screen, whichever way the view is turned, and the distance; the
  chat line gives map coordinates in the radar's frame, which a helm can type into the waypoint panel. The wheel's
  tooltip warns the sender.
- **On the radar:** a locating signal is also marked on every radar the listener looks at for 90 seconds (helm,
  cockpit, mass scanner): a beating ring round a dot in the signal's colour, labelled with the signal and the sender as
  the notice named them, pinned to the plot's edge when out of view. The mark is where the sender was, and a repeat
  moves it. Marks are kept by the client that was sent the signal (`WGQuickSignalClientSystem.Marks`) and drawn by
  `ShuttleNavControl.QuickSignals.cs`; nothing is put on the console or the grid, so someone else at the same console
  who didn't receive the signal sees no mark, and the label can only name a ship the notice already named.
- **Limits:** one signal every `wg.quick_signals.cooldown` seconds (5) and `wg.quick_signals.per_minute` (10) in
  any minute, per body. `wg.quick_signals.enabled` turns the feature off.
- **In a crowd:** a signal is sent to the nearest `wg.quick_signals.reach` players (10), or `urgent_reach` (25) for an
  `urgent` one (Warning, Need assistance and Hold fire). As each signal goes to so many at most, what the average
  player hears doesn't grow with the crowd. The sender's crew in range always gets it and takes no place: their Crew
  Setup crew, and the owner, linked crew and allow list of any ship the sender is one of (`Reached`). On the client,
  once three signals have come in inside 15 seconds, routine ones from outside the crew go silent and fold into one
  "Busy channel" notice; their chat lines and radar marks stay.
- **Crew only:** a button under the wheel, shown to a player with a crew, switches signals between everyone nearby and
  the crew alone. It leaves the wheel open and stays set until switched back or the player changes body. The chat line
  and the notice say when a signal was for the crew. Staff ghosts still see it in chat.
- **Who can't:** the dead, the unconscious (`MobState.Critical`), the sleeping and anyone in handcuffs. A Downed body
  can signal if it still has a hand (`HandsComponent` lists only hands that are attached and enabled); a body on its
  feet needs none, so cyborgs can signal.
- **Opting out:** Game Options > Wolfgate > Chat > Quick signals. "Receive quick signals" is replicated
  (`wg.quick_signals.receive`), so the server sends that player nothing; the tone and the chat line have their own
  switches. The notice position is set there too.

Entry points: the server `WGQuickSignalSystem` (`TrySend`, `Describe`), which admin logs each signal as chat; the
client `WGQuickSignalClientSystem` (key, wheel, notices), `WGQuickSignalWheel` and `WGQuickSignalChip`. Its options
are in `Content.Client/_WG/Options/UI/Tabs/WGChatTab.QuickSignals.cs`.

The tones are in `Resources/Audio/_WG/QuickSignals`, all CC0 and credited in its `attributions.yml`: Kenney's Interface
Sounds, HaelDB's UI sounds from OpenGameArt and one by melliug from Freesound. Warning and Need assistance use sounds
the game already had. The icons are Font Awesome Free 6.7.2 glyphs (Fonticons, Inc., CC BY 4.0), tinted
in game: the module's own in `Resources/Textures/_WG/QuickSignals/Icons` and three from the shared set in
`Resources/Textures/_WG/FontAwesome/Solid`, each credited beside the files.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/QuickSignals/WGQuickSignalSystem.Crowd.cs`](WGQuickSignalSystem.Crowd.cs)
- [`Content.Server/_WG/QuickSignals/WGQuickSignalSystem.cs`](WGQuickSignalSystem.cs)

### Shared

- [`Content.Shared/_WG/QuickSignals/WGQuickSignalCVars.cs`](../../../Content.Shared/_WG/QuickSignals/WGQuickSignalCVars.cs)
- [`Content.Shared/_WG/QuickSignals/WGQuickSignalEvents.cs`](../../../Content.Shared/_WG/QuickSignals/WGQuickSignalEvents.cs)
- [`Content.Shared/_WG/QuickSignals/WGQuickSignalKeys.cs`](../../../Content.Shared/_WG/QuickSignals/WGQuickSignalKeys.cs)
- [`Content.Shared/_WG/QuickSignals/WGQuickSignalPrototype.cs`](../../../Content.Shared/_WG/QuickSignals/WGQuickSignalPrototype.cs)

### Client

- [`Content.Client/_WG/QuickSignals/ShuttleNavControl.QuickSignals.cs`](../../../Content.Client/_WG/QuickSignals/ShuttleNavControl.QuickSignals.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalArrow.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalArrow.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalBusyChip.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalBusyChip.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalChip.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalChip.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalClientSystem.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalClientSystem.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalClientSystem.Heads.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalClientSystem.Heads.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalClientSystem.Placement.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalClientSystem.Placement.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalHeadOverlay.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalHeadOverlay.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalIcons.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalIcons.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalMark.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalMark.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalPlacement.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalPlacement.cs)
- [`Content.Client/_WG/QuickSignals/WGQuickSignalWheel.cs`](../../../Content.Client/_WG/QuickSignals/WGQuickSignalWheel.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/QuickSignals/QuickSignalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/QuickSignals/QuickSignalTest.cs)

### Unit tests

- [`Content.Tests/_WG/QuickSignals/WGQuickSignalPlacementTest.cs`](../../../Content.Tests/_WG/QuickSignals/WGQuickSignalPlacementTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/QuickSignals/signals.yml`](../../../Resources/Prototypes/_WG/QuickSignals/signals.yml)

### Localization

- [`Resources/Locale/en-US/_WG/QuickSignals/quick-signals.ftl`](../../../Resources/Locale/en-US/_WG/QuickSignals/quick-signals.ftl)

### Textures

- [`Resources/Textures/_WG/QuickSignals/Icons/attributions.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/attributions.yml)
- [`Resources/Textures/_WG/QuickSignals/Icons/check.svg`](../../../Resources/Textures/_WG/QuickSignals/Icons/check.svg)
- [`Resources/Textures/_WG/QuickSignals/Icons/check.svg.192dpi.png`](../../../Resources/Textures/_WG/QuickSignals/Icons/check.svg.192dpi.png)
- [`Resources/Textures/_WG/QuickSignals/Icons/check.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/check.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/QuickSignals/Icons/eye.svg`](../../../Resources/Textures/_WG/QuickSignals/Icons/eye.svg)
- [`Resources/Textures/_WG/QuickSignals/Icons/eye.svg.192dpi.png`](../../../Resources/Textures/_WG/QuickSignals/Icons/eye.svg.192dpi.png)
- [`Resources/Textures/_WG/QuickSignals/Icons/eye.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/eye.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/QuickSignals/Icons/hand.svg`](../../../Resources/Textures/_WG/QuickSignals/Icons/hand.svg)
- [`Resources/Textures/_WG/QuickSignals/Icons/hand.svg.192dpi.png`](../../../Resources/Textures/_WG/QuickSignals/Icons/hand.svg.192dpi.png)
- [`Resources/Textures/_WG/QuickSignals/Icons/hand.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/hand.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/QuickSignals/Icons/handshake.svg`](../../../Resources/Textures/_WG/QuickSignals/Icons/handshake.svg)
- [`Resources/Textures/_WG/QuickSignals/Icons/handshake.svg.192dpi.png`](../../../Resources/Textures/_WG/QuickSignals/Icons/handshake.svg.192dpi.png)
- [`Resources/Textures/_WG/QuickSignals/Icons/handshake.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/handshake.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/QuickSignals/Icons/LICENSE-FontAwesome.txt`](../../../Resources/Textures/_WG/QuickSignals/Icons/LICENSE-FontAwesome.txt)
- [`Resources/Textures/_WG/QuickSignals/Icons/life-ring.svg`](../../../Resources/Textures/_WG/QuickSignals/Icons/life-ring.svg)
- [`Resources/Textures/_WG/QuickSignals/Icons/life-ring.svg.192dpi.png`](../../../Resources/Textures/_WG/QuickSignals/Icons/life-ring.svg.192dpi.png)
- [`Resources/Textures/_WG/QuickSignals/Icons/life-ring.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/life-ring.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/QuickSignals/Icons/thumbs-up.svg`](../../../Resources/Textures/_WG/QuickSignals/Icons/thumbs-up.svg)
- [`Resources/Textures/_WG/QuickSignals/Icons/thumbs-up.svg.192dpi.png`](../../../Resources/Textures/_WG/QuickSignals/Icons/thumbs-up.svg.192dpi.png)
- [`Resources/Textures/_WG/QuickSignals/Icons/thumbs-up.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/thumbs-up.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/QuickSignals/Icons/triangle-exclamation.svg`](../../../Resources/Textures/_WG/QuickSignals/Icons/triangle-exclamation.svg)
- [`Resources/Textures/_WG/QuickSignals/Icons/triangle-exclamation.svg.192dpi.png`](../../../Resources/Textures/_WG/QuickSignals/Icons/triangle-exclamation.svg.192dpi.png)
- [`Resources/Textures/_WG/QuickSignals/Icons/triangle-exclamation.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/triangle-exclamation.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/QuickSignals/Icons/xmark.svg`](../../../Resources/Textures/_WG/QuickSignals/Icons/xmark.svg)
- [`Resources/Textures/_WG/QuickSignals/Icons/xmark.svg.192dpi.png`](../../../Resources/Textures/_WG/QuickSignals/Icons/xmark.svg.192dpi.png)
- [`Resources/Textures/_WG/QuickSignals/Icons/xmark.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/QuickSignals/Icons/xmark.svg.192dpi.png.yml)

### Audio

- [`Resources/Audio/_WG/QuickSignals/affirmative.ogg`](../../../Resources/Audio/_WG/QuickSignals/affirmative.ogg)
- [`Resources/Audio/_WG/QuickSignals/attention.ogg`](../../../Resources/Audio/_WG/QuickSignals/attention.ogg)
- [`Resources/Audio/_WG/QuickSignals/attributions.yml`](../../../Resources/Audio/_WG/QuickSignals/attributions.yml)
- [`Resources/Audio/_WG/QuickSignals/concern.ogg`](../../../Resources/Audio/_WG/QuickSignals/concern.ogg)
- [`Resources/Audio/_WG/QuickSignals/greetings.ogg`](../../../Resources/Audio/_WG/QuickSignals/greetings.ogg)
- [`Resources/Audio/_WG/QuickSignals/hold_fire.ogg`](../../../Resources/Audio/_WG/QuickSignals/hold_fire.ogg)
- [`Resources/Audio/_WG/QuickSignals/negative.ogg`](../../../Resources/Audio/_WG/QuickSignals/negative.ogg)
- [`Resources/Audio/_WG/QuickSignals/rally.ogg`](../../../Resources/Audio/_WG/QuickSignals/rally.ogg)
- [`Resources/Audio/_WG/QuickSignals/stand_by.ogg`](../../../Resources/Audio/_WG/QuickSignals/stand_by.ogg)
- [`Resources/Audio/_WG/QuickSignals/thanks.ogg`](../../../Resources/Audio/_WG/QuickSignals/thanks.ogg)

## Non-modular edits

- [`Content.Client/Input/ContentContexts.cs`](../../../Content.Client/Input/ContentContexts.cs): opens the signal wheel
- [`Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs`](../../../Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs): opens the signal wheel
- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs): locating signals this player received.
- [`Resources/keybinds.yml`](../../../Resources/keybinds.yml): opens the signal wheel

<!-- WOLFGATE-GENERATED END -->
