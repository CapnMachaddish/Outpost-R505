# Engine docket

Engine topics waiting for work. Each is filed here before anyone patches the engine. A client-side fix can't go on
Lupine's stack, because players run the stock engine (see the README); it goes upstream to space-wizards as a PR and
reaches players at the next engine bump.

## Client: `Collection was modified` in `ClientGameStateManager` during a resync

- **Where:** `Robust.Client/GameStates/ClientGameStateManager.cs`, `PartialStateReset` (a `HashSet` enumerator) and
  `PredictTicks` (a `Queue` enumerator). Both are client-side, so the fix has to go upstream.
- **Evidence:** feedback 1925 (2026-12-07 06:41 UTC, round 467, engine 297.0.0) logged
  `InvalidOperationException: Collection was modified` from `PartialStateReset` twice, 17 s apart. Before that came a
  flood of `Encountered deleted entity while merging implicit data`, `system.physics: Found deleted entity ... on map`
  and `Exceeded maximum state buffer size`. The player lost most of Caelestinus Central and nearby speech for about
  30 s. Feedback 1871 (2026-12-06 09:50 UTC, round 463, engine 295.0.3) logged the same exception from `PredictTicks`
  more than 40 times in 10 s.
- **The same resync, without the exception:** 1853, 1967 and 1985 logged the `merging implicit data` flood followed by
  a 30–60 s freeze. In 1985 the view stayed black until the client restarted.
- **Server side, same moments:** in round 467, about 20 clients sent `requested full state` within 5 s (06:41:43 to
  06:41:48). That points to a server stall that every client tried to recover from at once.
- **Content work already done:** `WGStaleRefSweepSystem` and `WGDeletedRefStateSystem` stop networked references to
  deleted entities from logging stack traces on every send, which was one source of server cost. #1004 fixed the
  BodyRig exception during state application that set off 1852 and 1953.
- **Wanted:** take a copy of the collection before enumerating it, or defer changes made during a reset or prediction
  pass. Also find which handler changes the set mid-reset, probably an entity deleted while it was detached, and add a
  regression test in `Robust.Client.IntegrationTests` that reproduces it.

## Client: clamp a networked sound's playback position to its length

- **Where:** `Robust.Client/Audio/Sources/BaseAudioSource.cs:325` (`PlaybackPosition` setter, which logs
  `Tried to set invalid playback position of {value}`). The client's audio system sets it when it syncs a networked
  sound to the server's time.
- **Evidence:** feedback 2017 (2026-12-09 01:14 UTC, round 476, engine 297.0.0, fighting reavers)
  logged `clyde.oal: [Tried to set invalid playback position of 1.87:325] AL error: InvalidValue` about 40 times a
  second. The position climbed 1.09 → 2.21 s and restarted several times, alongside `MainLoop: Cannot keep up!`. Each
  run is one short clip that the client kept trying to place past its end, about every frame, until it was deleted.
- **Wanted:** clamp to the clip's length (or stop the source) when the computed offset is past the end, instead of
  setting it and logging an AL error each frame. This is a client fix, so it goes upstream.

## Server: System.Text.Json 10.0.0 has two known denial of service vulnerabilities

- **Where:** `Directory.Packages.props`. `Robust.Server`, `Robust.Client` and `Robust.Shared.Scripting` use it.
- **Evidence:** every restore warns NU1903 for GHSA-jhxf-6qff-p2jg and GHSA-mr7c-36pq-2g89. Both are fixed in 10.0.16.
- **Wanted:** pin 10.0.16 on Lupine's stack. Players run the stock engine, so their client waits for upstream's bump.

## Server and client: upstream v299.2.2, with a longer sent history and per-client deletions

- **Where:** `Robust.Server/GameStates` (PVS), and the input path in `Robust.Client/GameStates` and
  `ServerEntityManager`.
