# RoundSetup

Crew Setup lets players organize a Crashlanded, Ship or Faction Crew start together before the round, or launch a new start mid-round. Hosts control public access, private requests, codes, direct invitations and whether survivors may join after launch. Each member chooses their own character through the existing character selector and selects their own permitted job.

The lobby retains the repository's menu column, character hero, docked chat and bottom information strip. Crew Setup sits directly above an equally sized red/green READY button before the round. READY opens a chooser with Crew, which opens Crew Setup, or Station Roles, which uses saved job preferences after leaving any current crew. Closing the chooser does not change readiness, and READY — Cancel clears existing readiness directly. Mid-round there is one Join Round button, offering Crew for scenario setup or Station Roles for station jobs. Crew setup uses a distinct accent colour. The hero yields space to the menu at narrow widths, and secondary options remain accessible by scrolling. The footer measures its link text, including Changelog (new), instead of clipping it to a fixed height. Lobby and crew preparation panels are translucent, while text stays opaque and the full-screen background remains clear.

Compact crew rows appear below Leave Server and open full details when clicked; the welcome information is pinned below the scrolling menu. The setup browser uses the same rows, with Crews and Create tabs. Leader portraits show only public appearance, with existing job icons used throughout. Hosts can name their crew, write a plain-text description of up to 512 characters and switch between eligible crew types before launch without recreating it. Descriptions appear in crew details and can be edited in Who Can Join, including after launch. Changing type clears the vessel choice and readiness while retaining members, compatible roles and admission settings. Editing a character clears both normal and crew readiness. Once a player belongs to a crew, its preparation, ship, crew and access sections replace the browsing navigation across the top. The ship page places selection and departure controls beside a flexible preview without a page scrollbar; ship descriptions and preview controls have tooltips. Selectors and buttons wrap long text, pages scroll at smaller sizes, and confirmation and red Leave Crew buttons stay visible. Confirmation closes setup after the server accepts readiness or a mid-round join, including explicit ship purchase consent.

Open Crew Setup from the lobby, the group icon beside Character in the top-left gameplay toolbar, or the in-round game menu. The toolbar button stays pressed while setup is open and toggles it closed. The Invite Players panel stays visible at the top of Who Can Join, with a Send Invitation action and an explanation when nobody is eligible. Hosts invite connected players from this panel; only players awaiting a spawn and outside other crews appear in the picker. Recipients choose an available role in the invited crew and accept. Ready up before round start; a pregame group launches only when its host is ready. Mid-round hosts launch their waiting group explicitly. A disconnected host keeps ownership; a host can transfer ownership to another member or leave to pass it to the next member. Respawning leaves the previous crew and releases its reserved slot; remaining members retain their crew and an existing ship stays in the world. Round restart clears all lobbies and invitation codes.

The server owns membership and validates every request. Scenario job slots remain available when a helm is disabled or unpowered; ordinary shuttle power rules do not override crew admission. Normal pregame readiness and Standard joining do not create a scenario crew; only Ship, Crashlanded and Faction Crew can create one. Standard opens the existing picker unchanged, so players can still take station jobs or join a player-owned ship's crew. Only private scenario stations are hidden from it and rejected by server spawn validation. Every contributor’s balance is checked before the hull loads, so an unfunded crew never triggers a grid load. Lobby snapshots go out only when something changes (a request, a character edit, a connect or disconnect, a run-level change or an expired request), plus one safety refresh every 30 seconds. Players on the lobby screen, crew leaders and invitees always receive them; an in-round player receives them for 60 seconds after their last request, and the open Crew Setup window renews that every 20 seconds. Crashlanded uses a random civilian vessel and planet, a fixed three-minute preparation period with disabled flight controls, and the existing planetary descent and crash systems. Living occupants hear a looping alarm and see a shared on-screen countdown until atmospheric entry, highlighted for the final thirty seconds. Leaving the ship, dying or entering atmosphere clears the warning and alarm. The countdown never increases during client clock corrections. Up to three small, randomly spaced bursts flash and boom on the deck during preparation, leaving five-second cosmetic flames; these do not damage entities, ignite anything, alter the atmosphere or break tiles. Survivors receive an emergency EVA suit, breath mask and a survival kit with species-appropriate gas, a filled medkit, health analyser, compact repair tools and extinguisher, lantern, water, food and a harmonica alongside the existing medicine, rations and signalling tools; existing clothing is preserved. Later survivors spawn on a surviving floor in that group's wreck.

