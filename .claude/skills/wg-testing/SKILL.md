---
name: wg-testing
description: How to test a Wolfgate change and the traps in its test setup. Use when writing or running tests, trying a change in a real client, or working out why a test fails.
---

# Testing

| Doing | Read |
|---|---|
| Writing or fixing a test | `Docs/_WG/Testing/WRITING_TESTS.md` |
| Trying a change in the game | `Docs/_WG/Harness/README.md` |
| Choosing what to run | the table in `Docs/_WG/DevCycle/README.md` |

## Running

- `Tools/_WG/Testing/test.ps1 -Changed` runs the tests of the modules the branch touches. `-Test <Fixture>` runs one fixture in about 30 seconds. No arguments runs the whole suite. Plain `dotnet test` takes three times as long.
- Leave the full suite to CI unless you were asked to run it.
- A change a player can see: try it in a real client with `python Tools/_WG/Harness/harness.py` and look at the pictures.
- Client or Shared code: start a real client and search its log for `Sandbox violation`. Integration tests and the harness don't check the sandbox.

## Writing

- Logic gets an NUnit test: `Content.IntegrationTests/Tests/_WG/<Module>`, or `Content.Tests/_WG/<Module>` when it needs no server. It fails without the change and passes with it.
- Wait for a condition and not for a number of ticks.
- Switch off or pin whatever else acts on the scene, and set every setting the test depends on. A pooled server can carry another test's.
- Give living mobs a map with air.
- Assert on what the test made.
- Put presets and prototypes changed in place back in `finally`.
- Never use `PoolSettings { Destructive = true }`. Each one permanently costs CI about 1.9 GB, and the runner is near its limit.

## Traps

- `CreateTestMap` makes a grid of one tile. Lay tiles with `SharedMapSystem.SetTile` before you anchor anything beside it.
- A mind with a made-up player ID logs an error, which fails the test. For a character with no session use `CreateMind(null, name)`.
- `IsPowered` is still false on the tick a machine spawns, even with `needsPower: false`. Code that runs right after a spawn checks `!NeedsPower || Powered`.
- Check a component's `[Access]` before using its fields. Calling a method on a protected collection counts as more than a read, so go through the owning system.
- Don't assume what a shared map holds. Find the thing by query, not by the name or count you expect.
- When you reuse another system's planner, list what its own loop keeps up to date, and do that too.

## A failure

- A test that fails now and then is a report about the game as often as about the test. Find the cause before changing the test.
- Report failures with their output. Don't call something working unless you ran it.
