# Audio

Sound for the whole game: internet sounds that admins play from a link, and limits and fixes for ordinary game audio. An admin gives a YouTube, SoundCloud or other yt-dlp supported link; the server fetches it, converts
it to Ogg and sends it to the clients, and both ends mount it as an ordinary resource, so it plays like any shipped
sound. Played to everyone, it shows a small radio at the top of each screen with volume and stop. Ship PA speakers
play the same tracks (see ShipPa), and so can an item with `InternetSoundSourceComponent` (see Boombox): only
players near it get the audio, and the client `InternetSoundSourceSystem` plays it from the item. Station, ambient and lobby music pause while one plays and resume after. A stealth
play (the admin window's Stealth Play button, or the commands' `stealth` flag) names nobody on the radio or in other
admins' windows; only the admin logs record who played it.

YouTube sometimes turns the server's address away with "Sign in to confirm you're not a bot". The first such
refusal pauses YouTube links for `wg.internet_sound.youtube_cooldown` seconds (`InternetSoundYouTubeGuard`), since
retrying from a flagged address keeps it flagged; other sites keep working, and the server log gets a
`YouTube bot check` warning. With a cookie file from a throwaway YouTube account (`wg.internet_sound.ytdlp_cookies`),
YouTube links go with the cookies during a pause instead, or on every request with `ytdlp_cookies_always`; each
fetch gets its own copy, because yt-dlp writes the jar back. `wg.internet_sound.ytdlp_plugin_dir` is the one folder
yt-dlp loads plugins from, meant for the bgutil PO token provider (its zip in that folder, its server at
`pot_provider_url`, default http://127.0.0.1:4416), which makes the bot check rarer. The plugin talks to its server
directly; YouTube traffic still goes through the checked proxy. `internetsoundyoutube` shows the pause and the cookie
file, and `internetsoundyoutube reset` lifts the pause. SSymphony's yt-dlp page manages the cookie file, the
binary and the provider on the host.

`WGToggleLoopStopSystem` (client) stops a toggled item's humming loop once the item is off. The loop is local to
the client that turned it on, so when someone else turned it off the holder kept hearing it.

Entry points: `InternetSoundSystem` (server fetch and playback; client mounting and the radio),
`InternetSoundDownloader` (yt-dlp and ffmpeg, off the main thread), `InternetSoundDownloadProxy` (a per-download
SOCKS5 tunnel that only connects to checked addresses), `InternetSoundReplaySystem` (keeps the audio in replays) and
the `WolfgateMusicPause` partials. `WGAudioBudgetSystem` caps how many network sounds a client starts at once, so a
burst of hundreds of clips (a large crash) can't exhaust audio sources. On the server, break, landing and impact
sounds are each held to a handful a second (`WGSoundBudget`), counted per grid, or per map for things on no grid, so
a crash on one ship never mutes another. `WGGaspSoundSystem` swaps the realistic gasps for the classic ones, or silences
them, by the player's audio option (`GaspCVars`). `WGGeigerVolumeSystem` turns Geiger counter clicks down by the
player's Geiger Counter Volume (`GeigerCVars`), down to silence; the counter's readout stays. `WGLoopDopplerSystem` takes Doppler off looping sounds on the client, which
works around an OpenAL Soft 1.24.3 crash (a pitched-up loop overruns the mix buffer). `WGDetachedAudioSystem` mutes positional sounds left in
nullspace, such as a loop on something out of view, which the lobby's listener would otherwise hear. The admin panel and the play command are in Administration; settings are in
`InternetSoundCVars`.

A player gets a chat line (Notifications channel) naming an internet sound the first time they hear it (#396). A song
from a site in `wg.internet_sound.link_hosts` also has an "Open link", which asks before opening it in their browser;
any other song shows its title alone. The server sends title and link with the audio (`InternetSoundLinkEvent`), never
for a stealth play. The client's `InternetSoundLinkSystem` holds them until the song is audible, and the `wg_songlink`
command behind the chat link opens only a link the server sent.

`WGAudioPreloadSystem` (client) decodes long audio in the background before it plays. The engine otherwise decodes a
whole file on the main thread the first time it plays, which freezes the client. There are two ways to use it:
- `Request` a path and play it as usual once `IsReady`. It goes into the engine's cache, which never frees anything, so it
  stays in memory until the game closes, as any sound played by path does. Ambient music and hymns use this. Ambient
  music has to: resuming a paused track looks its file up by name again.
- `Load` a path, play the `Audio` it gives, and `Release` it with the entity that played it. It is freed once that
  entity is gone. The Coda's song uses this, since each of its pieces is ten files. Use it for anything large that isn't
  paused with `SetState`.

One file is decoded at a time. The engine registers each decoded file in a table the main thread also uses, so
`WGGatedAudioStream` holds the decoder at the end of the file until the main thread is waiting for it. The decoder runs to
the end twice, first only to learn the file's length, and is held the second time. So the long decode runs alone, and
the main thread waits only while the samples (10 to 50 MB) are copied to OpenAL.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Audio/InternetSound/InternetSoundDownloader.cs`](InternetSound/InternetSoundDownloader.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundDownloadProxy.cs`](InternetSound/InternetSoundDownloadProxy.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundLinkHosts.cs`](InternetSound/InternetSoundLinkHosts.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundSystem.Audience.cs`](InternetSound/InternetSoundSystem.Audience.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundSystem.cs`](InternetSound/InternetSoundSystem.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundSystem.Source.cs`](InternetSound/InternetSoundSystem.Source.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundSystem.YouTube.cs`](InternetSound/InternetSoundSystem.YouTube.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundTitle.cs`](InternetSound/InternetSoundTitle.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundTransfer.cs`](InternetSound/InternetSoundTransfer.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundYouTubeCommand.cs`](InternetSound/InternetSoundYouTubeCommand.cs)
- [`Content.Server/_WG/Audio/InternetSound/InternetSoundYouTubeGuard.cs`](InternetSound/InternetSoundYouTubeGuard.cs)

### Shared

- [`Content.Shared/_WG/Audio/InternetSound/InternetSoundAudioComponent.cs`](../../../Content.Shared/_WG/Audio/InternetSound/InternetSoundAudioComponent.cs)
- [`Content.Shared/_WG/Audio/InternetSound/InternetSoundLinkEvent.cs`](../../../Content.Shared/_WG/Audio/InternetSound/InternetSoundLinkEvent.cs)
- [`Content.Shared/_WG/Audio/InternetSound/InternetSoundProtocol.cs`](../../../Content.Shared/_WG/Audio/InternetSound/InternetSoundProtocol.cs)
- [`Content.Shared/_WG/Audio/InternetSound/InternetSoundReplaySystem.cs`](../../../Content.Shared/_WG/Audio/InternetSound/InternetSoundReplaySystem.cs)
- [`Content.Shared/_WG/Audio/InternetSound/InternetSoundResources.cs`](../../../Content.Shared/_WG/Audio/InternetSound/InternetSoundResources.cs)
- [`Content.Shared/_WG/Audio/InternetSound/InternetSoundSourceComponent.cs`](../../../Content.Shared/_WG/Audio/InternetSound/InternetSoundSourceComponent.cs)
- [`Content.Shared/_WG/Audio/WGSoundBudget.cs`](../../../Content.Shared/_WG/Audio/WGSoundBudget.cs)

### Client

- [`Content.Client/_WG/Audio/ClientGlobalSoundSystem.WolfgateMusicPause.cs`](../../../Content.Client/_WG/Audio/ClientGlobalSoundSystem.WolfgateMusicPause.cs)
- [`Content.Client/_WG/Audio/ContentAudioSystem.WolfgateMusicPause.cs`](../../../Content.Client/_WG/Audio/ContentAudioSystem.WolfgateMusicPause.cs)
- [`Content.Client/_WG/Audio/InternetSound/InternetSoundLinkCommand.cs`](../../../Content.Client/_WG/Audio/InternetSound/InternetSoundLinkCommand.cs)
- [`Content.Client/_WG/Audio/InternetSound/InternetSoundLinkSystem.cs`](../../../Content.Client/_WG/Audio/InternetSound/InternetSoundLinkSystem.cs)
- [`Content.Client/_WG/Audio/InternetSound/InternetSoundLinkWindow.cs`](../../../Content.Client/_WG/Audio/InternetSound/InternetSoundLinkWindow.cs)
- [`Content.Client/_WG/Audio/InternetSound/InternetSoundPopup.xaml`](../../../Content.Client/_WG/Audio/InternetSound/InternetSoundPopup.xaml)
- [`Content.Client/_WG/Audio/InternetSound/InternetSoundPopup.xaml.cs`](../../../Content.Client/_WG/Audio/InternetSound/InternetSoundPopup.xaml.cs)
- [`Content.Client/_WG/Audio/InternetSound/InternetSoundSourceSystem.cs`](../../../Content.Client/_WG/Audio/InternetSound/InternetSoundSourceSystem.cs)
- [`Content.Client/_WG/Audio/InternetSound/InternetSoundSystem.cs`](../../../Content.Client/_WG/Audio/InternetSound/InternetSoundSystem.cs)
- [`Content.Client/_WG/Audio/InternetSound/InternetSoundSystem.Replay.cs`](../../../Content.Client/_WG/Audio/InternetSound/InternetSoundSystem.Replay.cs)
- [`Content.Client/_WG/Audio/WGAudioBudgetSystem.cs`](../../../Content.Client/_WG/Audio/WGAudioBudgetSystem.cs)
- [`Content.Client/_WG/Audio/WGAudioPreloadSystem.cs`](../../../Content.Client/_WG/Audio/WGAudioPreloadSystem.cs)
- [`Content.Client/_WG/Audio/WGDetachedAudioSystem.cs`](../../../Content.Client/_WG/Audio/WGDetachedAudioSystem.cs)
- [`Content.Client/_WG/Audio/WGGaspSoundSystem.cs`](../../../Content.Client/_WG/Audio/WGGaspSoundSystem.cs)
- [`Content.Client/_WG/Audio/WGGeigerVolumeSystem.cs`](../../../Content.Client/_WG/Audio/WGGeigerVolumeSystem.cs)
- [`Content.Client/_WG/Audio/WGLoopDopplerSystem.cs`](../../../Content.Client/_WG/Audio/WGLoopDopplerSystem.cs)
- [`Content.Client/_WG/Audio/WGToggleLoopStopSystem.cs`](../../../Content.Client/_WG/Audio/WGToggleLoopStopSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Audio/AmbientPlaylistTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Audio/AmbientPlaylistTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Audio/AudioPreloadTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Audio/AudioPreloadTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Audio/GaspSoundTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Audio/GaspSoundTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Audio/GeigerSoundTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Audio/GeigerSoundTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Audio/LandSoundBudgetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Audio/LandSoundBudgetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Audio/MusicFadeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Audio/MusicFadeTest.cs)

### Unit tests

- [`Content.Tests/_WG/Audio/InternetSoundDownloadProxyTest.cs`](../../../Content.Tests/_WG/Audio/InternetSoundDownloadProxyTest.cs)
- [`Content.Tests/_WG/Audio/InternetSoundHttpsTest.cs`](../../../Content.Tests/_WG/Audio/InternetSoundHttpsTest.cs)
- [`Content.Tests/_WG/Audio/InternetSoundLinkHostsTest.cs`](../../../Content.Tests/_WG/Audio/InternetSoundLinkHostsTest.cs)
- [`Content.Tests/_WG/Audio/InternetSoundResourcesTest.cs`](../../../Content.Tests/_WG/Audio/InternetSoundResourcesTest.cs)
- [`Content.Tests/_WG/Audio/InternetSoundSandboxTest.cs`](../../../Content.Tests/_WG/Audio/InternetSoundSandboxTest.cs)
- [`Content.Tests/_WG/Audio/InternetSoundTitleTest.cs`](../../../Content.Tests/_WG/Audio/InternetSoundTitleTest.cs)
- [`Content.Tests/_WG/Audio/InternetSoundTransferTest.cs`](../../../Content.Tests/_WG/Audio/InternetSoundTransferTest.cs)
- [`Content.Tests/_WG/Audio/InternetSoundYouTubeGuardTest.cs`](../../../Content.Tests/_WG/Audio/InternetSoundYouTubeGuardTest.cs)
- [`Content.Tests/_WG/Audio/WGSoundBudgetTest.cs`](../../../Content.Tests/_WG/Audio/WGSoundBudgetTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/Audio/internet-sound.ftl`](../../../Resources/Locale/en-US/_WG/Audio/internet-sound.ftl)

## Non-modular edits

- [`Content.Client/Audio/AmbientSoundSystem.cs`](../../../Content.Client/Audio/AmbientSoundSystem.cs): Stop is refused during state application, orphaning a looping stream on server deletes
- [`Content.Client/Audio/AudioUIController.cs`](../../../Content.Client/Audio/AudioUIController.cs)
  - no sound when neither file loads
  - with no audio device a sound can fail to load, and the throw took the client down
- [`Content.Client/Audio/ContentAudioSystem.AmbientMusic.cs`](../../../Content.Client/Audio/ContentAudioSystem.AmbientMusic.cs): replay shutdown flushes audio entities before the UI leaves gameplay
- [`Content.Client/Audio/ContentAudioSystem.cs`](../../../Content.Client/Audio/ContentAudioSystem.cs): a stream already fading out restarts its fade instead of throwing
- [`Content.Client/Replay/ContentReplayPlaybackManager.cs`](../../../Content.Client/Replay/ContentReplayPlaybackManager.cs): indexed by the internet sound system when playback starts
- [`Content.Server/Destructible/DestructibleSystem.cs`](../../Destructible/DestructibleSystem.cs)
  - the destruction-sound budget needs the tick
  - destruction-sound budget, see WgDestructionSoundAllowed.
- [`Content.Server/Destructible/Thresholds/Behaviors/PlaySoundBehavior.cs`](../../Destructible/Thresholds/Behaviors/PlaySoundBehavior.cs): destruction sounds share a budget, so a landing hull can't exhaust the client's sources.
- [`Content.Shared/Damage/Systems/DamageOnHighSpeedImpactSystem.cs`](../../../Content.Shared/Damage/Systems/DamageOnHighSpeedImpactSystem.cs)
  - impact-sound budget over time, see WgImpactSoundAllowed.
  - thuds are capped on each grid so a skidding hull's loose items can't exhaust the client's audio sources.
- [`Content.Shared/Sound/SharedEmitSoundSystem.cs`](../../../Content.Shared/Sound/SharedEmitSoundSystem.cs)
  - landing-sound budget, a handful a second on each grid.
  - landing sounds are capped per second on each grid; a silent landing spends nothing.

<!-- WOLFGATE-GENERATED END -->