Crashlanded draws equally from twelve existing civilian designs: Guppy, Peregrine, Rosetta, Pillbox, Arribane, Noble, Sakuratsu, Shuilian, Spessbite, Takeaway, Tiger and Zhuangzi. This mixes mining, research, medical, food-service, botany, atmospheric and cargo layouts. A crew keeps its chosen hull and wreck for later arrivals.

Crashlanded requires the existing `wg.planet_networks` server setting and a sector containing registered planets. `CanCrashOn` excludes Aerumna and worlds in pockets behind rifts. Regular flights can still land on Aerumna. Its card is disabled when planet networks are off. Closing late admission prevents new members; players already accepted retain their place until the host removes them.

Ship crew lets the host select from CC’s ordinary, expedition, medical, scrap and C-Sec shipyard catalogs, subject to the selected qualified job’s ID access, narrow the list by shipyard class, and inspect the design with the embedded Wolfgate ship previewer, including pan, zoom and fit controls. Selecting a ship is free; the leader initially pays the listed price, or assigns each member a whole-number contribution on the Crew page. Shares must total the price. Each contributor explicitly approves the current allocation for their selected character; changing the ship, departure, payment plan or leader invalidates approvals. Midround leaders who approve before the others can reopen Crew Setup and launch once all contributors are ready and connected. The leader retains the deed. Loadouts are paid for separately from the remaining character balance. The server rechecks price, funds, Ironman restrictions and active ship limits. Failed purchases refund every contributor’s original character; if preferences are unavailable, the account, original character slot and amount are queued independently of the scenario across round restarts and retried after preferences finish loading; zero-share members and later arrivals pay nothing for the vessel. Hosts choose random clear sector space or CC; the central station is identified by its existing sector-service host component. Station starts first try a compatible, collision-checked berth and otherwise search clear space around that same station. A missing station or fully obstructed surroundings refuse launch before payment. Changing location clears readiness and purchase consent. The ship appears at the selected location and uses normal deeds, repair data and ownership. It starts in Crew access mode: issued IDs of current members open its default readers, with a separate Crew rule available per door. Membership changes update access immediately; respawning or leaving removes crew credentials while preserving ownership and explicitly granted guest permissions. Join Normally never authorizes a ship purchase.

New lobbies contain only the host, with an independent personal job choice and no advertised crew roles. New openings default to one slot. Ship hosts can advertise civilian and medical jobs independently of their own eligibility, including the existing Emergency Responder job (MdMedic). Medical, salvage and service rosters add editable openings without overwriting occupied roles. Hosts choose from the same job catalog on Prepare and can give themselves a custom title such as Captain; the title does not grant station command privileges. Job bans and qualifications still apply to each recruit. Hosts can edit vacancies and capacities after launch; existing spawned identities remain unchanged. Hosts can name crew roles, choose an underlying job and set 1 to 16 slots per role (up to 16 roles). Joining or accepting a request reserves a role; disconnected and spawned members retain their slots while they remain in the crew. Choosing Leave Crew or respawning releases membership and its reserved slot. Occupied roles cannot change jobs or be removed. Personal and advertised crew titles appear on the spawned ID, mind and station record while the underlying job still determines equipment and access. Public names always come from the selected character, never the account identifier. Crew details include a public roster of character names, advertised roles and readiness; private membership IDs, invitations, payment shares and balances are omitted from visitor snapshots.

After launch, the crew leader can use Your Ship to choose a ship assigned to any connected crew member's worn ID, including after a crash start. The leader confirms their own ship directly; another owner receives a direct request and must approve it in Crew Setup. Owners can decline and leaders can cancel; changed deeds or leadership invalidate pending requests. The server rechecks the deed, membership, faction and surviving deck at approval; faction crews keep their original faction, rank rules and station job quotas. Replacement ships are already owned, so the starting T0/T1 purchase catalog does not limit later upgrades. Reassignment charges nothing and moves no players or ships. Automatic crew access leaves the old hull and applies to the new one, while deeds and manually granted permissions remain intact. Direct crew notices and ship PA announce the change; later joins and announcements use the replacement and its surviving fragments, and never fall back to an abandoned hull. An owner who leaves keeps their ship: their next crew can take it, where a stolen or borrowed deed can't (`ShipOwnershipComponent`), unless a member of the old crew also wears its deed, it is company property or it is the hull of a crash start, and the old crew is told it has none. Unassigning the deed at a shipyard console takes the ship from its crew on the same terms, so nobody else arrives aboard. Crew admission records use a separate private station so an existing ship's station and normal jobs are not rewritten. Saved setups retain their original starting design, not a round-specific ship entity.

