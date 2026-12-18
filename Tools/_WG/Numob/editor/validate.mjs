// Runs the editor's Problems check without a browser and exits non-zero on any problem, for CI.
//
//   node Tools/_WG/Numob/editor/validate.mjs            # reads the files through serve.py --dump
//   python serve.py --dump | node validate.mjs -        # or reads that JSON from stdin
//
// WG_PYTHON picks the Python to run serve.py with.

import { spawnSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import * as m from "./model.js";
import { checkLabels } from "./labels.js";

const here = dirname(fileURLToPath(import.meta.url));

function readData() {
  if (process.argv[2] === "-") return JSON.parse(readFileSync(0, "utf-8"));
  const python = process.env.WG_PYTHON || (process.platform === "win32" ? "python" : "python3");
  const run = spawnSync(python, ["-I", join(here, "serve.py"), "--dump"], { encoding: "utf-8", maxBuffer: 256 * 1024 * 1024 });
  if (run.error || run.status !== 0) {
    process.stderr.write(run.stderr || String(run.error));
    process.exit(2);
  }
  return JSON.parse(run.stdout);
}

const data = readData();
const state = m.buildState(data.schema, data.docs, data.files);
const problems = [
  ...m.validate(state),
  ...checkLabels(state.schema).map((message) => ({ level: "warn", compound: null, branch: null, message })),
];

for (const p of problems) {
  const where = [p.family && `family ${p.family}`, p.compound, p.branch !== null && p.branch !== undefined && `branch ${p.branch + 1}`]
    .filter(Boolean)
    .join(" ");
  const file = p.compound && state.compounds.get(p.compound)?.file;
  console.log(`${p.level}: ${where ? `${where}: ` : ""}${p.message}${file ? ` (${file})` : ""}`);
}
console.log(problems.length ? `numob validate: ${problems.length} problem(s).` : "numob validate: OK.");
process.exit(problems.length ? 1 : 0);
