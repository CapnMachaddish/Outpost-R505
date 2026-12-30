---
name: wg-pull-request
description: How to push, open and follow up a Wolfgate pull request. Use before pushing a branch, when opening or splitting a pull request, when CI is red, or when asked to review one.
---

# Pull requests

`Docs/_WG/DevCycle/README.md` maps the cycle from worktree to merge: what to run for which change, what each workflow checks and what a push costs.

## Before pushing

- Run `python Tools/_WG/DevCycle/preflight.py`. It checks the work as it stands, committed or not, and lists the workflows the push starts. The optional `pre-push` hook runs it on what is committed; `python BuildChecker/git_helper.py --pre-push` installs it.
- Merge `main` and commit the merge before running it. Until then it counts everything the merge brought in as the branch's own.
- Push finished work, in batches. Each push to a ready pull request runs every workflow its paths match, and every open pull request shares the organization's 20 runner jobs.

## Opening

- Pass `--repo VanguardControl/Wolfgate` to `gh`, so a clone with another fork's remote can't send it elsewhere.
- **Fewer than 100 changed files.** CodeRabbit skips a larger pull request. Split the work into parts that each build and make sense alone.
- Keep it a draft while more pushes are coming. The build, tests, linter and packaging start when it is marked ready.
- Base it on `main`. A pull request stacked on another branch gets the YAML Linter and the other lints, with no tests and no packaging. Retargeting it to `main` starts no run either: push a commit to start one. Tests Ran fails on it until then.
- Fill in `.github/PULL_REQUEST_TEMPLATE.md`, with a `:cl:` changelog for player-facing changes.
- Check that every line of the description is true. List each placeholder that a person still has to write.

## Who does what

- An agent can open a pull request. A person has to read the change before it merges.
- An agent never approves one, and merges one only when a maintainer asks it to.
- A maintainer who wants to merge can have another agent review it, on top of CodeRabbit. The decision is still theirs.

## Reviewing

Report what would break, with the file, the line and the case that shows it. Read the method around a line before you cite it. Check the rules of the skills the change falls under. Leave out matters of taste.

## Reading CI

- Read results from the pull request's checks, not from local runs. Several lints and map tests give false results on Windows.
- `python Tools/_WG/DevCycle/ci_failures.py <pr>` prints the failed tests and whether `main` fails them the same way. A failure `main` has with the same message is not the pull request's: leave the test alone and don't push for another run.
- A new compiler or analyzer warning in a Wolfgate file fails CI. Fix it. Record it in `Tools/_WG/Ci/build_warnings.json` only if the engine made a type obsolete that upstream's own code still needs.

## Old branches

A branch that still uses the `WF` prefix copies `Tools/_WG/Prototypes/wg_prefix_rename.py` from `main`, runs it, commits the result and then merges `main`.