- **Evidence:** the server remembers what it sent a client for 20 ticks, so a client further behind than that
  can be sent entities it already has. Live sent 78,878 entity deletions a second to 164 players on 2026-12-22.
- **Wanted:** merge v299.2.2 into `wolfgate/v299` with upstream's #7341 (a history of 60 ticks) and #7342 (a client is
  told only about deleted entities it was sent), which is Lupine#26. Lupine adds two fixes: acked and already held
  entities don't count against upstream's new cap on unacked entering entities, and evictions are added to the
  per-client deletion list. Inputs go unreliably and repeat until acked, so the client changes too. The server reports
  299.2.2, a stock release.
- **Landed:** with Lupine#30 on 2026-12-22, without a test hour. It changes the code behind the 5 tps run of 2026-12-17,
  so watch the tick rate and the resend and ack age metrics on the first evening. `net.pvs_reliable_size` stays at 488.
- **In content:** `InternetSoundSandboxTest` passes the sandbox checker one argument fewer, as for v299.0.2, whose
  security fixes this includes.

## Client: upstream's security release 299.2.3

- **Where:** upstream tag `v299.2.3`.
- **Evidence:** the launcher manifest marks 299.2.2 insecure and sends its players to 299.2.3.
- **Wanted:** merge v299.2.3 (Lupine#31) and move the gitlink. The server then reports engine 299.2.3, a stock release.
- **In content:** nothing changes.

## Client: upstream's security release 299.2.4

- **Where:** upstream tag `v299.2.4`.
- **Evidence:** the launcher manifest marks 299.2.0 to 299.2.3 insecure and sends their players to 299.2.4.
- **Wanted:** merge v299.2.4 (Lupine#32) and move the gitlink. The server then reports engine 299.2.4, a stock release.
- **In content:** a client can no longer save `.wad`, `.dsg`, `.sta`, `.nv` or `.wgbody` files, so game downloads, Doom
  saves, the MAME cabinet's saves and Character Studio's body files use new names. The old ones are still read.

## Client and server: upstream's security release 299.2.5

- **Where:** upstream tag `v299.2.5`.
- **Evidence:** the launcher manifest marks 299.2.4 insecure and sends its players to 299.2.5. From 2026-12-31 22:56 UTC
  nobody could join until Wolfgate#1600.
- **Wanted:** merge v299.2.5 (Lupine#43) and move the gitlink. The server then reports engine 299.2.5, a stock release.
- **In content:** sprites and sounds from memory no longer go through mounted files (Wolfgate#1600).

## Client: the tile atlas is close to 2048 pixels tall

- **Where:** `Robust.Client/Map/ClydeTileDefinitionManager.cs`, which packs every tile into one texture.
- **Evidence:** 4,019 tiles made a 2048 x 2016 atlas on 2026-12-18. Past 4,096 tiles it grows wider than 2048, and the
  engine's own warning says some machines have no textures that large.
- **Wanted:** more than one atlas, or a check of the machine's limit. This is a client fix, so it goes upstream. Until
  then, count tiles before a large batch of new ones goes in.

## Client: `RichTextEntry` measures line widths on the first pass's markup context

- **Where:** `Robust.Client/UserInterface/RichTextEntry.cs`, `Update`, which calls `CalculateLineWidths` with the
  `MarkupDrawingContext` its word-wrap pass has just used. It came with upstream's RichTextLabel alignment (#6973)
  and reached Wolfgate with the bump to v299.
- **Evidence:** a message that closes a tag it never opened pops the default font or colour in the first pass, and the
  second pass pops an empty stack: `InvalidOperationException: Stack empty` from `ItalicTag.PopDrawContext`, out of
  `RichTextLabel.MeasureOverride`. A speech bubble draws only the `BubbleContent` part of a chat wrap, and the sign
  languages' and the Moyo light-speech wraps closed their italic inside it, so since the bump those lines showed in
  the chat log with no bubble over the speaker. An unclosed tag does not throw, but its line widths are measured in
  the font it left behind.
- **Content work already done:** the six wraps close their italic outside `BubbleContent`, and
  `MoyoLightSpeechTest.WrappedLanguagesDrawBubblesTest` builds a bubble for every language with a wrap of its own.
- **Wanted:** clear the context and push the default font and colour again before the second pass, as `DrawPass`
  does. This is a client fix, so it goes upstream.

## Server and client: upstream's security hotfixes 299.0.1 and 299.0.2

- **Where:** the Toolshed parser (`Robust.Shared/Toolshed`), and the client sandbox (`Robust.Shared/ContentPack`).
- **Evidence:** upstream's advisory of 2026-12-21 says players are crashing live servers with a nested Toolshed command,
  and that any connected player can; v299.0.2 fixes it. v299.0.1 closes the sandbox escapes GHSA-7x66-4hp4-fp3v,
  GHSA-x832-cr9w-6gfx and GHSA-8q9x-vq3m-3j6x, which let a malicious server run code on a player's PC. The launcher
  manifest marks 299.0.0 insecure and sends those players to 299.0.1.
- **Wanted:** merge v299.0.2 into `wolfgate/v299` (Lupine#25) and move the gitlink. The server then reports engine
  299.0.2, a stock release, so launchers fetch that client.
- **In content:** `InternetSoundSandboxTest` builds the sandbox checker by reflection, and its constructor lost the
  resource manager argument. Client and Shared code now also fails the sandbox if it defines types outside the
  `Content` namespaces, implements an engine interface marked `NotContentImplementable`, creates its own IoC container,
  or uses a `RuntimeHelpers` member that `Sandbox.yml` doesn't list.

## Server: a stuck console stops the game thread

- **Where:** `Robust.Shared/Log/ConsoleLogHandler.cs` and `Robust.Server/Log/FileLogHandler.cs`, which write and flush on
  the thread that logs, the first under a lock shared by all of them.
- **Evidence:** a live trace of 2026-12-22 (round 536, 157 players) had the game thread waiting in `Sawmill.Log` for 5.3,
  2.6 and 1.3 s while a pool thread was stuck in a console write.
- **Done:** Lupine#27 writes both from one background thread. #1265 cut the lines that caused most of the writes.

## Server and client: a replaced fixture proxy reaches the contact search

- **Where:** `SharedBroadphaseSystem.FindGridContacts`.
- **Evidence:** `EntityTest.SpawnAndDeleteAllEntitiesInTheSameSpot` failed in 4 of 150 CI runs up to 2026-12-22 with
  `Exception in ParallelManager: DebugAssertException`. Asserts are off in release builds, and the live server has logged
  none since v299.
- **Done:** Lupine#28 on the server. Upstream master has the same loop, so the fix can go there too.

## Server: a joining player's state holds up a whole tick

- **Where:** `Robust.Shared/Serialization/RobustSerializer.cs`, and `OnGridGetState` and `GetFullState` in
  `Robust.Shared/GameObjects/Systems/SharedMapSystem.Grid.cs`.
- **Evidence:** round 566, 23:58:20 to 00:24:48 UTC on 28 December 2026: 20 slow ticks without a GC pause, in which
  `engine GameState` took 103 to 135 ms, while the player count went from 173 to 193. Maps are sent whole on joining and don't
  wait for `net.pvs_forced_budget`. NetSerializer writes a tile as four fields, one `Stream.WriteByte` per byte, and one
  thread writes the whole state while the tick waits.
- **Wanted:** write states and tiles in blocks, with the same bytes, and build a chunk's tile array once for everyone.
- **Landed:** with Lupine#39 on 2026-12-29.

## Server: engine component states that players can share

- **Where:** `Robust.Server/GameStates/PvsSystem.SharedStates.cs`.
- **Evidence:** `net.pvs_share_states` leaves out every hand-written get-state handler until content opts it in, and content
  never did. Transform and physics, which change most, are among them.
- **Wanted:** opt in the engine's own handlers that never read the player. The setting stays off until a test server has run
  it with `net.pvs_share_states_verify`.
- **Landed:** with Lupine#39 on 2026-12-29.

## Server: moving a body takes it out of the broadphase tree and puts it back

- **Where:** `Robust.Shared/Physics/B2DynamicTree.cs`, `MoveProxy`.
- **Evidence:** `EntityLookup.OnMove` was 0.81 ms a tick on 26 December, 0.56 of it in `AddOrUpdatePhysicsTree`. Every move
  removes the leaf, searches from the root for a new place and corrects every ancestor twice.
- **Wanted:** leave a leaf where it is until its moves add up to 40 cm, and correct the boxes above it. Queries find the
  same things. `physics.tree_refit` turns it off.
- **Measured:** without the 40 cm limit, lookups in a tree of 500 still and 200 moving boxes took 597 ns instead of 302. With
  it they are within 3%, and 200 walking bodies move in 44 us instead of 95.
- **Landed:** with Lupine#39 on 2026-12-29.

## Server: a person who moves has everything they carry looked at

- **Where:** `Robust.Shared/GameObjects/Systems/EntityLookupSystem.cs`, `AddOrUpdateEntityTreeDown`.
- **Evidence:** in a 20 s profile of 150 dressed people walking, `EntityLookupSystem.OnMove` was 0.44 ms a tick. About 0.2 of
  that went through each person's children, only to skip the organs, clothes and held items that are in containers.
- **Wanted:** remember which children are loose, and forget it when a child comes or goes or its `InContainer` flag is
  cleared. The lookup trees stay the same. `lookup.skip_contained` turns it off, and debug builds compare with all children.
- **Landed:** with Lupine#39 on 2026-12-29.

## Server: slow engine Inputs and AsyncTasks don't say what ran

- **Where:** `Robust.Shared/Asynchronous`, and `DispatchWithinBudget` in `Robust.Shared/Network/NetManager.ClientBudget.cs`.
- **Evidence:** 28 December 2026, 23:55:49: `engine Inputs` 253 ms with no GC pause and no slow entity message. 18:09:26 and
  11:55:55: `engine AsyncTasks` 278 and 244 ms. Nothing in the log names the callback or the message.
- **Wanted:** one log line with the name of a callback or message handler that took longer than `log.slow_callback_ms`.
- **Landed:** with Lupine#39 on 2026-12-29.

## Server: loops over several components look transforms up in a dictionary

- **Where:** `EntityQueryEnumerator` and `AllEntityQueryEnumerator` in `Robust.Shared/GameObjects/EntityManager.Components.cs`.
- **Evidence:** of 1,564 loops over two or more components in Wolfgate, 1,049 have `Transform` or `MetaData` in second place or
  later. The loops were handed the arrays that hold those two, but looked them up in the dictionaries.
- **Wanted:** read them from the arrays in any place, and use a store that is quicker to read than `Arch.LowLevel`'s.
- **Measured:** `MultiComponentQueryBenchmark`, 3,000 of 100,000 entities: with `Transform` second, 24.6 ns an entity instead of
  39.2. A loop over two ordinary components takes 33.0 instead of 31.8.
- **Landed:** with Lupine#41 on 2026-12-31.

## Server: paused bodies are simulated as if they were awake

- **Where:** `UpdateAwakeBody` in `Robust.Shared/Physics/Systems/SharedPhysicsSystem.Components.cs`.
- **Evidence:** on 31 December 2026, 00:14 to 00:54 UTC, 822 to 828 of the live server's 977 to 1,216 awake bodies were paused.
  Only a body awake when its pause began was left out, and one made on a paused map wakes after that.
- **Wanted:** leave a body out of the physics loops whenever it wakes during a pause, and give it back when the pause ends.
- **Landed:** with Lupine#42 on 2026-12-31.
