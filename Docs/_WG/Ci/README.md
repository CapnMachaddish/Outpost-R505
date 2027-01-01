# Ci

Repository tooling run by GitHub Actions; nothing in game.

- `validate-schema/action.yml` runs Paul Ritter's v1 YAML validator directly on the runner with Python and
  Yamale. The map and attribution workflows supply their own schema, path pattern and custom validators.
  Both use strict validation and can run when Docker Hub is unavailable.
- `modules.py` checks the module rules in `AGENTS.md` and generates the module READMEs and `Docs/_WG/NONMODULAR.md`
  (`--write`, `--check`, `--pr-check <ref>`), and lists the modules that match some words (`--find`). `--pr-check` requires markers only in files under the licenses listed
  in `modules.yml` (Starlight and MPL-2.0); `mpl-2.0.txt` lists the inherited MPL-2.0 files, found from Monolith's
  SPDX headers before its #2749 removed them and the files it added after that. `modules.yml` also lists the
  modules outside `_WG` and the edits that can't hold a marker. `test_modules.py` tests `--pr-check` and `--find` in throwaway
  repositories. `.github/workflows/wg-modules.yml` runs all three on every pull request. `--pr-check` compares the
  base with `HEAD`; `--head <ref>` checks another commit, which `Tools/_WG/DevCycle/preflight.py` uses to check
  uncommitted work.
- `test_merge.py` merges the pull requests given to a manual publish run onto the checkout before packaging, and
  records the result in `Resources/Symphony/testmerges.json` and the build's version suffix.
- `Content.Packaging` leaves the game's `.pdb` files out of the client download and puts them in every server package
  in `release/`, under `ClientSymbols`. Package the server first, then the client with `--no-wipe-release`, as the
  publish workflow does. A player's log names the methods in a stack trace but has no file or line numbers. The
  `.pdb` files give the file and line range of a named method, not the line that threw. A dev server's own client
  download keeps its `.pdb` files.
- `actions_discord_main_red.py` posts to Discord when a Build & Test Debug run on `main` fails, with the failed
  tests or the build errors and the commit `main` has been failing since, and once more when `main` passes again
  (`.github/workflows/wg-main-red.yml`). It posts to the webhook in the secret `MAIN_RED_DISCORD_WEBHOOK`, or to the
  pull request channel's when that is not set. `test_actions_discord_main_red.py` tests it.
- `actions_discord_pr_notify.py` posts a Discord embed when a pull request is opened, reopened, marked ready, merged
  or closed (`.github/workflows/discord-pr-notify.yml`).
- `.github/workflows/build-test-debug.yml` builds once in its `compile` job and hands the test binaries to nine
  shards. `shards.py` plans the shards from the NUnit XML of recent runs on main and writes `shards.json`, which the
  workflow reads: test groups (`_WG.<Module>`, else the first namespace or class under `Tests`) are packed to about
  equal time, with at most a third above the average test count, since memory grows with the tests a host has
  run. The `rest` shard runs every test no other shard names, so new modules always run, and it grows with every
  module added. A shard that runs past 1.6 times its planned minutes puts a "Shard plan is stale" warning on the
  run: rerun `python Tools/_WG/Ci/shards.py` and commit `shards.json`. Do it in a pull request that changes nothing
  else: a new plan changes which tests share a host, and a test that depends on what ran before it can start
  failing.
- The Shipyard tests, which buy and check every vessel, are left out of those shards. `shard_matrix.py` adds them
  as a tenth shard, `shipyard`, to a pull request that changes ship grids, `_WG` or entity prototypes, shipyard
  code, or the test workflow itself; a pull request whose files can't be listed gets it too. It runs from the
  compile job's binaries and has no planned minutes. `test_shard_matrix.py` tests the path list, and
  `wg-modules.yml` runs it.
- A push to `main` never cancels the Build & Test Debug run in progress there. The run finishes, and the merges that
  landed meanwhile share one run after it, so `Tools/_WG/DevCycle/ci_failures.py` has a complete result on `main` to
  compare a pull request with. It costs roughly 700 to 1,000 more runner-minutes a day than cancelling did.