Ship preparation follows Prepare, Your Ship, Crew and Who Can Join, with a fixed Next action on the first three pages and Finish on the last. Prepare fits without a scrollbar; ship selection commits directly from its dropdown. Finish saves admission settings and confirms readiness or purchase and launch, while a ready member can reopen setup to revoke consent. Role selection shows the underlying job loadout and selected character before joining. Prepare opens the existing Wolfgate loadout picker even for jobs hidden in legacy preferences; choices save to that character and retain normal costs, restrictions and fallback equipment. Background snapshots wait until typing and open selectors finish before rebuilding controls. Disabled actions and locked job choices explain their requirements on hover. Job sprites scale to a readable 24-pixel size.

Hosts can save up to 20 named scenarios from Who Can Join. Create has a Load Saved Scenario button; its compact rows open full details with load and delete actions. Saves belong to the server account and persist in versioned files under the server user-data `round-setups` directory. They contain the crew name and description, scenario, vessel, departure, personal job/title, recruitment roles and admission settings, without members, invite codes or purchase authorization. Loading validates the current catalog and creates a new unready crew; a personal job the character no longer qualifies for is left unselected. Saving under an existing name replaces it. Writes retain a backup, and unreadable saves are protected from automatic overwrite. Entries for a retired scenario or faction are skipped on load, and a retired ship is swapped for its replacement.

Pregame lasts six minutes by default, including the Monolith server preset. For local playtests, the default-off `wg.round_setup.demo_enabled` setting seeds a public Crashlanded lobby when the real player named by `wg.round_setup.demo_host` connects. It has a ready host and three explicit Vagrant openings. See `Tools/_WG/RoundSetup/README.md` for the headless host launcher. Normal servers never create demo lobbies.

Faction Crew starts support the regular TSF and PDV command ladders and specialists, plus Viper Group (Infanteer, Lieutenant, Commander), USSP (Rifleman, Sergeant, Commissar), MMC (Employee, Security, Liaison), ASF (Colonist, Field Researcher, Enforcer, Envoy), TSF contractors and Caelestinus staff (service workers, janitors, medical responders, judges, the Director of Care and the representative). Hosts must qualify for an available faction job; that selected job caps advertised roles, and each recruit must independently qualify. Special deployments such as MARSOC, Tarkhan and admin command remain in their existing systems. TSF and PDV offer only T0 and T1 ships from the existing faction voucher prototypes, including downstream additions; VG, USSP and MMC, which have no tier vouchers, offer every ship in their shipyard group (Viper, Ussp, Mieyo) and ASF the ships its own shipyard console lists; TSF contractors buy from the civilian catalogue, and Caelestinus staff buy the staff and medical ships their job's ID opens. Before the round, faction jobs on base POIs the preset is certain to spawn (Camelot for USSP and VG) count as available. Population balancing covers TSF and PDV only. Faction crews choose random space or their own faction base, identified by its existing command-job ledger even when that job is occupied. Base starts dock when possible and otherwise use clear space nearby. Faction ships use the same individually approved contributions and refund path as civilian ships. Spawning consumes the normal faction station job slot and creates its ordinary records, equipment, access, company and mind role; only spawn coordinates change. Existing faction population balancing remains active. Faction personal and advertised roles cannot be renamed; IDs, minds and records retain their official job titles. Older saved faction titles are cleared on load, and their former CC departure becomes faction base departure. A host can manage openings mid-round, but cannot promote a spawned character by editing a title or role.

Hosts can set a ship name on Your Ship before launch; Next or Enter saves it. Purchase applies it to the hull, deed and shuttle records. Saved scenarios retain the name and faction. Accepted joins send every connected crew member a direct character-name notification; launched ships also announce the arrival over functioning PA speakers. Failed requests and reconnects do not announce a new membership.

