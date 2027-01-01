// Tests for the catch-up path of Tools/changelog/changelog.js: which merged pull requests get an entry, and what it holds.
//
//     npm install --prefix Tools/changelog
//     node --test Tools/_WG/Ci/test_changelog.js
const test = require("node:test");
const assert = require("node:assert/strict");
const { seconds, startTime, pick, entryFor } = require("../../changelog/changelog.js");

function pull(number, mergedAt, body, login = "someone") {
    return {
        number: number,
        merged_at: mergedAt,
        body: body,
        user: { login: login },
        html_url: `https://github.com/o/r/pull/${number}`,
    };
}

const CHANGELOG = ":cl:\n- add: Added a thing.\n- fix: Fixed another.\n";

test("an entry's time and a pull request's time compare by the second", () => {
    assert.equal(seconds("2026-12-26T20:22:35.0000000+00:00"), seconds("2026-12-26T20:22:35Z"));
    assert.equal(seconds("not a time"), 0);
    assert.equal(seconds(undefined), 0);
});

test("the search starts at the newest entry, or a week back with no entries", () => {
    const entries = [{ time: "2026-12-26T19:37:15.0000000+00:00" }, { time: "2026-12-26T20:22:35.0000000+00:00" }];
    assert.equal(startTime(entries, 0), seconds("2026-12-26T20:22:35Z"));
    assert.equal(startTime([], 1000000), 1000000 - 7 * 86400);
});

test("only pull requests merged since then and not yet in the file are picked, oldest merge first", () => {
    const entries = [{ time: "2026-12-26T20:00:00.0000000+00:00", url: "https://github.com/o/r/pull/5" }];
    const since = startTime(entries, 0);
    const pulls = [
        pull(9, "2026-12-26T22:00:00Z", CHANGELOG),
        pull(8, "2026-12-26T21:00:00Z", CHANGELOG),
        pull(7, null, CHANGELOG), // closed, never merged
        pull(6, "2026-12-26T20:00:00Z", CHANGELOG), // the same second as the newest entry
        pull(5, "2026-12-26T20:00:00Z", CHANGELOG), // already has its entry
        pull(4, "2026-12-26T19:00:00Z", CHANGELOG), // merged before it
    ];
    assert.deepEqual(pick(pulls, entries, since).map((pr) => pr.number), [6, 8, 9]);
});

test("an entry holds the changes, the merge time and the link", () => {
    assert.deepEqual(entryFor(pull(12, "2026-12-26T20:22:35Z", "## About\nText.\n\n**Changelog**\n" + CHANGELOG, "writer")), {
        author: "writer",
        changes: [
            { type: "Add", message: "Added a thing." },
            { type: "Fix", message: "Fixed another." },
        ],
        time: "2026-12-26T20:22:35.0000000+00:00",
        url: "https://github.com/o/r/pull/12",
    });
});

test("a name after the marker is the author", () => {
    assert.equal(entryFor(pull(1, "2026-12-26T20:22:35Z", ":cl: Someone Else\n- tweak: Changed it.\n")).author, "Someone Else");
});

test("no description, no marker, a marker inside a comment or a marker with no changes gives no entry", () => {
    assert.equal(entryFor(pull(1, "2026-12-26T20:22:35Z", null)), null);
    assert.equal(entryFor(pull(1, "2026-12-26T20:22:35Z", "No player-facing changes.")), null);
    assert.equal(entryFor(pull(1, "2026-12-26T20:22:35Z", "<!--\n:cl:\n- add: An example.\n-->\nNothing.")), null);
    assert.equal(entryFor(pull(1, "2026-12-26T20:22:35Z", ":cl:\nNothing for players.\n")), null);
});
