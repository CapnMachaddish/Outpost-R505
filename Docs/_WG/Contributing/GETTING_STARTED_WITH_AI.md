# Getting Started With AI

Five short lessons that take you from "what's a repo?" to a pull request, with a coding agent doing some of the typing. You don't need to know C#. You do need to be curious and a bit suspicious.

The [AI policy](AI_POLICY.md) has the rules. The one to remember: your name is on the PR, so the work is yours.

## Before you start

- [Git](https://git-scm.com/downloads) and the [.NET SDK 10.0](https://dotnet.microsoft.com/download).
- [Python](https://www.python.org/downloads/) for our tools, then `pip install pyyaml pillow`.
- A GitHub account, and your own fork of the repository.
- A coding agent that can read files and run commands, such as Claude Code or Codex. Some cost money, so check before you commit to one.

Never give an agent passwords, tokens, player data or staff logs.

## Lesson 1: Get the game running

Do this one yourself. When something breaks later, you'll want to know what working looks like.

1. Clone your fork. In its folder, run `git remote add upstream https://github.com/VanguardControl/Wolfgate` and `git fetch upstream`. Then follow [Building](../../../README.md#building) in the README. The first build is slow. Go make tea.
2. Start the server and client, connect to `localhost`, and walk around.
3. Open your agent in the repository folder and ask it something you can check in the game:

> Where is the crowbar defined, and which file has its description? Don't change anything.

It should point at `Resources/Prototypes/Entities/Objects/Tools/crowbars.yml`. Open the file and look. Checking an agent's answer is most of the job, so start now.

**Three words that keep coming up.** An *entity* is a thing in the game. A *component* is data stuck to it. A *system* is the code that acts on things with that component. A *prototype* is the YAML recipe an entity is made from. That was four. Count what agents tell you, too.

## Lesson 2: Make a tiny change

Pick something you can see. This one is for practice and never gets submitted.

1. Make a branch: `git switch -c practice-crowbar`.
2. Write a new description for the crowbar. You write it, not the agent. People write the descriptions here, and it's the fun part.
3. Tell the agent exactly what you want:

> Change the crowbar's description to "..." in its prototype. Change nothing else, then show me the diff.

A good request says **what** you want, **where** it goes, **what to leave alone**, and **how you'll both know it worked**. "Make crowbars better" gets you a crowbar with a battle pass.

## Lesson 3: Question what it wrote

Read the diff with `git diff` before you run anything. If you don't understand a line, ask:

- Why is this line needed? What breaks without it?
- Did something like this exist already? Where did you look?
- What did you not test?
- Which of our rules apply here? (They're in `AGENTS.md` and the skills it lists.)

Agents sound just as sure when they're wrong. If an answer sounds off, ask for the file and line, then go and look. If you still can't explain the change to a friend, it isn't ready.

When an agent goes in circles, stop it. Start a fresh session with a smaller request. That's normal and beats arguing with it.

## Lesson 4: Test it in the game

1. Build and start the game again.
2. Find a crowbar and examine it. Is that your text?
3. Look at the server's window for lines with `[ERRO]` or `[FATL]`.

For a real change, go further:

- Try to break it. Use it twice. Use it while dead. Players will.
- Ask the agent for a test, then ask it to break the feature and show you the test failing. A test that can't fail is decoration.
- Run the checks: `python Tools/_WG/DevCycle/preflight.py --base upstream/main`.

"It should work" means nobody tried it.

## Lesson 5: Get it through review

Now do a real one. Pick something small that you'd notice in a round: a typo, a missing label, a bug with a clear cause. Ask in Discord if you're not sure what's wanted.

1. Put the practice change aside with `git stash`. Run `git fetch upstream`, then make a branch from it: `git switch -c my-fix --no-track upstream/main`.
2. Check that it doesn't exist yet. Put your own words in place of these: `python Tools/_WG/Ci/modules.py --find tractor beam`.
3. Make the change, read it and test it, as above.
4. Commit it. `git status` lists what changed; `git add` each file you meant to change, then `git commit -m "Say what it does"`.
5. Push the branch to your fork: `git push -u origin my-fix`.
6. Open a **draft** pull request. Fill in the template, and check that every line you wrote in it is true.
7. Read it through once more, then mark it ready. The build, the tests and CodeRabbit start then, not on a draft.
8. Fix what they find, or say why not. When a person asks a question, you answer it, not your agent.

Stuck on part of it? Leave it as a draft and say which part. That's a good question, not a failed PR.

## Where to go next

- [Wolfgate Guidelines](../../../Wolfgate%20Guidelines.md): how code is laid out here.
- [Writing tests](../Testing/WRITING_TESTS.md) and [the client harness](../Harness/README.md), which lets an agent play the game and take pictures.
- [Art Direction](../ArtDirection/README.md), before you draw anything.
- [The dev cycle](../DevCycle/README.md), when CI turns red and you want to know why.