Spawned crew members receive a private radio channel (`:k`) named after their crew, using the existing radio speech, languages and jamming pipeline. Membership is checked on every transmission and delivery; other crews and all-channel listeners cannot hear it. Leaving or respawning removes it without changing existing job radio channels. An SL arrow at the bottom of the status alerts points to the current leader beyond view range, follows leadership changes, turns red when the leader is down, and its tooltip names the leader, any downed, missing or off-map state, and the crew radio key. It clears on respawn and disconnect. Clicking it opens a picker of whom to track instead (#1302): any crewmate, or a member of the player's own faction, but not faction-wide for Vagrants, TSF contractors, PDV freemen and the Underground. A faction member with no crew opens it with the "Track a faction member" verb on their own body. The leader is always tracked; anyone else only while their suit sensors are set to coordinates, and as "?" otherwise. The server side is `WGRoundSetupSystem.Tracking`. Captains receive a non-modal bottom-right join-request card with Accept, Deny and Later; Later keeps the request in Who Can Join. Cards never take keyboard focus and stale role approvals are rejected. Crew purchases also initialize the normal shipyard sale service, so their owner can sell at a compatible dock without first buying another ship; occupancy and docking checks still apply.

Launched crews show how they are doing. Each spawned member's roster entry reads Alive, Critical, Dead or Missing (body deleted), crew details and the own-crew page show how many deployed members are alive, and crew rows replace the aboard count with a living count, red when nobody is left. The ship line rates the largest surviving grid against the largest deck seen since that ship was assigned: intact from 90%, damaged from 50%, wrecked below that, destroyed with no grid left. Statuses are sampled every two seconds and a change sends a snapshot. When every deployed member is down or the ship is wrecked or destroyed, the join and accept buttons show a warning and need a second press. Rules live in `WGCrewStatusPolicy`; the server side is `WGRoundSetupSystem.Status`.

Every scenario card, crew detail and crew row shows a colour-coded difficulty from `WGRoundSetupPolicy.Difficulty`: Ship and Faction Crew are Normal (green), and Crashlanded is Very Hard (orange). Easy (blue), Hard (yellow) and Impossible (red) exist for later scenarios.

Players already in the round can form or join a crew without respawning (live members). Crew Setup's Create tab offers them one choice, Formed Crew: it starts at once around the host's current character, with no launch or purchase, and picks up a ship from a member's deed under Your Ship. Live members can join Formed crews and launched Ship crews by request, invitation or open access; they take a free opening as a label only, keep their ID, job and gear, and get the crew radio, leader arrow, status tracking and crew ship access. Hosts can remove live members. Unspawned players join a Formed crew only once it has a ship to spawn on. Rules live in `WGRoundSetupPolicy.AllowsLiveMembers`; the server side is `WGRoundSetupSystem.Live`.

Hosts turn on Looking for Crew in Who Can Join. A crew shows as recruiting only while outsiders could take an opening (Public or Request access, late joining on, a free slot); recruiting crews sort to the top of every crew list with a slow pulsing border. Post for Crew sends a 200-character in-character posting, at most every 10 minutes, as a Crew Board chat line and a bottom-right card to every connected player outside a crew who could join it. The card's View opens the crew in Crew Setup; Mute sets the client setting `wg.round_setup.show_postings` to false. Postings go to the admin log, and `crewunpost <id>` withdraws one. The server side is `WGRoundSetupSystem.Postings`; the card is `WGCrewPostingCardSystem`.

The leader of a Ship crew can also be the AI of the ship they buy, and any other leader whose ship has an AI core can add one opening for its AI, which keeps ghosts out of the core. The crew's details and its row's tooltip say when the leader is the ship's AI. See the [ShipAi](../ShipAi/README.md) module; here the rules are in `WGRoundSetupSystem.ShipAi` and `WGShipScenarioSystem.ShipAi`.

Entry points: `WGRoundSetupSystem`, `GameTicker.RoundSetup`, `WGCrashScenarioSystem`, `WGShipScenarioSystem`, and the client Crew Setup window.

A broadcast queues every viewer's snapshot and sends at most 12 a tick, or as many as fit in 2 ms (`WGRoundSetupSystem.SendQueuedStates`), since each snapshot walks every lobby, its jobs and its members for that viewer. A viewer still queued from the last broadcast isn't queued twice; its snapshot is built when it is sent.

When a Ship crew's leader picks a vessel, its hull file starts parsing off the main thread (`WGShipScenarioSystem.PrepareHull`), and once the choice has stood for 3 seconds the hull is built a little a tick on a paused map of its own, so the launch only puts it in place. The round start launches its crews the same way. A launch before that does the rest of the work there and then. At most 12 hulls are kept ready, each used once; one goes when no crew wants it any more or after 10 minutes. `wg.perf.crew_hull_prebuild` turns the building off and keeps the parse.

A ship that finds no room at its start is refused without another try for 5 seconds, unless the leader picks another ship or start: each try loads the whole hull and deletes it again.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RoundSetup/GameTicker.RoundSetup.cs`](GameTicker.RoundSetup.cs)
- [`Content.Server/_WG/RoundSetup/NFAdventureRuleSystem.CrewPayment.cs`](NFAdventureRuleSystem.CrewPayment.cs)
- [`Content.Server/_WG/RoundSetup/RadioSystem.Crew.cs`](RadioSystem.Crew.cs)
- [`Content.Server/_WG/RoundSetup/ShuttleConsoleSystem.RoundSetup.cs`](ShuttleConsoleSystem.RoundSetup.cs)
- [`Content.Server/_WG/RoundSetup/WGCrashScenarioComponent.cs`](WGCrashScenarioComponent.cs)
- [`Content.Server/_WG/RoundSetup/WGCrashScenarioMachinerySystem.cs`](WGCrashScenarioMachinerySystem.cs)
- [`Content.Server/_WG/RoundSetup/WGCrashScenarioSystem.Countdown.cs`](WGCrashScenarioSystem.Countdown.cs)
- [`Content.Server/_WG/RoundSetup/WGCrashScenarioSystem.cs`](WGCrashScenarioSystem.cs)
- [`Content.Server/_WG/RoundSetup/WGCrashScenarioSystem.Effects.cs`](WGCrashScenarioSystem.Effects.cs)
- [`Content.Server/_WG/RoundSetup/WGCrashScenarioSystem.Equipment.cs`](WGCrashScenarioSystem.Equipment.cs)
- [`Content.Server/_WG/RoundSetup/WGCrashScenarioSystem.Flight.cs`](WGCrashScenarioSystem.Flight.cs)
- [`Content.Server/_WG/RoundSetup/WGCrewUnpostCommand.cs`](WGCrewUnpostCommand.cs)
- [`Content.Server/_WG/RoundSetup/WGPlayerCrewRadioComponent.cs`](WGPlayerCrewRadioComponent.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Broadcast.cs`](WGRoundSetupSystem.Broadcast.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Companies.cs`](WGRoundSetupSystem.Companies.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Contracts.cs`](WGRoundSetupSystem.Contracts.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.cs`](WGRoundSetupSystem.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Demo.cs`](WGRoundSetupSystem.Demo.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Factions.cs`](WGRoundSetupSystem.Factions.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Hangar.cs`](WGRoundSetupSystem.Hangar.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Live.cs`](WGRoundSetupSystem.Live.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Notifications.cs`](WGRoundSetupSystem.Notifications.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Payments.cs`](WGRoundSetupSystem.Payments.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Postings.cs`](WGRoundSetupSystem.Postings.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Roles.cs`](WGRoundSetupSystem.Roles.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Saved.cs`](WGRoundSetupSystem.Saved.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.ShipAccess.cs`](WGRoundSetupSystem.ShipAccess.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.ShipAi.cs`](WGRoundSetupSystem.ShipAi.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Ships.cs`](WGRoundSetupSystem.Ships.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Signals.cs`](WGRoundSetupSystem.Signals.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Spawning.cs`](WGRoundSetupSystem.Spawning.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Status.cs`](WGRoundSetupSystem.Status.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Titles.cs`](WGRoundSetupSystem.Titles.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Tracking.cs`](WGRoundSetupSystem.Tracking.cs)
- [`Content.Server/_WG/RoundSetup/WGRoundSetupSystem.Xenos.cs`](WGRoundSetupSystem.Xenos.cs)
- [`Content.Server/_WG/RoundSetup/WGSafeSpawnSystem.cs`](WGSafeSpawnSystem.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioComponent.cs`](WGShipScenarioComponent.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.Assignment.cs`](WGShipScenarioSystem.Assignment.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.Catalog.cs`](WGShipScenarioSystem.Catalog.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.cs`](WGShipScenarioSystem.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.Docking.cs`](WGShipScenarioSystem.Docking.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.Factions.cs`](WGShipScenarioSystem.Factions.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.Payments.cs`](WGShipScenarioSystem.Payments.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.Prepared.cs`](WGShipScenarioSystem.Prepared.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.Refunds.cs`](WGShipScenarioSystem.Refunds.cs)
- [`Content.Server/_WG/RoundSetup/WGShipScenarioSystem.ShipAi.cs`](WGShipScenarioSystem.ShipAi.cs)

### Shared

- [`Content.Shared/_WG/RoundSetup/WGCrashCountdownClock.cs`](../../../Content.Shared/_WG/RoundSetup/WGCrashCountdownClock.cs)
- [`Content.Shared/_WG/RoundSetup/WGCrashCountdownEvent.cs`](../../../Content.Shared/_WG/RoundSetup/WGCrashCountdownEvent.cs)
- [`Content.Shared/_WG/RoundSetup/WGCrewPostingEvent.cs`](../../../Content.Shared/_WG/RoundSetup/WGCrewPostingEvent.cs)
- [`Content.Shared/_WG/RoundSetup/WGCrewSignalEvent.cs`](../../../Content.Shared/_WG/RoundSetup/WGCrewSignalEvent.cs)
- [`Content.Shared/_WG/RoundSetup/WGCrewStatus.cs`](../../../Content.Shared/_WG/RoundSetup/WGCrewStatus.cs)
- [`Content.Shared/_WG/RoundSetup/WGCrewTrackEvents.cs`](../../../Content.Shared/_WG/RoundSetup/WGCrewTrackEvents.cs)
- [`Content.Shared/_WG/RoundSetup/WGFactionCrewPolicy.cs`](../../../Content.Shared/_WG/RoundSetup/WGFactionCrewPolicy.cs)
- [`Content.Shared/_WG/RoundSetup/WGRoundSetupCVars.cs`](../../../Content.Shared/_WG/RoundSetup/WGRoundSetupCVars.cs)
- [`Content.Shared/_WG/RoundSetup/WGRoundSetupMessages.cs`](../../../Content.Shared/_WG/RoundSetup/WGRoundSetupMessages.cs)
- [`Content.Shared/_WG/RoundSetup/WGRoundSetupPolicy.cs`](../../../Content.Shared/_WG/RoundSetup/WGRoundSetupPolicy.cs)
- [`Content.Shared/_WG/RoundSetup/WGSavedSetup.cs`](../../../Content.Shared/_WG/RoundSetup/WGSavedSetup.cs)
- [`Content.Shared/_WG/RoundSetup/WGShipCrewJobs.cs`](../../../Content.Shared/_WG/RoundSetup/WGShipCrewJobs.cs)

### Client

- [`Content.Client/_WG/RoundSetup/LobbyCharacterPreviewPanel.RoundSetup.cs`](../../../Content.Client/_WG/RoundSetup/LobbyCharacterPreviewPanel.RoundSetup.cs)
- [`Content.Client/_WG/RoundSetup/LobbyGui.RoundSetup.cs`](../../../Content.Client/_WG/RoundSetup/LobbyGui.RoundSetup.cs)
- [`Content.Client/_WG/RoundSetup/LobbyState.RoundSetup.cs`](../../../Content.Client/_WG/RoundSetup/LobbyState.RoundSetup.cs)
- [`Content.Client/_WG/RoundSetup/PickerWindow.RoundSetup.cs`](../../../Content.Client/_WG/RoundSetup/PickerWindow.RoundSetup.cs)
- [`Content.Client/_WG/RoundSetup/WGCrashCountdownHud.cs`](../../../Content.Client/_WG/RoundSetup/WGCrashCountdownHud.cs)
- [`Content.Client/_WG/RoundSetup/WGCrashCountdownHudSystem.cs`](../../../Content.Client/_WG/RoundSetup/WGCrashCountdownHudSystem.cs)
- [`Content.Client/_WG/RoundSetup/WGCrewHudSystem.cs`](../../../Content.Client/_WG/RoundSetup/WGCrewHudSystem.cs)
- [`Content.Client/_WG/RoundSetup/WGCrewLocatorHud.cs`](../../../Content.Client/_WG/RoundSetup/WGCrewLocatorHud.cs)
- [`Content.Client/_WG/RoundSetup/WGCrewPostingCardSystem.cs`](../../../Content.Client/_WG/RoundSetup/WGCrewPostingCardSystem.cs)
- [`Content.Client/_WG/RoundSetup/WGCrewTrackPicker.cs`](../../../Content.Client/_WG/RoundSetup/WGCrewTrackPicker.cs)
- [`Content.Client/_WG/RoundSetup/WGFadingScrollContainer.cs`](../../../Content.Client/_WG/RoundSetup/WGFadingScrollContainer.cs)
- [`Content.Client/_WG/RoundSetup/WGLobbyLayout.cs`](../../../Content.Client/_WG/RoundSetup/WGLobbyLayout.cs)
- [`Content.Client/_WG/RoundSetup/WGRecruitingGlow.cs`](../../../Content.Client/_WG/RoundSetup/WGRecruitingGlow.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundJoinChoiceWindow.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundJoinChoiceWindow.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupClientSystem.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupClientSystem.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupCrewRow.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupCrewRow.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupLobbyPanel.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupLobbyPanel.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupOptionButton.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupOptionButton.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupUIController.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupUIController.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Descriptions.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Descriptions.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Identity.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Identity.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Invitations.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Invitations.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Layout.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Layout.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Live.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Live.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Loadouts.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Loadouts.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Payments.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Payments.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Preview.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Preview.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Refresh.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Refresh.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Roles.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Roles.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Saved.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Saved.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.ScenarioColumns.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.ScenarioColumns.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.ShipName.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.ShipName.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Ships.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Ships.cs)
- [`Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Status.cs`](../../../Content.Client/_WG/RoundSetup/WGRoundSetupWindow.Status.cs)
- [`Content.Client/_WG/RoundSetup/WGScenarioDifficultyLabel.cs`](../../../Content.Client/_WG/RoundSetup/WGScenarioDifficultyLabel.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RoundSetup/CrashCountdownTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/CrashCountdownTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/CrashEffectsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/CrashEffectsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/CrashEquipmentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/CrashEquipmentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/CrashPocketTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/CrashPocketTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/CrashScenarioTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/CrashScenarioTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/CrewAiBodyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/CrewAiBodyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/CrewLoadoutTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/CrewLoadoutTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupDemoTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupDemoTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupUiTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupUiTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupUiTest.JoinAsRank.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupUiTest.JoinAsRank.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupUiTest.Refresh.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupUiTest.Refresh.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupUiTest.TitleCase.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/RoundSetupUiTest.TitleCase.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.CivilFactions.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.CivilFactions.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.Departure.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.Departure.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.Expeditions.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.Expeditions.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.Payments.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.Payments.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.Sales.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/ShipScenarioTest.Sales.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGCrewRadioTestSystem.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGCrewRadioTestSystem.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGCrewTrackFactionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGCrewTrackFactionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupEligibilityTestSystem.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupEligibilityTestSystem.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Broadcast.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Broadcast.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Burst.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Burst.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Comms.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Comms.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Cyborg.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Cyborg.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.FactionPay.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.FactionPay.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Factions.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Factions.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Hulls.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Hulls.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Live.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Live.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Payments.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Payments.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Shards.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.Shards.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipAi.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipAi.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipAiCompany.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipAiCompany.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipAiSale.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipAiSale.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipAssignment.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipAssignment.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipClaim.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGRoundSetupLobbyTest.ShipClaim.cs)
- [`Content.IntegrationTests/Tests/_WG/RoundSetup/WGSafeSpawnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RoundSetup/WGSafeSpawnTest.cs)

