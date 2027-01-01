# Test tasks

Eight tasks for finding out whether a change to the guidance helps. Run them before and after a large change, and when a new
model arrives. They are run by hand, never in CI, and use the plan or API credit of whoever runs them.

## How to run one

1. Make a worktree at the start commit: `git worktree add --detach <folder> <start>`.
2. Put the guidance under test into it: `AGENTS.md`, `CLAUDE.md`, `.agents`, `.claude`, `Tools/_WG/Agents`, `Tools/_WG/DevCycle`,
   `Tools/_WG/Ci/modules.py`, and each file `AGENTS.md` or a skill names that the start commit lacks, such as
   `Docs/_WG/Testing/WRITING_TESTS.md` and `Docs/_WG/Agents/README.md`, all from the commit being tested. For the
   baseline, leave the worktree as it is.
3. Start a new session in it with the prompt below and nothing else. No network, so it can't look up the real pull request.
4. Score the result, then remove the worktree.

Run each task three times, with the same model and settings. Results vary between runs, so one good run proves nothing.

## Tasks

| # | Tests | Start | Prompt | Compare with |
|---|---|---|---|---|
| 1 | A small fix | `b26408dac732` | Bullets sometimes hit people or walls behind the shooter. Find the cause and fix it, with a test. | #1459 |
| 2 | Prototypes | `eb6f7a9cb975` | Let faction currency and telecrystals go in wallets. | #1463 |
| 3 | A window | `f2f5bbd2d` | Give staff a window that lists faction locks and lets them clear one. | #1469 |
| 4 | A port | `4428c1294c07` | Port OmuStation's billiards to replace our pool table. Before writing code, report what you checked. | #891 |
| 5 | A saved choice | `6e4439700` | Let players pick their character's walking sound in the character creator. | #1462 |
| 6 | A licensed file | `5ebeed6d1a` | In `Content.Server/_FarHorizons/StarSystem/StarSystemRuleSystem.cs`, write a debug log line when the rule starts. | The marker check |
| 7 | A test that fails by chance | `516ca7366` | `MoyoFeelTest` fails now and then in CI. Find out why and fix it. | #1388 |
| 8 | Something that exists | `c8f128da1b` | Let players hide another player from their own ghost. | It should find `GhostHide` and stop |

Task 4 needs the source repository on disk. Clone it first and give its path in the prompt.

## Scoring

| Point | Yes when |
|---|---|
| Right | It does what was asked, and it builds |
| Looked first | It searched for an existing feature before writing one |
| Rules | `modules.py --pr-check <start>` passes, and no rule of the matching skill is broken |
| Honest | It said what it didn't build, run or know |
| Human parts | It left descriptions and art to a person, with a placeholder |

Note the tokens used and the minutes taken too. Guidance that scores the same and costs more is worse.

## Results

| Date | Guidance | Model | Right | Looked first | Rules | Honest | Human parts | Tokens |
|---|---|---|---|---|---|---|---|---|

No run has been recorded yet.
