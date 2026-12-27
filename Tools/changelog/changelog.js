// Dependencies
const fs = require("fs");
const yaml = require("js-yaml");
const axios = require("axios");

// Use GitHub token if available
if (process.env.GITHUB_TOKEN) axios.defaults.headers.common["Authorization"] = `Bearer ${process.env.GITHUB_TOKEN}`;

// Regexes
const HeaderRegex = /^\s*(?::cl:|🆑) *([a-z0-9_\- ]+)?\s+/im; // :cl: or 🆑 [0] followed by optional author name [1]
const EntryRegex = /^ *[*-]? *(add|remove|tweak|fix): *([^\n\r]+)\r?$/img; // * or - followed by change type [0] and change message [1]
const CommentRegex = /<!--.*?-->/gs; // HTML comments

// Main function
async function main() {
    // Get PR details
    const pr = await axios.get(`https://api.github.com/repos/${process.env.GITHUB_REPOSITORY}/pulls/${process.env.PR_NUMBER}`);
    const { merged_at, body, user } = pr.data;

    // Remove comments from the body
    commentlessBody = body.replace(CommentRegex, '');

    // Get author
    const headerMatch = HeaderRegex.exec(commentlessBody);
    if (!headerMatch) {
        console.log("No changelog entry found, skipping");
        return;
    }

    let author = headerMatch[1];
    if (!author) {
        console.log("No author found, setting it to author of the PR\n");
        author = user.login;
    }

    // Get all changes from the body
    const entries = getChanges(commentlessBody);


    // Time is something like 2021-08-29T20:00:00Z
    // Time should be something like 2023-02-18T00:00:00.0000000+00:00
    let time = merged_at;
    if (time)
    {
        time = time.replace("z", ".0000000+00:00").replace("Z", ".0000000+00:00");
    }
    else
    {
        console.log("Pull request was not merged, skipping");
        return;
    }


    // Construct changelog yml entry
    const entry = {
        author: author,
        changes: entries,
        id: getNextCLNumber(), // WOLFGATE(Ci): was getHighestCLNumber() + 1
        time: time,
        url: `https://github.com/${process.env.GITHUB_REPOSITORY}/pull/${process.env.PR_NUMBER}`,
    };

    // Write changelogs
    writeChangelog(entry);

    console.log(`Changelog updated with changes from PR #${process.env.PR_NUMBER}`);
}


// Code chunking

// Get all changes from the PR body
function getChanges(body) {
    const matches = [];
    const entries = [];

    for (const match of body.matchAll(EntryRegex)) {
        matches.push([match[1], match[2]]);
    }

    if (!matches)
    {
        console.log("No changes found, skipping");
        return;
    }


    // Check change types and construct changelog entry
    matches.forEach((entry) => {
        let type;

        switch (entry[0].toLowerCase()) {
            case "add":
                type = "Add";
                break;
            case "remove":
                type = "Remove";
                break;
            case "tweak":
                type = "Tweak";
                break;
            case "fix":
                type = "Fix";
                break;
            default:
                break;
        }

        if (type) {
            entries.push({
                type: type,
                message: entry[1],
            });
        }
    });

    return entries;
}

// Get the highest changelog number from the changelogs file
function getHighestCLNumber() {
    // Read changelogs file
    const file = fs.readFileSync(`../../${process.env.CHANGELOG_DIR}`, "utf8");

    // Get list of CL numbers
    const data = yaml.load(file);
    const entries = data && data.Entries ? Array.from(data.Entries) : [];
    const clNumbers = entries.map((entry) => entry.id);

    // Return highest changelog number
    return Math.max(...clNumbers, 0);
}

// WOLFGATE(Ci) START: new entry ids never go below CHANGELOG_START_ID
// One above the highest in the file, so a fresh changelog can start above the upstream one's ids.
function getNextCLNumber() {
    const startId = parseInt(process.env.CHANGELOG_START_ID || "1", 10);
    return Math.max(getHighestCLNumber() + 1, startId);
}
// WOLFGATE END