- `.github/workflows/test-packaging.yml` packages the server for `win-x64`, the platform the server runs on, then
  the client, and loads that client on the official engine.
- `.github/workflows/build-map-renderer.yml` builds the renderer in Debug once and runs that build. The job fails
  when the renderer does not build or start, or when a render throws.
- `.github/workflows/wg-tests-ran.yml` runs on every edit of a ready pull request against `main` and fails when the
  head commit has no Build & Test Debug run. Changing a pull request's base starts no run, so without it a
  retargeted pull request shows lint results only.
- `build_warnings.py` fails a pull request whose build gives a Wolfgate file a compiler or analyzer warning it didn't have.
  The ones left over are counted by file and code in `build_warnings.json`. Fix a new warning. The one to record is
  use of a type the engine has made obsolete while upstream's own code still needs it. After clearing old ones, take
  `build-warnings` from the run's artifacts and record the lower counts with `build_warnings.py build-warnings.log --write`.
  Upstream files aren't checked. The ported arcade emulator (`Content.Client/_WG/MameArcade/Engine/.editorconfig`) and
  the test projects turn off the codes that don't suit them.
- Each shard caps the test host's GC heap at 10.5 GiB and adds 6 GB of swap, so a shard outgrowing its 16 GB runner
  fails a named test instead of losing the runner. `memory_watch.sh` prints the runner's memory into the job log every minute, and
  `WGTestMemoryLog` writes the host's memory after every test to `memory.tsv` in the shard's NUnit artifact.
- A shard whose tests fail runs the failed tests again, alone, in a new test host (`retry_failed.py`). A test that
  passes the second time failed by chance, or depends on what ran before it: the shard passes, the run carries a
  "Failed, then passed alone" warning naming the test, and the shard uploads a `flaky-tests-<shard>` artifact. A
  test that fails again fails the shard. Nothing is run again when the run crashed or hung, when more than five
  tests failed, or when a failed test is in a test file the pull request changes; those fail as before.
  `test_retry_failed.py` tests these rules, and `wg-modules.yml` runs it.
- `flaky_tests.py` counts those records by test over the last 14 days. `.github/workflows/wg-flaky-tests.yml` runs
  it once a day with `--issue`, which rewrites the issue "Tests That Fail by Chance". The second run only keeps such
  a test from blocking other work; the issue is the list of tests to fix.

Its marked edits are the publish workflows, the separate Wolfgate changelog (`Resources/Changelog/Wolfgate.yml`,
entry ids from 100000), which `publish-changelog.yml` posts to Discord, and the credits workflow, which adds
Monolith's and Wolfgate's contributors to `Resources/Credits/GitHub.txt` and keeps everyone it already names.

