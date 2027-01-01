# DevCycle

The path a change takes from a worktree to `main`, and the tools for each step. Nothing in game.

- `Tools/_WG/DevCycle/preflight.py` runs the quick pull request checks on the work in a checkout, committed or not,
  and lists the workflows the change starts. Commit a merge of `main` before running it: until then it counts
  everything the merge brought in as the branch's own change and takes minutes.
- The `pre-push` git hook is optional. `python BuildChecker/git_helper.py --pre-push` installs it for every worktree of the
  clone at once; delete `pre-push` from the clone's `.git/hooks` to remove it. It runs `preflight.py --committed` before
  every push, which takes about a minute on Windows, and stops the push when a check fails. `git push --no-verify` skips it.
  With uncommitted changes it checks only markers and line endings. It skips itself, and says so, when Python or PyYAML is
  missing, when the branch's `preflight.py` is missing or too old, or when what is pushed isn't what is checked out.
  `test_git_hooks.py` tests the hook and its installer.
- `Tools/_WG/DevCycle/ci_failures.py` says why a pull request is red and whether `main` fails the same way.
- `Tools/_WG/DevCycle/worktrees.py` lists the worktrees with their pull requests and removes the finished ones.

## The cycle

| Step | Do | With |
|---|---|---|
| 1. Start | A worktree and a branch cut from `origin/main` | `git worktree add -b <branch> <folder> origin/main` |
| 2. Build | Only when the change needs a build or a test run | `git submodule update --init --recursive` once; `test.ps1` builds before it runs |
| 3. Test | The tests of the modules the branch touches | `Tools/_WG/Testing/test.ps1 -Changed` |
| 4. Check | The checks that need no build | `python Tools/_WG/DevCycle/preflight.py` |
| 5. Push | Once, with the work finished | A draft pull request while more pushes are coming |
| 6. Read CI | Failed tests, and whether `main` has them too | `python Tools/_WG/DevCycle/ci_failures.py <pr>` |
| 7. Clean up | After the merge | `python Tools/_WG/DevCycle/worktrees.py --remove-merged` |

## What to run for which change

| Change | Locally, before pushing | CI adds |
|---|---|---|
| C# in a module | `test.ps1 -Changed`; a new test for new logic ([Writing tests](../Testing/WRITING_TESTS.md)) | The whole suite, new warnings, packaging |
| Client or Shared C#, XAML | The same, then start a real client and search its log for `Sandbox violation` | The packaged client is loaded on the official engine |
| Prototypes | A headless server, its log searched for `[ERRO]` and `[FATL]`; then the YAML linter in Release | YAML Linter, the map prototype checker, the Shipyard shard |
| Database model or migration | `test.ps1 -Test RollbackCoverageTest` | The whole suite |
| Sprites | `preflight.py` (clothing shapes) | RSI validator, RSI diff comment |
| Maps and ship grids | Nothing reliable on Windows | Map schema, map prototype checker, the Shipyard shard |
| Locale, docs, tools | `preflight.py` | Wolfgate Modules |
| A workflow | Nothing; only a run on GitHub proves it | Its own run, when the push matches its trigger. A workflow with a `paths` filter does not run for an edit to its own file alone: change a file it matches as well. |

The YAML linter builds in Release into the same `bin/` the tests use. Never run it beside a test run, and rebuild
DebugOpt after it.

## Local builds

`test.ps1` prints how long its build took. On a six-core laptop with 32 GB, where a build from nothing takes 7 minutes:

| Changed since the last build | Build | Compiled again |
|---|---|---|
| Nothing, or commits that touch no code | 10 s | Nothing |
| The inside of a method in `Content.Shared` | 2 min | `Content.Shared` |
| Something `Content.Shared` exposes to other projects | 5 min | Every project that uses it |

A build that isn't packaged leaves the commit out of its assemblies and debug files (`MSBuild/Content.props`), because a
commit in them makes every new commit compile everything again. `Content.Packaging` sets `FullRelease`, which puts the
commit back for `wg_build_info`. The solution doesn't build the engine's own test projects; Lupine's CI builds and runs
them.

## What a push costs

Each push to a ready pull request against `main` starts every workflow its paths match. For a C# change that is
about 150 runner-minutes: one build and nine test shards, a tenth shard for the Shipyard tests when prototypes or
ship grids changed, and three more builds for the linter, packaging and the map renderer. GitHub runs 20 jobs at a
time for the organization, and one run of Build & Test Debug takes 11 or 12, so pushes that land together wait for
each other.

- Push when the work is finished and `preflight.py` passes. Commit as often as you like; push in batches.
- Keep a pull request a draft while more pushes are coming. The build, tests, linter and packaging wait until it is
  marked ready, and start then. Wolfgate Modules runs on drafts too.
- Build & Test Debug, Test Packaging and the map renderer run only for a pull request whose base is `main`,
  `staging` or `stable`. A pull request stacked on another branch gets the YAML Linter and the other lints, with no
  tests and no packaging. Retargeting it to `main` starts no run either, by hand or when its base branch is deleted
  on merge. Push a commit to start one; Tests Ran fails on the pull request until then.
- A new push to a pull request cancels the run of the one before.

## Workflows that check a pull request