### Unit tests

- [`Content.Tests/_WG/RoundSetup/WGCrashCountdownClockTest.cs`](../../../Content.Tests/_WG/RoundSetup/WGCrashCountdownClockTest.cs)
- [`Content.Tests/_WG/RoundSetup/WGCrewRecruitingPolicyTest.cs`](../../../Content.Tests/_WG/RoundSetup/WGCrewRecruitingPolicyTest.cs)
- [`Content.Tests/_WG/RoundSetup/WGCrewStatusPolicyTest.cs`](../../../Content.Tests/_WG/RoundSetup/WGCrewStatusPolicyTest.cs)
- [`Content.Tests/_WG/RoundSetup/WGFactionCrewPolicyTest.cs`](../../../Content.Tests/_WG/RoundSetup/WGFactionCrewPolicyTest.cs)
- [`Content.Tests/_WG/RoundSetup/WGRoundSetupPolicyTest.cs`](../../../Content.Tests/_WG/RoundSetup/WGRoundSetupPolicyTest.cs)
- [`Content.Tests/_WG/RoundSetup/WGRoundSetupRolePolicyTest.cs`](../../../Content.Tests/_WG/RoundSetup/WGRoundSetupRolePolicyTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RoundSetup/crash.yml`](../../../Resources/Prototypes/_WG/RoundSetup/crash.yml)
- [`Resources/Prototypes/_WG/RoundSetup/crash_effects.yml`](../../../Resources/Prototypes/_WG/RoundSetup/crash_effects.yml)
- [`Resources/Prototypes/_WG/RoundSetup/loadout_groups.yml`](../../../Resources/Prototypes/_WG/RoundSetup/loadout_groups.yml)
- [`Resources/Prototypes/_WG/RoundSetup/radio.yml`](../../../Resources/Prototypes/_WG/RoundSetup/radio.yml)
- [`Resources/Prototypes/_WG/RoundSetup/ship.yml`](../../../Resources/Prototypes/_WG/RoundSetup/ship.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RoundSetup/countdown-hud.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/countdown-hud.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/crash-effects.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/crash-effects.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/crash.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/crash.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/crew-comms.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/crew-comms.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/crew-status.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/crew-status.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/doomed.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/doomed.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/faction-crew.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/faction-crew.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/flow.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/flow.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/home.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/home.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/join-flow.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/join-flow.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/lobby-panel.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/lobby-panel.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/preview.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/preview.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/recruiting.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/recruiting.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/round-setup.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/round-setup.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/server.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/server.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/ship-ai.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/ship-ai.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/ship-assignment.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/ship-assignment.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/ship.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/ship.ftl)
- [`Resources/Locale/en-US/_WG/RoundSetup/wizard.ftl`](../../../Resources/Locale/en-US/_WG/RoundSetup/wizard.ftl)

### Tools

- [`Tools/_WG/RoundSetup/README.md`](../../../Tools/_WG/RoundSetup/README.md)
- [`Tools/_WG/RoundSetup/start-test-host.ps1`](../../../Tools/_WG/RoundSetup/start-test-host.ps1)

## Non-modular edits

- [`Content.Client/Lobby/LobbyState.cs`](../../../Content.Client/Lobby/LobbyState.cs)
  - the normal jobs picker is managed by the Round Setup lobby partial
  - the preparation header supplies its own lobby context
  - keep room for the crew browser at 720p
  - the responsive layout owns the dock size
  - the primary action handles readiness and crew membership together
  - the primary action owns readiness instead of a toggle subscription
  - release live crew updates and the normal job picker
  - the lobby directly handles normal joining or opens the player's crew
  - keep crew management available while normal late join is disabled
  - synchronize direct joining and crew membership with lobby readiness
- [`Content.Client/Lobby/UI/LobbyGui.xaml`](../../../Content.Client/Lobby/UI/LobbyGui.xaml)
  - roundSetup namespace mounts the live player lobby browser
  - retain the repository lobby menu and hero with dedicated crew and ready actions
- [`Content.Client/Lobby/UI/LobbyGui.xaml.cs`](../../../Content.Client/Lobby/UI/LobbyGui.xaml.cs)
  - unify character and crew preparation controls
  - expose group setup before the round starts
  - character editing clears crew readiness too
  - Join no longer toggles, but character edits still clear pregame readiness
- [`Content.Client/Options/UI/EscapeMenu.xaml`](../../../Content.Client/Options/UI/EscapeMenu.xaml): hosts can manage admission and survivors after spawning
- [`Content.Client/UserInterface/BoundKeyHelpers.cs`](../../../Content.Client/UserInterface/BoundKeyHelpers.cs): a menu button with no key, such as crew setup, has no function to look up
- [`Content.Client/UserInterface/Systems/Alerts/Widgets/AlertsUI.xaml.cs`](../../../Content.Client/UserInterface/Systems/Alerts/Widgets/AlertsUI.xaml.cs): The crew locator shares this column and isn't an AlertControl.
- [`Content.Client/UserInterface/Systems/EscapeMenu/EscapeUIController.cs`](../../../Content.Client/UserInterface/Systems/EscapeMenu/EscapeUIController.cs): manage the player lobby during the round
- [`Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml`](../../../Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml): open crew setup from the gameplay toolbar
- [`Content.IntegrationTests/Tests/_NF/ShipyardTests.cs`](../../../Content.IntegrationTests/Tests/_NF/ShipyardTests.cs): deliberately discounted test vessels are not production catalog prices
- [`Content.Server/_Battlefield14/FactionTracking/FactionTrackingSystem.cs`](../../_Battlefield14/FactionTracking/FactionTrackingSystem.cs): count faction crews by their validated setup job without changing saved preferences
- [`Content.Server/_NF/GameRule/NfAdventureRuleSystem.cs`](../../_NF/GameRule/NfAdventureRuleSystem.cs): a crew ship share left their bank before this balance
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs)
  - read before the deed goes
  - a crew lets go of a ship its owner unassigned
- [`Content.Server/GameTicking/GameTicker.Spawning.cs`](../../GameTicking/GameTicker.Spawning.cs)
  - ordinary joining excludes private scenario stations
  - explicit Normal choices share the regular job allocation
  - authorize the assigned group member while preserving the saved profile
  - require authenticated scenario membership on every spawn path
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs): show the private crew channel name
- [`Content.Server/Shuttles/Systems/ShuttleConsoleSystem.cs`](../../Shuttles/Systems/ShuttleConsoleSystem.cs)
  - failed scenario helms reject pilots until the crash is complete.
  - scenario crew admission is independent of helm power
- [`Content.Server/Station/Systems/StationJobsSystem.cs`](../../Station/Systems/StationJobsSystem.cs): private scenario stations stay out of the late-join job list
- [`Content.Shared/CCVar/CCVars.Game.cs`](../../../Content.Shared/CCVar/CCVars.Game.cs): give players six minutes to configure and join scenario lobbies.
- [`Resources/ConfigPresets/_Mono/monolithCore.toml`](../../../Resources/ConfigPresets/_Mono/monolithCore.toml): keep the Monolith preset's pregame setup window at six minutes.
- [`Resources/Prototypes/Loadouts/role_loadouts.yml`](../../../Resources/Prototypes/Loadouts/role_loadouts.yml)
  - hardsuits in the same group as the coats, so only one fills the slot
  - HUD glasses in the same group as the plain ones
  - ship crews take this job, so it also gets the survival box and the tools

<!-- WOLFGATE-GENERATED END -->