`changelog.yml` runs after every merge into `main`, and every hour to add what a failed run left out; GitHub starts
the hourly run hours late. It adds an entry for each pull request merged into `main` since the newest entry and
pushes them as one commit (`Tools/changelog/changelog.js`; `test_changelog.js` tests it). Runs wait for each other,
and a waiting run gives way to a newer one, so merges close together show a cancelled run and lose no entry. It
can also be started by hand from the Actions tab. It pushes with the deploy key in the secret
`CHANGELOG_DEPLOY_KEY`, or with the built-in token when that is not set. A ruleset on `main` that requires a pull
request or a status check refuses the built-in token; it can exempt the deploy key.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Ci/WGLobbyScreenResetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ci/WGLobbyScreenResetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ci/WGRoundMapStationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ci/WGRoundMapStationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ci/WGStaleSpriteBounds.cs`](../../../Content.IntegrationTests/Tests/_WG/Ci/WGStaleSpriteBounds.cs)
- [`Content.IntegrationTests/Tests/_WG/Ci/WGStaleSpriteBoundsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ci/WGStaleSpriteBoundsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ci/WGTestMemoryLog.cs`](../../../Content.IntegrationTests/Tests/_WG/Ci/WGTestMemoryLog.cs)

### Tools

- [`Tools/_WG/Ci/actions_changelogs_since_last_run.py`](../../../Tools/_WG/Ci/actions_changelogs_since_last_run.py)
- [`Tools/_WG/Ci/actions_discord_main_red.py`](../../../Tools/_WG/Ci/actions_discord_main_red.py)
- [`Tools/_WG/Ci/actions_discord_pr_notify.py`](../../../Tools/_WG/Ci/actions_discord_pr_notify.py)
- [`Tools/_WG/Ci/build_warnings.json`](../../../Tools/_WG/Ci/build_warnings.json)
- [`Tools/_WG/Ci/build_warnings.py`](../../../Tools/_WG/Ci/build_warnings.py)
- [`Tools/_WG/Ci/flaky_tests.py`](../../../Tools/_WG/Ci/flaky_tests.py)
- [`Tools/_WG/Ci/memory_watch.sh`](../../../Tools/_WG/Ci/memory_watch.sh)
- [`Tools/_WG/Ci/modules.py`](../../../Tools/_WG/Ci/modules.py)
- [`Tools/_WG/Ci/modules.yml`](../../../Tools/_WG/Ci/modules.yml)
- [`Tools/_WG/Ci/mpl-2.0.txt`](../../../Tools/_WG/Ci/mpl-2.0.txt)
- [`Tools/_WG/Ci/publish_github_artifact.py`](../../../Tools/_WG/Ci/publish_github_artifact.py)
- [`Tools/_WG/Ci/retry_failed.py`](../../../Tools/_WG/Ci/retry_failed.py)
- [`Tools/_WG/Ci/shard_matrix.py`](../../../Tools/_WG/Ci/shard_matrix.py)
- [`Tools/_WG/Ci/shards.json`](../../../Tools/_WG/Ci/shards.json)
- [`Tools/_WG/Ci/shards.py`](../../../Tools/_WG/Ci/shards.py)
- [`Tools/_WG/Ci/test_actions_discord_main_red.py`](../../../Tools/_WG/Ci/test_actions_discord_main_red.py)
- [`Tools/_WG/Ci/test_changelog.js`](../../../Tools/_WG/Ci/test_changelog.js)
- [`Tools/_WG/Ci/test_merge.py`](../../../Tools/_WG/Ci/test_merge.py)
- [`Tools/_WG/Ci/test_modules.py`](../../../Tools/_WG/Ci/test_modules.py)
- [`Tools/_WG/Ci/test_retry_failed.py`](../../../Tools/_WG/Ci/test_retry_failed.py)
- [`Tools/_WG/Ci/test_shard_matrix.py`](../../../Tools/_WG/Ci/test_shard_matrix.py)
- [`Tools/_WG/Ci/validate-schema/action.yml`](../../../Tools/_WG/Ci/validate-schema/action.yml)

## Non-modular edits

- [`.github/mapchecker/mapchecker.py`](../../../.github/mapchecker/mapchecker.py)
  - was _Goob/Entities, which doesn't exist
  - Wolfgate entities sit in module folders
  - those ships are in _WG now, listed below
  - Wolfgate vessels and map prototypes sit in module folders
- [`.github/workflows/build-map-renderer.yml`](../../../.github/workflows/build-map-renderer.yml)
  - render only when the renderer, client drawing code or the engine changes
  - v4.2.2 runs on a Node version GitHub dropped
  - v4.1.0 runs on a Node version GitHub dropped
  - build Debug once; the run step used to build Debug again after a Release build nothing ran
  - a placeholder job that took a runner and reused the main test workflow's check name
- [`.github/workflows/build-test-debug.yml`](../../../.github/workflows/build-test-debug.yml)
  - a run on main finishes, so main always has a recent complete result; merges that land meanwhile share the next run
  - build once and hand the test binaries and the shard plan to the shards
  - v4.2.2 runs on a Node version GitHub dropped
  - v4.1.0 runs on a Node version GitHub dropped
  - v4 runs on a Node version GitHub dropped
  - split the integration tests over nine runners; each runs one shard of the plan in shards.json
  - the compile job built once; shards unpack its binaries
  - unit tests run once, on the shard the plan gives them
  - the step below reads how this one ended
  - a failure is decided by the step below, which runs the failed tests again
  - run one shard of the plan, with a hang timeout, a GC heap cap and memory logs
  - a failed test runs again alone; one that then passes failed by chance and is recorded, not failed
  - one artifact per shard
  - a pull request can't add warnings to Wolfgate files
  - report failure instead of skipping when a shard fails or times out; a run a new push cancelled reports nothing
- [`.github/workflows/changelog.yml`](../../../.github/workflows/changelog.yml)
  - after each merge and every hour, one commit for the pull requests merged since the newest entry
  - built-in token instead of bot PAT
  - Wolfgate's changelog; Monolith.yml holds the entries inherited from Monolith.
  - keep our ids above Monolith's so the client's read marker follows this file.
  - the branch this runs on, main unless started by hand on another; was PR_NUMBER
  - v3 runs on a Node version GitHub dropped
  - the branch's newest commit, so a run that waited reads the entries pushed before it
  - fetch and push with the deploy key when there is one
  - its "added" output lists the pull requests that got an entry
  - one commit for the run, and a failed push fails the run
- [`.github/workflows/check-crlf.yml`](../../../.github/workflows/check-crlf.yml): v4.2.2 runs on a Node version GitHub dropped
- [`.github/workflows/discord-pr-notify.yml`](../../../.github/workflows/discord-pr-notify.yml): v4 runs on a Node version GitHub dropped
- [`.github/workflows/labeler-conflict.yml`](../../../.github/workflows/labeler-conflict.yml)
  - on pull_request_target the ref is the base branch, so every PR shared one group and cancelled the others
  - default token permissions are read-only
  - v3.0.0 runs on a Node version GitHub dropped
- [`.github/workflows/labeler-needsreview.yml`](../../../.github/workflows/labeler-needsreview.yml)
  - on pull_request_target the ref is the base branch, so every PR shared one group and cancelled the others
  - default token permissions are read-only
- [`.github/workflows/labeler-pr.yml`](../../../.github/workflows/labeler-pr.yml)
  - on pull_request_target the ref is the base branch, so every PR shared one group and cancelled the others
  - v5 runs on a Node version GitHub dropped
- [`.github/workflows/labeler-review.yml`](../../../.github/workflows/labeler-review.yml)
  - our repo
  - v3 runs on a Node version GitHub dropped
  - our team, was content-maintainers,junior-maintainers
- [`.github/workflows/labeler-size.yml`](../../../.github/workflows/labeler-size.yml)
  - on pull_request_target the ref is the base branch, so every PR shared one group and cancelled the others
  - default token permissions are read-only
  - v0.5.5 runs on a Node version GitHub dropped
- [`.github/workflows/labeler-untriaged.yml`](../../../.github/workflows/labeler-untriaged.yml): default token permissions are read-only
- [`.github/workflows/nf-mapchecker.yml`](../../../.github/workflows/nf-mapchecker.yml)
  - Wolfgate entities, vessels and map prototypes, which sit in module folders
  - Wolfgate ship grids
  - v3 runs on a Node version GitHub dropped
- [`.github/workflows/no-submodule-update.yml`](../../../.github/workflows/no-submodule-update.yml)
  - rerun when labels change so an Engine Update label clears the check
  - deliberate engine bumps carry the Engine Update label
- [`.github/workflows/prtitlecase.yml`](../../../.github/workflows/prtitlecase.yml)
  - built-in token instead of bot PAT
  - needed since the built-in token replaces the bot PAT
  - v3 runs on a Node version GitHub dropped
  - GITHUB_TOKEN is used instead, no PAT needed
- [`.github/workflows/publish-changelog.yml`](../../../.github/workflows/publish-changelog.yml)
  - re-enabled, posts the Wolfgate changelog
  - v4.2.2 runs on a Node version GitHub dropped
- [`.github/workflows/publish.yml`](../../../.github/workflows/publish.yml)
  - manual-only publishing
  - test merge, request id and fork id inputs
  - was true; a killed run could leave a half-registered version
  - artifact and pull request access
  - paramiko/lxml no longer needed by the publish script
  - v4.2.2 runs on a Node version GitHub dropped
  - full history for test merges
  - test merge step
  - v4.1.0 runs on a Node version GitHub dropped
  - engine tag fetch removed
  - only the platform the server runs on. Add e.g. `--platform linux-x64` if a Linux host ever joins.
  - CDN pulls a build artifact, replacing publish_multi_request.py
  - v4 runs on a Node version GitHub dropped
  - a test merge or test fork build is not a release of main, so its entries are not announced
  - Wolfgate copy that also posts Wolfgate.yml
- [`.github/workflows/rsi-diff.yml`](../../../.github/workflows/rsi-diff.yml)
  - github.ref is main for every pull request here, so they cancelled each other
  - v4.2.2 runs on a Node version GitHub dropped
  - v1 runs on a Node version GitHub dropped
- [`.github/workflows/test-packaging.yml`](../../../.github/workflows/test-packaging.yml)
  - prototype and map edits don't change packaging; build files do
  - v4.2.2 runs on a Node version GitHub dropped
  - v4.1.0 runs on a Node version GitHub dropped
  - package win-x64 only, the platform the server runs on; the other three took five minutes a run
- [`.github/workflows/update-credits.yml`](../../../.github/workflows/update-credits.yml)
  - was Monolith-Station/Monolith
  - the pull request step pushes a branch and opens a pull request with the built-in token
  - v4.2.2 runs on a Node version GitHub dropped
  - the script reads the current list, so it writes a temporary file first
  - v5 runs on a Node version GitHub dropped
  - was Monolith's bot account
- [`.github/workflows/validate-rgas.yml`](../../../.github/workflows/validate-rgas.yml)
  - was main, staging and stable; the last two were never branches here
  - v4.2.2 runs on a Node version GitHub dropped
  - run the same validator without pulling its base image from Docker Hub
- [`.github/workflows/validate-rsis.yml`](../../../.github/workflows/validate-rsis.yml)
  - was main, staging and stable; the last two were never branches here
  - v4.2.2 runs on a Node version GitHub dropped
  - v3 runs on a Node version GitHub dropped
- [`.github/workflows/validate_mapfiles.yml`](../../../.github/workflows/validate_mapfiles.yml)
  - was main, staging and stable; the last two were never branches here
  - v4.2.2 runs on a Node version GitHub dropped
  - run the same validator without pulling its base image from Docker Hub
- [`.github/workflows/wg-flaky-tests.yml`](../../../.github/workflows/wg-flaky-tests.yml): keeps the issue "Tests That Fail by Chance" up to date from the records the test shards upload
- [`.github/workflows/wg-main-red.yml`](../../../.github/workflows/wg-main-red.yml): posts to Discord when a Build & Test Debug run on main fails, and once when main passes again
- [`.github/workflows/wg-modules.yml`](../../../.github/workflows/wg-modules.yml)
  - checks the module docs and non-modular edits with Tools/_WG/Ci/modules.py (see AGENTS.md)
  - v4.2.2 runs on a Node version GitHub dropped
  - v3 runs on a Node version GitHub dropped
  - tests for modules.py's pull request check
  - tests for what the test workflow runs again and what it counts as passed
  - tests for which merged pull requests the changelog run adds, and what an entry holds
  - tests for which changes add the Shipyard shard to the test run
  - edits to Starlight and MPL-2.0 files need markers; runs even when the checks above failed
  - tests for what the main-is-red alert reads from a log and posts
- [`.github/workflows/wg-tests-ran.yml`](../../../.github/workflows/wg-tests-ran.yml): fails a ready pull request against main whose head commit was never built and tested
- [`.github/workflows/yaml-linter.yml`](../../../.github/workflows/yaml-linter.yml)
  - was main, staging and stable; the last two were never branches here
  - v4.2.2 runs on a Node version GitHub dropped
  - v4.1.0 runs on a Node version GitHub dropped
- [`.gitignore`](../../../.gitignore): written by Tools/_WG/Ci/test_merge.py in a test merge build; never committed
- [`Content.Client/Atmos/EntitySystems/AtmosPipeLayersSystem.cs`](../../../Content.Client/Atmos/EntitySystems/AtmosPipeLayersSystem.cs): SetBaseRsi leaves layer bounds stale, tripping the client's bounds assert
- [`Content.Client/Doors/DoorSystem.cs`](../../../Content.Client/Doors/DoorSystem.cs): SetBaseRsi leaves layer bounds stale, tripping the client's bounds assert
- [`Content.IntegrationTests/Content.IntegrationTests.csproj`](../../../Content.IntegrationTests/Content.IntegrationTests.csproj): tests write prototype ids out, and make prototypes and patterns on the spot
- [`Content.IntegrationTests/Tests/EntityTest.cs`](../../../Content.IntegrationTests/Tests/EntityTest.cs)
  - in slices, as the different-maps test; all at once ran the 16 GB runner out of memory
  - timed progress of the spawn-all slices, so a slow core shard shows where the time goes
- [`Content.IntegrationTests/Tests/Networking/SimplePredictReconcileTest.cs`](../../../Content.IntegrationTests/Tests/Networking/SimplePredictReconcileTest.cs)
  - send states on the tick thread so none reaches the client a tick late and short its buffer
  - restore for the next test on this pair
- [`Content.MapRenderer/Program.cs`](../../../Content.MapRenderer/Program.cs)
  - a render that throws fails the process once every map is tried; each was `continue`
  - GitHub drops the set-output command; outputs go in a file
- [`Content.Packaging/ClientPackaging.cs`](../../../Content.Packaging/ClientPackaging.cs)
  - the client download leaves its debug files out; the server package keeps them
  - sizes for the log, and the debug files for server packages made before the client
  - keep the client's debug files in the server package of the same build
  - a dev server's client keeps its debug files
  - leave the debug files out of the client download
  - was the same three names written out
- [`Content.Packaging/ServerPackaging.cs`](../../../Content.Packaging/ServerPackaging.cs): a hybrid ACZ build packages the client before the server
- [`Content.Server.Database/Content.Server.Database.csproj`](../../../Content.Server.Database/Content.Server.Database.csproj): lifts the vulnerable 9.0.0 the design tools ask for
- [`Content.Tests/Content.Tests.csproj`](../../../Content.Tests/Content.Tests.csproj): tests write prototype ids out, and make prototypes and patterns on the spot
- [`Directory.Packages.props`](../../../Directory.Packages.props): pinned past the known vulnerabilities in what the EF Core design tools pull in
- [`Pow3r/Pow3r.csproj`](../../../Pow3r/Pow3r.csproj): old .NET Core packages its graphics libraries name; this developer tool never ships
- [`Resources/Prototypes/Maps/debug.yml`](../../../Resources/Prototypes/Maps/debug.yml): dev_map.yml names its station grid NFDev; under the old key, Dev, a round on this map had no station
- [`Tools/changelog/changelog.js`](../../../Tools/changelog/changelog.js)
  - was getHighestCLNumber() + 1
  - new entry ids never go below CHANGELOG_START_ID
  - an empty file counts as no entries, was data = yaml.load(file);
  - keep the top-level keys other than Entries (Order, Name, AdminOnly)
  - header kept, was "Entries:\n" + yaml.dump(data.Entries, ...)
  - with no PR_NUMBER, add every pull request merged into CHANGELOG_BASE since the newest entry
- [`Tools/dump_github_contributors.ps1`](../../../Tools/dump_github_contributors.ps1)
  - credit Monolith's and Wolfgate's contributors, and keep everyone the credits file already names
  - Sort-object -Unique, since a replaced name can match one the credits file already names
- [`Tools/publish_multi_request.py`](../../../Tools/publish_multi_request.py): Wolfgate CDN and fork ID

<!-- WOLFGATE-GENERATED END -->