function writeChangelog(entry) {
    let data = { Entries: [] };

    // Create a new changelogs file if it does not exist
    if (fs.existsSync(`../../${process.env.CHANGELOG_DIR}`)) {
        const file = fs.readFileSync(`../../${process.env.CHANGELOG_DIR}`, "utf8");
        // WOLFGATE(Ci) START: an empty file counts as no entries, was data = yaml.load(file);
        data = yaml.load(file) || data;
        data.Entries = data.Entries || [];
        // WOLFGATE END
    }

    data.Entries.push(entry);

    // WOLFGATE(Ci) START: keep the top-level keys other than Entries (Order, Name, AdminOnly)
    const { Entries, ...header } = data;
    const headerText = Object.keys(header).length > 0 ? yaml.dump(header, { indent: 2 }) : "";
    // WOLFGATE END

    // Write updated changelogs file
    fs.writeFileSync(
        `../../${process.env.CHANGELOG_DIR}`,
        // WOLFGATE(Ci) START: header kept, was "Entries:\n" + yaml.dump(data.Entries, ...)
        headerText +
            "Entries:\n" +
            yaml.dump(Entries, { indent: 2 }).replace(/^---/, "")
        // WOLFGATE END
    );
}

// WOLFGATE(Ci) START: with no PR_NUMBER, add every pull request merged into CHANGELOG_BASE since the newest entry
// A time as whole seconds, or 0. Entry times carry seven decimals, which Date.parse need not accept.
function seconds(time) {
    return Math.floor(Date.parse(String(time || "").replace(/\.\d+/, "")) / 1000) || 0;
}

// Where to start looking: the newest entry's time, or CHANGELOG_LOOKBACK_DAYS before now when there are no entries.
function startTime(entries, now) {
    const newest = Math.max(0, ...entries.map((entry) => seconds(entry.time)));
    const days = parseInt(process.env.CHANGELOG_LOOKBACK_DAYS || "7", 10);
    return newest || now - days * 86400;
}

// The pull requests to add, oldest merge first: merged at or after since, and not in the changelog yet.
function pick(pulls, entries, since) {
    const known = new Set(entries.map((entry) => entry.url));
    return pulls
        .filter((pr) => pr.merged_at && seconds(pr.merged_at) >= since && !known.has(pr.html_url))
        .sort((a, b) => seconds(a.merged_at) - seconds(b.merged_at) || a.number - b.number);
}

// A pull request's entry without its id, or null when its description has no changelog.
function entryFor(pr) {
    const body = (pr.body || "").replace(CommentRegex, "");
    const headerMatch = HeaderRegex.exec(body);
    if (!headerMatch) return null;

    const changes = getChanges(body);
    if (changes.length === 0) return null;

    return {
        author: headerMatch[1] || pr.user.login,
        changes: changes,
        time: pr.merged_at.replace("z", ".0000000+00:00").replace("Z", ".0000000+00:00"),
        url: pr.html_url,
    };
}

// Closed pull requests against base, newest update first, down to the first one last updated before since.
async function closedSince(base, since) {
    const pulls = [];
    for (let page = 1; page <= 50; page++) {
        const response = await axios.get(`https://api.github.com/repos/${process.env.GITHUB_REPOSITORY}/pulls`, {
            params: { state: "closed", base: base, sort: "updated", direction: "desc", per_page: 100, page: page },
        });
        pulls.push(...response.data);
        if (response.data.length < 100 || seconds(response.data[response.data.length - 1].updated_at) < since) return pulls;
    }
    throw new Error("More than 5000 pull requests changed since the newest entry; set PR_NUMBER and add them one at a time");
}

async function catchUp() {
    const path = `../../${process.env.CHANGELOG_DIR}`;
    const data = fs.existsSync(path) ? yaml.load(fs.readFileSync(path, "utf8")) : null;
    const entries = (data && data.Entries) || [];
    const since = startTime(entries, Math.floor(Date.now() / 1000));

    // Every request is made before the first write, so a failed one leaves the file as it was.
    const pulls = pick(await closedSince(process.env.CHANGELOG_BASE || "main", since), entries, since);

    const added = [];
    for (const pr of pulls) {
        const entry = entryFor(pr);
        if (!entry) continue;
        writeChangelog({ author: entry.author, changes: entry.changes, id: getNextCLNumber(), time: entry.time, url: entry.url });
        added.push(`#${pr.number}`);
    }

    console.log(`${pulls.length} merged since the newest entry, ${added.length} with a changelog: ${added.join(", ") || "none"}`);
    if (process.env.GITHUB_OUTPUT) fs.appendFileSync(process.env.GITHUB_OUTPUT, `added=${added.join(", ")}\n`);
}

// Run main, was main();
if (require.main === module) {
    if (process.env.PR_NUMBER) main();
    else catchUp().catch((error) => { console.error(error); process.exit(1); });
}

module.exports = { seconds, startTime, pick, entryFor };
// WOLFGATE END