| Workflow | Runs for | Takes | Catches |
|---|---|---|---|
| Build & Test Debug | Every ready pull request to `main` | 6 min build, then 9 shards of 5 to 18 min | Compile errors, new warnings in Wolfgate files, unit and integration tests |
| Its `shipyard` shard | Ship grids, `_WG` and entity prototypes, shipyard code, the test workflow | 11 min | Every vessel bought and checked |
| YAML Linter | Every ready pull request | 9 min | Prototypes that don't validate |
| Test Packaging | C#, XAML, build files, the engine | 10 min | Packaging, and a client the official engine refuses |
| Build & Test Map Renderer | Client and Shared code, the renderer, the engine | 7 min | A renderer that no longer builds, and a render that throws |
| Wolfgate Modules | Every pull request, drafts too | 2 min | Module docs, markers, clothing shapes, numob trees, the engine gitlink |
| Map file schema validator, RGA schema validator, CRLF Check | Every ready pull request | Under 3 min each | Malformed maps and attributions, CRLF in the commit |
| Map Prototype Checker, RSI Validator | Maps and entity prototypes; sprites | Under 2 min each | Entities a map may not hold; broken RSIs |
| Tests Ran | Every edit of a ready pull request against `main` | Seconds | A head commit that was never built and tested |

Build & Test Debug has one summary job of the same name. It fails when any shard or the warnings check fails.

A shard whose tests fail runs the failed tests again, alone. A test that passes the second time does not fail the
shard: the run carries a "Failed, then passed alone" warning that names it, and the issue "Tests That Fail by
Chance" counts such tests over the last 14 days. A test that fails twice fails the shard.

## Reading a red pull request

```
python Tools/_WG/DevCycle/ci_failures.py 1452
```

It prints every failed test with its message, and one line placing it against the last complete runs on `main` and
the recent failed runs of other branches. Two failures are the same when the test and its message match.

- **main fails this the same way in its last 2 complete runs**: the failure came in with a merge. It is not the
  pull request's. Don't change the test in an unrelated pull request, and don't push to get another run.
  `ci_failures.py --main` names the oldest run with the failure; the fix is a pull request of its own.
- **main fails this test with a different message**: read both. The pull request may break the same test in a way
  of its own.
- **failed the same way once, on main's latest run**: main's, or a test that fails by chance. Another run of the
  pull request settles neither.
- **failed the same way on main, passes since**: merge `main` into the branch and push.
- **passes on main; failed on other branches lately**: a test that fails by chance. Fix its cause
  ([Writing tests](../Testing/WRITING_TESTS.md)); a rerun only hides it.
- **passes on main and on the other branches**: the pull request's until shown otherwise.

It also reports what has no result. A job that ran past its time limit is listed as cancelled, with its tests
unknown. A ready pull request with no Build & Test Debug result on its head commit is reported as not built. A job
that failed without naming a test prints its error lines. "The hosted runner lost communication" is the runner out
of memory, not a test: the shard's `memory.tsv` artifact shows which test the memory grew in.

A run on `main` is never cancelled once it has started. Merges that land while one runs share the next run, so in a
burst the newest complete result can be an hour behind the tip. Before, about half of the runs on `main` were
cancelled part way; finishing them costs roughly 700 to 1,000 more runner-minutes a day.

A failed run on `main` is posted to Discord with its failed tests and the commit `main` has been failing since, and
once more when `main` passes again (`.github/workflows/wg-main-red.yml`).

## After the merge

`.github/workflows/changelog.yml` runs after every merge into `main` and adds the changelog entry of each pull
request merged since the newest entry. A cancelled run means a newer one took its place and added the same entries.

## Worktrees

A worktree is about 1.3 GB, and its engine checkout and a build add 3 to 6 GB. `worktrees.py` marks a worktree
removable when its pull request is merged, it holds exactly the merged commit, nothing in it is uncommitted, it has
no checked-out submodule and its last commit or checkout is a day old. `--remove-merged` removes those and keeps
their branches; `--dry-run` shows the list first.

It never removes by force, and it removes only on Windows. There it first moves a worktree aside, to a folder name
no other session can guess. Windows won't move a folder that a process is in or holds a file of, so a move that
succeeds shows nothing was writing to it. The script checks the worktree there for the last time and puts it back
if anything has appeared. On other systems a process inside a folder keeps writing after it is moved, so the script
lists the worktrees and keeps them all. A worktree with the engine checked out is kept everywhere, because the
submodule's own stashes and branches live inside it: remove that one by hand.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Tools

- [`Tools/_WG/DevCycle/ci_failures.py`](../../../Tools/_WG/DevCycle/ci_failures.py)
- [`Tools/_WG/DevCycle/preflight.py`](../../../Tools/_WG/DevCycle/preflight.py)
- [`Tools/_WG/DevCycle/test_git_hooks.py`](../../../Tools/_WG/DevCycle/test_git_hooks.py)
- [`Tools/_WG/DevCycle/worktrees.py`](../../../Tools/_WG/DevCycle/worktrees.py)

## Non-modular edits

- [`.gitattributes`](../../../.gitattributes): bash can't read a hook with Windows line endings
- [`.github/workflows/wg-modules.yml`](../../../.github/workflows/wg-modules.yml): tests for the pre-push hook and the script that installs the hooks
- [`BuildChecker/git_helper.py`](../../../BuildChecker/git_helper.py)
  - works in a git worktree, keeps hooks that aren't ours, and installs pre-push only on request
  - --pre-push installs that hook alone and leaves the submodules as they are
  - the checkout hook also runs in worktrees that leave the engine out on purpose
- [`BuildChecker/hooks/pre-push`](../../../BuildChecker/hooks/pre-push): runs preflight.py before a push and stops the push when a check fails; git push --no-verify skips it
- [`MSBuild/Content.props`](../../../MSBuild/Content.props): the commit in each assembly and debug file made every commit rebuild everything; packaged builds keep it
- [`SpaceStation14.slnx`](../../../SpaceStation14.slnx): engine test projects are marked not to build here; Lupine's CI builds and runs them

<!-- WOLFGATE-GENERATED END -->
