// The numob behaviour editor page. model.js holds the rules; this file draws the tree and applies edits.
//
// A compound is drawn as a card whose branches hang off it in priority order; a branch card shows its conditions and
// its steps hang off it in run order; a subtree step opens in place to show the subtree's own branches.
import * as m from "./model.js";
import { LABELS, parse, checkLabels } from "./labels.js";

const T = m.TYPE;
const $ = (id) => document.getElementById(id);

let state = null;
let history = [];
let dirty = new Set();
let removed = new Map();
let familiesDirty = new Set();
let dragging = null;

const ui = {
  view: null, // { kind: "compound" | "family", id }: what the main panel shows
  pick: null, // the selected tree item: { kind: "compound" | "branch" | "task" | "cond", compound, b, t, c, path }
  family: "",
  filter: "",
  tab: "inspect",
  open: new Set(), // view paths of open subtree steps
  folded: new Set(), // view paths of branches and compounds whose children are hidden
  expanded: new Set(), // view paths of branches the checked family never runs that are shown in full
  hideDead: false, // leave out the branches the checked family never runs
  zoom: 1,
};

// ---------- DOM helpers ----------

function h(tag, props, ...children) {
  const el = document.createElement(tag);
  for (const [key, value] of Object.entries(props || {})) {
    if (value === false || value == null) continue;
    if (key === "class") el.className = value;
    else if (key.startsWith("on")) el.addEventListener(key.slice(2), value);
    else if (key === "value") el.value = value;
    else if (key === "checked") el.checked = value;
    else el.setAttribute(key, value === true ? "" : value);
  }
  for (const child of children.flat(Infinity)) {
    if (child == null || child === false) continue;
    el.append(child.nodeType ? child : String(child));
  }
  return el;
}

function button(label, onclick, props = {}) {
  return h("button", { class: "small", onclick, ...props }, label);
}

function setStatus(text) {
  $("status").textContent = text;
}

/** A node type as people read it: MobPickBoltOperator becomes "Pick Bolt". */
function short(type) {
  return (type || "?").replace(/^Mob(?=[A-Z])/, "").replace(/(Operator|Precondition)$/, "").replace(/([a-z0-9])([A-Z])/g, "$1 $2");
}

function summary(type) {
  return state.docs[type]?.summary || "";
}

// ---------- state and edits ----------

function snapshot() {
  return JSON.stringify({
    compounds: [...state.compounds.values()],
    roots: [...state.families.values()].map((f) => [f.id, f.root]),
    dirty: [...dirty],
    removed: [...removed],
    familiesDirty: [...familiesDirty],
  });
}

function restore(text) {
  const saved = JSON.parse(text);
  state.compounds = new Map(saved.compounds.map((c) => [c.id, c]));
  for (const [id, root] of saved.roots) state.families.get(id).root = root;
  dirty = new Set(saved.dirty);
  removed = new Map(saved.removed);
  familiesDirty = new Set(saved.familiesDirty);
}

/** Drops empty condition lists, which the files never write. */
function tidy(compound) {
  for (const branch of compound?.data.branches || []) {
    if (branch.preconditions && !branch.preconditions.length) delete branch.preconditions;
    for (const task of branch.tasks || []) {
      if (task.preconditions && !task.preconditions.length) delete task.preconditions;
    }
  }
}

/** Applies an edit to the named compounds, keeping an undo step. */
function edit(ids, fn) {
  history.push(snapshot());
  if (history.length > 100) history.shift();
  fn();
  for (const id of [ids].flat().filter(Boolean)) {
    dirty.add(id);
    tidy(state.compounds.get(id));
  }
  render();
}

function undo() {
  if (!history.length) return;
  restore(history.pop());
  ui.pick = null;
  render();
}

function changeCount() {
  return dirty.size + removed.size + familiesDirty.size;
}

function changes() {
  const compounds = [...dirty].filter((id) => state.compounds.has(id)).map((id) => {
    const compound = state.compounds.get(id);
    return { id, file: compound.file, data: compound.data, comment: compound.isNew ? compound.comment : undefined };
  });
  for (const [id, file] of removed) compounds.push({ id, file, remove: true });
  const families = [...familiesDirty].map((id) => ({ id, root: state.families.get(id).root }));
  return { compounds, families };
}

async function load() {
  const response = await fetch("/api/data");
  const data = await response.json();
  state = m.buildState(data.schema, data.docs, data.files);
  history = [];
  dirty = new Set();
  removed = new Map();
  familiesDirty = new Set();
  ui.pick = null;
  if (!ui.view || !exists(ui.view)) ui.view = { kind: "compound", id: state.schema.defaultRoot };
  render();
}

function exists(view) {
  return view.kind === "family" ? state.families.has(view.id) : state.compounds.has(view.id);
}

async function post(path, body) {
  const response = await fetch(path, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
  if (!response.ok) {
    const error = await response.json().catch(() => ({ error: response.statusText }));
    throw new Error(error.error);
  }
  return response;
}

async function save() {
  if (!changeCount()) return setStatus("Nothing to save.");
  const errors = m.validate(state).filter((p) => p.level === "error").length;
  if (errors && !confirm(`The tree has ${errors} error(s). Save anyway?`)) return;
  try {
    const data = await (await post("/api/save", changes())).json();
    state = m.buildState(state.schema, state.docs, data.files);
    history = [];
    dirty = new Set();
    removed = new Map();
    familiesDirty = new Set();
    setStatus("Saved.");
    render();
  } catch (error) {
    alert(`Save failed: ${error.message}`);
  }
}

async function upload() {
  if (!changeCount()) return setStatus("Nothing changed to upload.");
  try {
    const text = await (await post("/api/upload", changes())).text();
    h("a", { href: URL.createObjectURL(new Blob([text], { type: "text/yaml" })), download: "numob_upload.yml" }).click();
    modal("Upload to a dev server", (close) => [
      h("p", null, "Saved numob_upload.yml. On a running dev server, as an admin, run ", h("code", null, "loadprototype"),
        " and pick it. Every HTN mob replans at once, and mobs of a family whose root changed move onto it."),
      h("pre", null, text),
      h("div", { class: "actions" }, h("button", { onclick: close }, "Close")),
    ]);
  } catch (error) {
    alert(`Upload YAML failed: ${error.message}`);
  }
}

// ---------- locating tree items ----------

function branchesOf(id) {
  return state.compounds.get(id)?.data.branches || [];
}

/** The list that holds the item, and its index in it. */
function listOf(loc) {
  const compound = state.compounds.get(loc.compound);
  if (loc.kind === "branch") return [compound.data.branches ||= [], loc.b];
  const branch = compound.data.branches[loc.b];
  if (loc.kind === "task") return [branch.tasks ||= [], loc.t];
  const owner = loc.t == null ? branch : branch.tasks[loc.t];
  return [owner.preconditions ||= [], loc.c];
}

function itemOf(loc) {
  if (!loc) return null;
  if (loc.kind === "compound") return state.compounds.get(loc.compound)?.data;
  const [list, index] = listOf(loc);
  return list[index];
}

function samePick(loc) {
  const pick = ui.pick;
  return !!pick && pick.path === loc.path && pick.kind === loc.kind && pick.c === loc.c;
}

function choose(loc, event) {
  event?.stopPropagation();
  ui.pick = loc;
  ui.tab = "inspect";
  render();
}

function removeItem(loc) {
  const [list, index] = listOf(loc);
  edit(loc.compound, () => list.splice(index, 1));
  ui.pick = null;
  render();
}

function moveItem(loc, by) {
  const [list, index] = listOf(loc);
  const to = index + by;
  if (to < 0 || to >= list.length) return;
  edit(loc.compound, () => list.splice(to, 0, list.splice(index, 1)[0]));
  ui.pick = { ...loc, ...shift(loc, to), path: repath(loc, to) };
  render();
}

function duplicateItem(loc) {
  const [list, index] = listOf(loc);
  edit(loc.compound, () => list.splice(index + 1, 0, structuredClone(list[index])));
}

function shift(loc, to) {
  return loc.kind === "branch" ? { b: to } : loc.kind === "task" ? { t: to } : { c: to };
}

function repath(loc, to) {
  if (loc.kind === "cond") return loc.path;
  return loc.path.replace(/\d+$/, String(to));
}

// ---------- drag and drop ----------

/** Whether the dragged item can be dropped on or before the target. */
function accepts(target) {
  if (!dragging) return false;
  if (dragging.kind === "branch") return target.kind === "branch" && target.compound === dragging.compound;
  if (dragging.kind === "task") return target.kind === "task" || target.kind === "branch";
  if (dragging.kind === "cond")
    return target.kind === "cond" || target.kind === "branch" || target.kind === "task" && itemOf(target)?.[T] === "HTNPrimitiveTask";
  return false;
}

function dragProps(loc) {
  return {
    draggable: "true",
    ondragstart: (e) => {
      e.stopPropagation();
      dragging = loc;
      e.dataTransfer.effectAllowed = "move";
      e.dataTransfer.setData("text/plain", loc.path);
    },
    ondragend: () => {
      dragging = null;
      document.querySelectorAll(".drop-before, .drop-after, .drop-into").forEach((el) => el.classList.remove("drop-before", "drop-after", "drop-into"));
    },
    ondragover: (e) => {
      if (!accepts(loc) || dragging.kind === loc.kind && dragging.path === loc.path && dragging.c === loc.c) return;
      e.preventDefault();
      e.stopPropagation();
      const el = e.currentTarget;
      el.classList.remove("drop-before", "drop-after", "drop-into");
      el.classList.add(dropMode(loc, e));
    },
    ondragleave: (e) => e.currentTarget.classList.remove("drop-before", "drop-after", "drop-into"),
    ondrop: (e) => {
      if (!accepts(loc)) return;
      e.preventDefault();
      e.stopPropagation();
      drop(dragging, loc, dropMode(loc, e));
      dragging = null;
    },
  };
}

function dropMode(target, event) {
  if (dragging.kind !== target.kind) return "drop-into";
  const box = event.currentTarget.getBoundingClientRect();
  return event.clientY < box.top + box.height / 2 ? "drop-before" : "drop-after";
}

function drop(source, target, mode) {
  const ids = [source.compound, target.compound];
  edit(ids, () => {
    const [from, index] = listOf(source);
    const [item] = from.splice(index, 1);
    let to;
    let at;
    if (mode === "drop-into") {
      // A step dropped on a branch goes last; a condition on a branch or step becomes its last condition.
      to = source.kind === "task" ? (itemOf(target).tasks ||= []) : (itemOf(target).preconditions ||= []);
      at = to.length;
    } else {
      [to, at] = listOf(target);
      if (to === from && index < at) at--;
      if (mode === "drop-after") at++;
    }
    to.splice(at, 0, item);
  });
  ui.pick = null;
  render();
}

// ---------- dialogs ----------

function modal(title, build) {
  const dialog = h("dialog");
  const close = () => {
    dialog.close();
    dialog.remove();
  };
  dialog.append(h("h2", null, title), ...build(close).flat(Infinity));
  dialog.addEventListener("cancel", close);
  document.body.append(dialog);
  dialog.showModal();
  return dialog;
}

/** Lets the user pick one of the items: { id, label, detail, chips, lacks }. */
function pick(title, items, onPick) {
  modal(title, (close) => {
    const list = h("div", { class: "list" });
    const search = h("input", { type: "search", placeholder: "Filter", style: "width:100%" });
    const draw = () => {
      const words = search.value.toLowerCase().split(/\s+/).filter(Boolean);
      const shown = items.filter((i) => words.every((w) => `${i.id} ${i.label} ${i.detail || ""}`.toLowerCase().includes(w)));
      list.replaceChildren(...shown.slice(0, 200).map((item) => h("button", {
        class: `item${item.lacks ? " lacks" : ""}`,
        onclick: () => { close(); onPick(item.id); },
      }, h("b", null, item.label), " ", (item.chips || []).map((c) => chip(c)), item.detail ? h("small", null, item.detail) : null)));
    };
    search.addEventListener("input", draw);
    search.addEventListener("keydown", (e) => {
      if (e.key === "Enter") list.querySelector("button")?.click();
    });
    draw();
    setTimeout(() => search.focus());
    return [search, list, h("div", { class: "actions" }, h("button", { onclick: close }, "Cancel"))];
  });
}

function pickNode(kind, onPick) {
  const components = familyComponentsOrNull();
  const items = Object.entries(state.schema.nodes)
    .filter(([, spec]) => spec.kind === kind)
    .sort(([a, x], [b, y]) => (y.numob - x.numob) || a.localeCompare(b))
    .map(([name, spec]) => ({
      id: name,
      label: name,
      detail: summary(name),
      chips: (spec.requires || []).map((c) => [c, components && !components.has(c)]),
      lacks: components && m.missing(spec.requires, components),
    }));
  pick(kind === "operator" ? "Add an action" : "Add a condition", items, onPick);
}

function pickCompound(onPick) {
  const items = [...state.compounds.keys()].sort().map((id) => ({ id, label: id, detail: plainComment(id) }))
    .concat(state.schema.compounds.filter((id) => !state.compounds.has(id)).map((id) => ({ id, label: id, detail: "upstream" })));
  pick("Run a subtree", items, onPick);
}

function newCompound(prefill) {
  modal("New compound", (close) => {
    const id = h("input", { type: "text", value: prefill?.id || "WGNumob", required: true });
    const file = h("select", null, state.files.map((f) => h("option", { value: f }, f)));
    file.value = prefill?.file || (ui.view?.kind === "compound" && state.compounds.get(ui.view.id)?.file) || "Numob/numob.yml";
    const comment = h("input", { type: "text", value: prefill?.comment || "", placeholder: "One line on what it does" });
    const create = () => {
      const name = id.value.trim();
      if (!/^[A-Za-z][A-Za-z0-9]*$/.test(name)) return alert("Use letters and digits only.");
      if (state.compounds.has(name) || state.schema.compounds.includes(name)) return alert(`${name} already exists.`);
      close();
      edit(name, () => {
        const data = prefill?.data ? { ...prefill.data, id: name } : { type: "htnCompound", id: name, branches: [{ tasks: [] }] };
        state.compounds.set(name, { id: name, file: file.value, data, comment: comment.value.trim(), isNew: true });
        removed.delete(name);
        prefill?.after?.(name);
        ui.view = { kind: "compound", id: name };
        ui.pick = null;
      });
    };
    return [
      h("form", { onsubmit: (e) => { e.preventDefault(); create(); } },
        h("label", null, "ID"), id, h("label", null, "File"), file, h("label", null, "Comment"), comment),
      h("div", { class: "actions" }, h("button", { onclick: close }, "Cancel"), h("button", { class: "primary", onclick: create }, "Create")),
    ];
  });
}

// ---------- shared bits ----------

function familyComponentsOrNull() {
  return ui.family ? m.familyComponents(state, ui.family) : null;
}

function plainComment(id) {
  return (state.compounds.get(id)?.comment || "").replace(/^#\s?/gm, "");
}

function chip(entry) {
  const [name, lacking] = Array.isArray(entry) ? entry : [entry, false];
  return h("span", { class: `chip${lacking ? " missing" : ""}`, title: lacking ? lackText(name) : "needs this component" }, name);
}

function lackText(component) {
  const traits = m.traitsGiving(state, component);
  return `${ui.family} lacks ${component}: ${traits.length ? `traits ${traits.join(", ")} give it` : "no trait gives it"}.`;
}

/** The traits that give a component, cut short for a card. */
function traitList(component) {
  const traits = m.traitsGiving(state, component);
  if (!traits.length) return "no trait gives it";
  return `${traits.slice(0, 3).join(", ")}${traits.length > 3 ? ` +${traits.length - 3}` : ""}`;
}

/** What a branch the checked family never runs is missing, with the traits that give it when withTraits. */
function needLine(reason, withTraits) {
  if (!reason.lacks.length) return [`no branch of ${reason.subtree} can run`];
  const joiner = reason.subtree ? " or " : " and ";
  return ["needs ", reason.lacks.flatMap((c, i) => [i ? joiner : null, h("b", null, c), withTraits ? ` (${traitList(c)})` : null])];
}

function fixLine(reason) {
  return h("div", { class: "fix" }, needLine(reason, true), reason.subtree && reason.lacks.length ? ` in ${reason.subtree}` : null);
}

function fixTitle(reason) {
  const lines = [`${ui.family} never runs this: ${m.reasonText(reason)}.`, ...reason.lacks.map(lackText)];
  return lines.join("\n");
}

let keyIndex = new Map();
let hotKey = null;

function hue(text) {
  let n = 0;
  for (const ch of text) n = (n * 31 + ch.charCodeAt(0)) % 360;
  return n;
}

/** Where a key gets its value, for a key chip's tooltip. */
function keySources(key) {
  const writers = [...new Set((keyIndex.get(key)?.writes || []).map((w) => `${w.compound} (${short(w.type)})`))];
  const lines = [];
  if (state.schema.knownKeys.includes(key)) lines.push("The game sets it.");
  if (writers.length) lines.push("Set in:", ...writers.slice(0, 10).map((w) => `  ${w}`), ...(writers.length > 10 ? [`  and ${writers.length - 10} more`] : []));
  if (!lines.length) lines.push("Nothing sets it.");
  return lines.join("\n");
}

/** A chip for a blackboard key: filled when the node sets it, outlined when it reads it. */
function keyChip(key) {
  const verb = key.role === "read" ? "reads" : key.role === "write" ? "sets" : "reads and sets";
  return h("span", {
    class: `key ${key.role}`,
    "data-key": key.value,
    style: `--hue:${hue(key.value)}`,
    title: `${key.field} ${verb} ${key.value}\n${keySources(key.value)}`,
  }, key.value);
}

/** The keys a node names itself that its wording leaves out, as chips; keys left at their defaults only light up on hover. */
function keyChips(node, used) {
  return m.nodeKeys(state.schema, node).filter((k) => k.named && !used?.has(k.field)).map(keyChip);
}

const parsed = new Map();

/** A field's value as a card words it; a key becomes its chip. */
function valueText(spec, node, name, pct) {
  const value = m.valueOf(spec, node, name);
  const key = m.nodeKeys(state.schema, node).find((k) => k.field === name);
  if (key) return keyChip(key);
  if (value == null || value === "") return "none";
  if (pct && typeof value === "number") return `${Math.round(value * 100)}%`;
  if (Array.isArray(value)) return value.map((v) => (v && typeof v === "object" ? v.type || "…" : v)).join(" or ");
  if (typeof value === "object") return value.type || [...(value.components || []), ...(value.tags || [])].join(" or ") || "…";
  return String(value);
}

/**
 * A node in words from labels.js: { parts, used, negated }, where used holds the fields the wording shows and negated
 * says it already reads the node's invert; null for a node with no wording.
 */
function wording(node) {
  const spec = state.schema.nodes[node[T]];
  let label = LABELS[node[T]];
  if (!spec || !label) return null;
  if (node[T] === "MobCommandPrecondition") {
    const checks = [];
    if (node.kinds?.length) checks.push(label);
    if (node.fight != null) checks.push("{fight?combat allowed|combat forbidden}");
    if (node.atGoal != null) checks.push("{atGoal?at destination|away from destination}");
    label = checks.join(", ") || "any order or none";
  }
  if (node[T] === "MobWaitOperator" && !node.maxKey && !node.minKey
      && m.valueOf(spec, node, "max") <= m.valueOf(spec, node, "min"))
    label = "Wait {min} s";
  const negated = Array.isArray(label) && !!node.invert;
  const text = Array.isArray(label) ? label[negated ? 1 : 0] : label;
  if (!parsed.has(text)) parsed.set(text, parse(text));
  const used = new Set(Array.isArray(label) ? ["invert"] : []);
  const draw = (parts) => parts.flatMap((part) => {
    if (typeof part === "string") return [part];
    used.add(part.field);
    if (!part.yes) return [valueText(spec, node, part.field, part.pct)];
    const value = m.valueOf(spec, node, part.field);
    return draw(value && !(Array.isArray(value) && !value.length) ? part.yes : part.no);
  });
  return { parts: draw(parsed.get(text)), used, negated };
}

/** What a compound is called on a card: its ID without the WG prefix and the Compound suffix. */
function compoundName(id) {
  const name = id.replace(/^WG(Numob|Crew)?/, "").replace(/Compound$/, "");
  return name ? name.replace(/([a-z0-9])([A-Z])/g, "$1 $2") : id;
}

/** A branch named for what it runs: its first subtree, else its last action. */
function branchTitle(branch) {
  const tasks = branch.tasks || [];
  const sub = tasks.find((t) => t[T] === "HTNCompoundTask");
  if (sub) return compoundName(sub.task || "?");
  const last = [...tasks].reverse().find((t) => t.operator);
  return last ? short(last.operator[T]) : "empty";
}

function keysOf(node) {
  return m.nodeKeys(state.schema, node).map((k) => k.value).join(" ");
}

/** Marks every chip, card and condition that uses the key. */
function highlight(key) {
  hotKey = key;
  const main = $("main");
  main.querySelectorAll(".hot").forEach((el) => el.classList.remove("hot"));
  main.classList.toggle("keyfocus", !!key);
  if (!key) return;
  main.style.setProperty("--hot", hue(key));
  const k = CSS.escape(key);
  main.querySelectorAll(`.key[data-key="${k}"], [data-keys~="${k}"]`).forEach((el) => el.classList.add("hot"));
}

function show(kind, id) {
  ui.view = { kind, id };
  ui.pick = null;
  render();
  $("main").scrollTo(0, 0);
}

/** The fields a node sets away from their defaults that its wording leaves out, as short text; keys show as chips. */
function fieldText(node, used) {
  const spec = state.schema.nodes[node[T]];
  const keyFields = new Set((spec?.keys || []).map((k) => k.field));
  const parts = [];
  for (const [name, value] of Object.entries(node)) {
    if (name === T || name === "invert" || used?.has(name) || keyFields.has(name) || spec && m.isDefault(spec, node, name)) continue;
    if (value === true) parts.push(name);
    else if (value === false) parts.push(`no ${name}`);
    else if (value === null) parts.push(`${name} none`);
    else if (Array.isArray(value)) parts.push(`${name} ${value.map((v) => (typeof v === "object" ? v.type || "…" : v)).join(", ")}`);
    else if (value && typeof value === "object") parts.push(`${name} …`);
    else parts.push(`${name} ${value}`);
  }
  return parts.join(" · ");
}

// ---------- the tree ----------

function guardRow(loc, condition, components) {
  const needs = m.nodeNeeds(state.schema, condition) || [];
  const lacks = components && m.missing(needs, components);
  const known = !!state.schema.nodes[condition[T]];
  const words = wording(condition);
  const extra = fieldText(condition, words?.used);
  return h("div", {
    class: `guard${samePick(loc) ? " picked" : ""}${lacks ? " lacks" : ""}${known ? "" : " unknown"}`,
    title: `${condition[T]}\n${summary(condition[T])}${lacks ? `\n${lackText(lacks)}` : ""}`,
    "data-keys": keysOf(condition),
    onclick: (e) => choose(loc, e),
    ...dragProps(loc),
  }, h("span", { class: "if" }, condition.invert && !words?.negated ? "if not" : "if"), " ",
  h("span", { class: "label" }, words ? words.parts : short(condition[T])),
  keyChips(condition, words?.used), extra ? h("small", null, ` ${extra}`) : null);
}

function compoundCard(id, path) {
  const compound = state.compounds.get(id);
  const loc = { kind: "compound", compound: id, path };
  const refs = m.references(state, id);
  const users = refs.compounds.length + refs.families.length;
  return h("div", { class: `card compound${samePick(loc) ? " picked" : ""}`, onclick: (e) => choose(loc, e), "data-path": path },
    h("div", { class: "kind" }, "selector · first branch that can run"),
    h("div", { class: "name" }, id, dirty.has(id) ? h("span", { class: "unsaved", title: "unsaved" }, " •") : null),
    plainComment(id) ? h("div", { class: "doc" }, plainComment(id)) : null,
    h("div", { class: "foot" }, `${(compound?.data.branches || []).length} branches`,
      id === state.schema.defaultRoot ? " · default root" : users ? ` · used by ${users}` : " · unused"));
}

/** A compound's branches, each with its steps under it. */
function branchKids(id, path, ancestors, components) {
  if (!state.compounds.has(id))
    return h("div", { class: "kids" }, h("div", { class: "tnode" }, h("div", { class: "card note" }, "Upstream compound; not edited here.")));

  const live = new Map();
  return h("div", { class: "kids" },
    branchesOf(id).map((branch, b) => branchNode(id, b, `${path}/${b}`, branch, ancestors, components, live)),
    h("div", { class: "tnode add" }, h("button", { class: "ghost", onclick: () => edit(id, () => (state.compounds.get(id).data.branches ||= []).push({ tasks: [] })) }, "+ branch")));
}

function branchNode(id, b, path, branch, ancestors, components, live) {
  const loc = { kind: "branch", compound: id, b, path };
  const reason = components ? m.deadReason(state, branch, components, live) : null;
  if (reason && ui.hideDead) return null;
  // A branch the checked family never runs shrinks to one line until it is opened.
  const compact = reason && !ui.expanded.has(path);
  const folded = reason ? compact : ui.folded.has(path);
  const tasks = branch.tasks || [];
  const fold = h("button", {
    class: "fold",
    title: compact ? "Show its conditions and steps" : folded ? "Show the steps" : "Hide the steps",
    onclick: (e) => { e.stopPropagation(); toggle(reason ? ui.expanded : ui.folded, path); },
  }, folded ? `▸ ${tasks.length}` : "▾");
  const card = h("div", {
    class: `card branch${samePick(loc) ? " picked" : ""}${components ? (reason ? " dead" : " live") : ""}${compact ? " compact" : ""}`,
    onclick: (e) => choose(loc, e),
    "data-path": path,
    title: reason ? fixTitle(reason) : null,
    ...dragProps(loc),
  },
  compact
    ? h("div", { class: "kind" }, h("span", { class: "idx" }, b), h("span", { class: "title" }, branchTitle(branch)), h("span", { class: "needs" }, needLine(reason, false)), fold)
    : [
      h("div", { class: "kind" }, h("span", { class: "idx" }, b), h("span", { class: "title" }, branchTitle(branch)), reason ? h("span", { class: "why" }, "· never runs") : null, fold),
      (branch.preconditions || []).length
        ? branch.preconditions.map((c, i) => guardRow({ kind: "cond", compound: id, b, t: null, c: i, path }, c, components))
        : h("div", { class: "guard always" }, "always"),
      reason ? fixLine(reason) : null,
    ]);

  if (folded) return h("div", { class: "tnode" }, card);
  // The add button shows on the selected branch and on an empty one; the inspector has it for every branch.
  const adding = !tasks.length || samePick(loc);
  return h("div", { class: "tnode" }, card, h("div", { class: "kids" },
    tasks.map((task, t) => taskNode(id, b, t, `${path}/${t}`, task, ancestors, components)),
    adding && h("div", { class: "tnode add" }, h("button", {
      class: "ghost",
      onclick: () => pickNode("operator", (type) => edit(id, () => (branch.tasks ||= []).push({ [T]: "HTNPrimitiveTask", operator: m.newNode(state.schema, type) }))),
    }, "+ step"))));
}

function taskNode(id, b, t, path, task, ancestors, components) {
  const loc = { kind: "task", compound: id, b, t, path };
  const picked = samePick(loc) ? " picked" : "";
  if (task[T] === "HTNCompoundTask") {
    const sub = task.task;
    const cycle = ancestors.includes(sub);
    const open = ui.open.has(path) && !cycle;
    const card = h("div", { class: `card subtree${picked}`, onclick: (e) => choose(loc, e), ondblclick: () => show("compound", sub), "data-path": path, ...dragProps(loc) },
      h("div", { class: "kind" }, h("span", { class: "idx" }, t + 1), " subtree",
        cycle ? null : h("button", { class: "fold", title: open ? "Hide its branches" : "Show its branches", onclick: (e) => { e.stopPropagation(); toggle(ui.open, path); } }, open ? "▾" : `▸ ${branchesOf(sub).length}`)),
      h("div", { class: "name" }, sub, dirty.has(sub) ? h("span", { class: "unsaved" }, " •") : null),
      plainComment(sub) ? h("div", { class: "doc" }, plainComment(sub)) : null,
      cycle ? h("div", { class: "why" }, "runs itself") : null);
    return h("div", { class: "tnode" }, card, open ? branchKids(sub, `${path}>${sub}`, [...ancestors, sub], components) : null);
  }

  const operator = task.operator || {};
  const needs = m.nodeNeeds(state.schema, operator) || [];
  const lacks = components && m.missing(needs, components);
  const known = !!state.schema.nodes[operator[T]];
  const words = task.operator ? wording(operator) : null;
  const extra = fieldText(operator, words?.used);
  return h("div", { class: "tnode" }, h("div", {
    class: `card action${picked}${lacks ? " lacks" : ""}${known ? "" : " unknown"}`,
    onclick: (e) => choose(loc, e),
    "data-path": path,
    title: `${operator[T] || "no action"}\n${summary(operator[T])}`,
    "data-keys": keysOf(operator),
    ...dragProps(loc),
  },
  h("div", { class: "kind" }, h("span", { class: "idx" }, t + 1), " action"),
  h("div", { class: "name" }, words ? words.parts : short(operator[T]), " ", keyChips(operator, words?.used)),
  extra ? h("div", { class: "fieldtext" }, extra) : null,
  (task.preconditions || []).map((c, i) => guardRow({ kind: "cond", compound: id, b, t, c: i, path }, c, components)),
  needs.length ? h("div", { class: "chips" }, needs.map((c) => chip([c, components && !components.has(c)]))) : null));
}

function toggle(set, key) {
  set.has(key) ? set.delete(key) : set.add(key);
  render();
}

function treeView(id) {
  const components = familyComponentsOrNull();
  const path = id;
  const folded = ui.folded.has(path);
  const branches = branchesOf(id);
  const live = new Map();
  const runnable = components ? branches.filter((b) => !m.whyDead(state, b, components, live)).length : null;
  return [
    h("div", { class: "crumbs" },
      h("b", null, id), ` · ${state.compounds.get(id).file}`,
      components ? h("span", { class: "fit" }, ` · ${ui.family} can run ${runnable} of ${branches.length} branches`) : null,
      h("span", { class: "spacer" }),
      components ? button(ui.hideDead ? "Show every branch" : `Hide what ${ui.family} never runs`, () => { ui.hideDead = !ui.hideDead; render(); }) : null,
      button("Open all subtrees", () => { openAll(id, id, [id], 0); render(); }),
      button("Close all", () => { ui.open.clear(); ui.folded.clear(); ui.expanded.clear(); render(); }),
      button("−", () => zoom(-0.1), { title: "Zoom out" }),
      h("span", { class: "zoom" }, `${Math.round(ui.zoom * 100)}%`),
      button("+", () => zoom(0.1), { title: "Zoom in" })),
    h("div", { class: "canvas", style: `zoom:${ui.zoom}` },
      h("div", { class: "tnode" }, compoundCard(id, path), folded ? null : branchKids(id, path, [id], components))),
  ];
}

function openAll(id, path, ancestors, depth) {
  if (depth > 6) return;
  branchesOf(id).forEach((branch, b) => (branch.tasks || []).forEach((task, t) => {
    if (task[T] !== "HTNCompoundTask" || ancestors.includes(task.task)) return;
    const here = `${path}/${b}/${t}`;
    ui.open.add(here);
    openAll(task.task, `${here}>${task.task}`, [...ancestors, task.task], depth + 1);
  }));
}

function zoom(by) {
  ui.zoom = Math.min(1.5, Math.max(0.4, Math.round((ui.zoom + by) * 10) / 10));
  render();
}

// ---------- the inspector ----------

function fieldInput(field, node, onSet) {
  const value = field.name in node ? node[field.name] : field.default;
  const set = (v) => onSet(field.name, v);
  switch (field.type) {
    case "bool":
      return h("input", { type: "checkbox", checked: !!value, onchange: (e) => set(e.target.checked) });
    case "int":
    case "float":
    case "timespan":
      return h("input", {
        type: "number", step: "any", value: value ?? "", title: field.type === "timespan" ? "seconds" : null,
        onchange: (e) => {
          if (e.target.value === "") return set(field.nullable ? null : 0);
          const number = Number(e.target.value);
          set(field.type === "int" ? Math.round(number) : number);
        },
      });
    case "enum":
      return h("select", { onchange: (e) => set(e.target.value === "null" ? null : e.target.value) },
        field.nullable ? h("option", { value: "null" }, "(none)") : null,
        field.values.map((v) => h("option", { value: v, selected: v === value }, v)));
    case "list":
      if (field.item === "enum") {
        const chosen = new Set(value || []);
        return h("div", { class: "toggles" }, field.values.map((v) => h("button", {
          class: chosen.has(v) ? "on" : "",
          onclick: () => set(field.values.filter((x) => (x === v ? !chosen.has(v) : chosen.has(x)))),
        }, v)));
      }
      return h("input", {
        type: "text", value: (value || []).join(", "), placeholder: `${field.item}, ${field.item}, …`,
        onchange: (e) => {
          const parts = e.target.value.split(",").map((s) => s.trim()).filter(Boolean);
          set(field.item === "int" || field.item === "float" ? parts.map(Number) : parts);
        },
      });
    case "string":
      return h("input", { type: "text", value: value ?? "", list: /key$/i.test(field.name) ? "keys" : null, onchange: (e) => set(e.target.value) });
    default:
      return h("textarea", {
        value: value === undefined ? "" : JSON.stringify(value, null, 1),
        placeholder: `${field.clr} as JSON`,
        onchange: (e) => {
          try {
            set(e.target.value.trim() ? JSON.parse(e.target.value) : undefined);
          } catch {
            e.target.classList.add("bad");
          }
        },
      });
  }
}

/** The fields of an operator or condition, with its type, help and needs. */
function nodeEditor(compound, node, kind, onRetype) {
  const spec = state.schema.nodes[node[T]];
  const components = familyComponentsOrNull();
  const needs = m.nodeNeeds(state.schema, node) || [];
  const change = (fn) => edit(compound, fn);
  const docs = state.docs[node[T]]?.fields || {};
  const fields = h("div", { class: "fields" });
  if (spec) {
    for (const field of spec.fields) {
      if (!(field.name in node) && !field.required) continue;
      fields.append(
        h("label", { title: docs[field.member] || "" }, field.name),
        fieldInput(field, node, (name, value) => change(() => {
          if (value === undefined) delete node[name];
          else node[name] = value;
        })),
        field.required ? h("span") : button("✕", () => change(() => delete node[field.name]), { title: "Back to the default" }));
    }
    const unset = spec.fields.filter((f) => !(f.name in node));
    if (unset.length) {
      fields.append(h("span"), h("select", {
        class: "adder",
        onchange: (e) => {
          const field = unset.find((f) => f.name === e.target.value);
          change(() => { node[field.name] = field.default ?? (field.type === "list" ? [] : field.type === "other" ? {} : ""); });
        },
      }, h("option", { value: "" }, "+ field"), unset.map((f) => h("option", { value: f.name, title: docs[f.member] || "" }, f.name))), h("span"));
    }
  } else {
    for (const [name, value] of Object.entries(node)) {
      if (name !== T) fields.append(h("label", null, name), h("code", null, JSON.stringify(value)), h("span"));
    }
  }

  return [
    h("div", { class: "nodehead" },
      h("b", null, node[T] || "(none)"),
      button("change", () => pickNode(kind, (t) => change(() => onRetype(t))), { title: "Pick another type" })),
    h("p", { class: "doc" }, spec ? summary(node[T]) || "No summary." : "Unknown node type."),
    needs.length ? h("p", null, "Needs ", needs.map((c) => chip([c, components && !components.has(c)]))) : null,
    fields,
  ];
}

function itemTools(loc, label) {
  const [list, index] = listOf(loc);
  return h("div", { class: "row" },
    button("↑", () => moveItem(loc, -1), { disabled: index === 0, title: "Move up (Alt+↑)" }),
    button("↓", () => moveItem(loc, 1), { disabled: index === list.length - 1, title: "Move down (Alt+↓)" }),
    button("Duplicate", () => duplicateItem(loc), { title: "Ctrl+D" }),
    button(`Delete ${label}`, () => removeItem(loc), { title: "Delete" }));
}

function sharedNote(loc) {
  if (loc.compound === ui.view.id) return null;
  const refs = m.references(state, loc.compound);
  const users = refs.compounds.length + refs.families.length;
  return h("p", { class: "shared" }, `Part of `, h("button", { class: "link", onclick: () => show("compound", loc.compound) }, loc.compound),
    users > 1 ? `, which ${users} others use: an edit here changes all of them.` : ".");
}

function addCondition(loc, owner) {
  pickNode("precondition", (type) => edit(loc.compound, () => (owner.preconditions ||= []).push(m.newNode(state.schema, type))));
}

function inspector() {
  const loc = ui.pick;
  const item = itemOf(loc);
  if (!loc || !item) {
    return [
      h("h3", null, "Inspector"),
      h("p", { class: "doc" }, "Click a card to edit it. Drag cards to reorder them: drop a step on a branch to move it there, or a condition on a branch or step to make it guard that."),
      h("p", { class: "doc" }, "Blackboard keys show as coloured chips: filled where a node sets the key, outlined where it reads it. Point at one to light up every use of that key in view; its tooltip lists where the key is set."),
      h("p", { class: "doc" }, "Keys: Delete removes, Alt+↑/↓ moves, Ctrl+D duplicates, Ctrl+Z undoes, Ctrl+S saves, Esc clears the selection."),
    ];
  }

  const components = familyComponentsOrNull();
  if (loc.kind === "compound") {
    const refs = m.references(state, loc.compound);
    const compound = state.compounds.get(loc.compound);
    return [
      h("h3", null, "Compound"),
      h("h2", null, loc.compound),
      h("p", { class: "doc" }, "Tries its branches top to bottom and runs the first whose conditions all pass."),
      plainComment(loc.compound) ? h("p", { class: "note" }, plainComment(loc.compound)) : null,
      h("p", null, `${compound.file}. Used by `,
        loc.compound === state.schema.defaultRoot ? "every family without a root" : null,
        refs.families.map((f) => h("button", { class: "link", onclick: () => show("family", f) }, `${f} (root) `)),
        refs.compounds.map((c) => h("button", { class: "link", onclick: () => show("compound", c) }, `${c} `)),
        !refs.compounds.length && !refs.families.length && loc.compound !== state.schema.defaultRoot ? "nothing." : null),
      h("div", { class: "row" },
        button("+ branch", () => edit(loc.compound, () => (compound.data.branches ||= []).push({ tasks: [] }))),
        button("Delete compound", () => {
          if (!confirm(`Delete ${loc.compound}?`)) return;
          edit(null, () => {
            state.compounds.delete(loc.compound);
            dirty.delete(loc.compound);
            if (!compound.isNew) removed.set(loc.compound, compound.file);
          });
          show("compound", state.schema.defaultRoot);
        }, { disabled: refs.compounds.length + refs.families.length > 0 || loc.compound === state.schema.defaultRoot, title: "Only a compound nothing uses can go" })),
    ];
  }

  if (loc.kind === "branch") {
    const reason = components ? m.deadReason(state, item, components) : null;
    const why = m.reasonText(reason);
    return [
      h("h3", null, `Branch ${loc.b}`),
      sharedNote(loc),
      h("p", { class: "doc" }, "Runs its steps in order when every condition passes and no branch above it can run."),
      components ? h("p", { class: why ? "why" : "ok" }, why ? `${ui.family} never runs this: ${why}.` : `${ui.family} can run this.`) : null,
      reason ? fixLine(reason) : null,
      h("div", { class: "row" },
        button("+ condition", () => addCondition(loc, item)),
        button("+ action", () => pickNode("operator", (type) => edit(loc.compound, () => (item.tasks ||= []).push({ [T]: "HTNPrimitiveTask", operator: m.newNode(state.schema, type) })))),
        button("+ subtree", () => pickCompound((sub) => edit(loc.compound, () => (item.tasks ||= []).push({ [T]: "HTNCompoundTask", task: sub }))))),
      itemTools(loc, "branch"),
    ];
  }

  if (loc.kind === "cond") {
    return [
      h("h3", null, loc.t == null ? `Condition of branch ${loc.b}` : `Condition of step ${loc.t + 1}`),
      sharedNote(loc),
      nodeEditor(loc.compound, item, "precondition", (type) => { listOf(loc)[0][loc.c] = m.newNode(state.schema, type); }),
      itemTools(loc, "condition"),
    ];
  }

  if (item[T] === "HTNCompoundTask") {
    return [
      h("h3", null, `Step ${loc.t + 1}: subtree`),
      sharedNote(loc),
      h("h2", null, item.task),
      plainComment(item.task) ? h("p", { class: "note" }, plainComment(item.task)) : null,
      h("div", { class: "row" },
        button("Open", () => show("compound", item.task), { title: "Show it on its own (or double-click the card)" }),
        button("Change", () => pickCompound((sub) => edit(loc.compound, () => { item.task = sub; })))),
      itemTools(loc, "step"),
    ];
  }

  const extra = state.schema.primitiveTask.filter((f) => f.name in item);
  return [
    h("h3", null, `Step ${loc.t + 1}: action`),
    sharedNote(loc),
    item.operator
      ? nodeEditor(loc.compound, item.operator, "operator", (type) => { item.operator = m.newNode(state.schema, type); })
      : button("Choose an action", () => pickNode("operator", (type) => edit(loc.compound, () => { item.operator = m.newNode(state.schema, type); }))),
    extra.length ? h("div", { class: "fields" }, extra.map((f) => [h("label", null, f.name),
      fieldInput(f, item, (name, value) => edit(loc.compound, () => { item[name] = value; })),
      button("✕", () => edit(loc.compound, () => delete item[f.name]))])) : null,
    h("div", { class: "row" }, button("+ only if", () => addCondition(loc, item), { title: "A condition checked just before this step" })),
    itemTools(loc, "step"),
  ];
}

/** The tree's problems, then any wording in labels.js that names a node or field that is gone. */
function allProblems() {
  return [...m.validate(state), ...checkLabels(state.schema).map((message) => ({ level: "warn", compound: null, branch: null, message }))];
}

function problemsView() {
  const problems = allProblems();
  return problems.length
    ? problems.map((p) => h("button", {
      class: `problem ${p.level}`,
      onclick: () => {
        if (!p.compound) return p.family ? show("family", p.family) : null;
        ui.view = { kind: "compound", id: p.compound };
        ui.pick = p.branch != null ? { kind: "branch", compound: p.compound, b: p.branch, path: `${p.compound}/${p.branch}` } : null;
        ui.tab = "inspect";
        render();
        document.querySelector(`[data-path="${p.compound}/${p.branch}"]`)?.scrollIntoView({ block: "center", inline: "center" });
      },
    }, p.message, h("small", null, [p.family, p.compound, p.branch != null ? `branch ${p.branch}` : null].filter(Boolean).join(" · "))))
    : [h("p", { class: "doc" }, "No problems.")];
}

// ---------- the family page and the side list ----------

function familyView(id) {
  const family = state.families.get(id);
  const components = m.familyComponents(state, id);
  const root = family.root || state.schema.defaultRoot;
  const live = new Map();
  const branches = branchesOf(root);
  const runnable = branches.filter((b) => !m.whyDead(state, b, components, live)).length;
  const setRoot = (value) => edit(null, () => {
    family.root = value || null;
    familiesDirty.add(id);
  });

  return [
    h("div", { class: "page" },
      h("h2", null, id),
      h("div", { class: "meta" }, `${family.file}${familiesDirty.has(id) ? " • unsaved" : ""}`),
      family.data.desc ? h("p", null, family.data.desc) : null,
      h("h3", null, "Traits"), h("p", null, (family.data.traits || []).join(", ") || "none"),
      h("h3", null, "Components its traits give"), h("p", null, [...components].sort().map((c) => chip(c))),
      h("h3", null, "Root task"),
      h("p", null,
        h("select", { onchange: (e) => setRoot(e.target.value) },
          h("option", { value: "" }, `default (${state.schema.defaultRoot})`),
          [...state.compounds.keys()].sort().map((c) => h("option", { value: c, selected: c === family.root }, c))),
        " ", button("Show the tree", () => { ui.family = id; show("compound", root); }, { title: "Open the root, checked against this family" }),
        " ", button("New root from the default", () => newCompound({
          id: `WGNumob${id}Compound`,
          file: "Numob/family_roots.yml",
          comment: `${id}: the default root's branches its traits can run.`,
          data: m.rootFor(state, id, ""),
          after: (name) => { family.root = name; familiesDirty.add(id); },
        }), { title: "Copies the default root, keeping only the branches this family can run" })),
      h("p", null, `${id} can run ${runnable} of the ${branches.length} branches of ${root}.`)),
  ];
}

function sideList() {
  const words = ui.filter.toLowerCase();
  const match = (text) => text.toLowerCase().includes(words);
  const roots = new Set([state.schema.defaultRoot, ...[...state.families.values()].map((f) => f.root).filter(Boolean)]);
  const link = (kind, id, extra) => h("a", {
    href: "#",
    class: [ui.view?.kind === kind && ui.view.id === id ? "on" : "", (kind === "family" ? familiesDirty : dirty).has(id) ? "dirty" : ""].join(" "),
    onclick: (e) => { e.preventDefault(); show(kind, id); },
  }, id, extra ? h("small", null, ` ${extra}`) : null);
  const families = [...state.families.values()].filter((f) => match(f.id)).sort((a, b) => a.id.localeCompare(b.id));
  const moduleOf = (c) => state.compounds.get(c).file.split("/")[0];
  const compounds = [...state.compounds.keys()].filter(match).sort();
  const numob = compounds.filter((c) => moduleOf(c) === "Numob");

  // Every other module's trees under its own heading: the ones nothing else runs first, marked as roots.
  const used = new Set();
  for (const compound of state.compounds.values()) {
    for (const branch of compound.data.branches || []) {
      for (const task of branch.tasks || []) if (task[m.TYPE] === "HTNCompoundTask") used.add(task.task);
    }
  }
  const modules = [...new Set(compounds.map(moduleOf))].filter((name) => name !== "Numob").sort();
  return [
    h("h3", null, "Root tasks"), numob.filter((c) => roots.has(c)).map((c) => link("compound", c)),
    h("h3", null, "Subtrees"), numob.filter((c) => !roots.has(c)).map((c) => link("compound", c)),
    h("h3", null, "Families"), families.map((f) => link("family", f.id, f.root ? "own root" : "")),
    modules.map((name) => {
      const own = compounds.filter((c) => moduleOf(c) === name);
      return [
        h("h3", null, name),
        own.filter((c) => !used.has(c)).map((c) => link("compound", c, "root")),
        own.filter((c) => used.has(c)).map((c) => link("compound", c)),
      ];
    }),
  ];
}

function render() {
  if (!state) return;
  if (!ui.view || !exists(ui.view)) ui.view = { kind: "compound", id: state.schema.defaultRoot };
  if (ui.pick && !itemOf(ui.pick)) ui.pick = null;
  const main = $("main");
  const [left, top] = [main.scrollLeft, main.scrollTop];
  keyIndex = m.keyUses(state);

  $("family").replaceChildren(h("option", { value: "" }, "(none)"),
    ...[...state.families.keys()].sort().map((f) => h("option", { value: f, selected: f === ui.family }, f)));
  $("keys").replaceChildren(...[...m.knownKeys(state)].sort().map((k) => h("option", { value: k })));
  $("lists").replaceChildren(...sideList().flat(Infinity));
  main.replaceChildren(...[ui.view.kind === "family" ? familyView(ui.view.id) : treeView(ui.view.id)].flat(Infinity).filter(Boolean));
  main.scrollLeft = left;
  main.scrollTop = top;
  if (hotKey) highlight(hotKey);

  const problems = allProblems();
  const errors = problems.filter((p) => p.level === "error").length;
  $("tab-inspect").classList.toggle("on", ui.tab === "inspect");
  $("tab-problems").classList.toggle("on", ui.tab === "problems");
  $("tab-problems").textContent = problems.length ? `Problems (${errors} / ${problems.length - errors})` : "Problems";
  $("tab-problems").classList.toggle("bad", errors > 0);
  $("panel").replaceChildren(...(ui.tab === "problems" ? problemsView() : inspector()).flat(Infinity).filter(Boolean));

  const count = changeCount();
  $("save").textContent = count ? `Save (${count})` : "Save";
  $("save").disabled = !count;
  $("upload").disabled = !count;
  $("undo").disabled = !history.length;
}

// ---------- wiring ----------

$("family").addEventListener("change", (e) => { ui.family = e.target.value; render(); });
$("filter").addEventListener("input", (e) => { ui.filter = e.target.value; $("lists").replaceChildren(...sideList().flat(Infinity)); });
$("save").addEventListener("click", save);
$("upload").addEventListener("click", upload);
$("undo").addEventListener("click", undo);
$("new").addEventListener("click", () => newCompound());
$("tab-inspect").addEventListener("click", () => { ui.tab = "inspect"; render(); });
$("tab-problems").addEventListener("click", () => { ui.tab = "problems"; render(); });
$("main").addEventListener("click", (e) => {
  if (e.target.closest(".card, button, input, select, textarea")) return;
  ui.pick = null;
  render();
});
$("main").addEventListener("mouseover", (e) => {
  const key = e.target.closest(".key")?.dataset.key || null;
  if (key !== hotKey) highlight(key);
});
$("main").addEventListener("mouseleave", () => highlight(null));
$("main").addEventListener("wheel", (e) => {
  if (!e.ctrlKey) return;
  e.preventDefault();
  zoom(e.deltaY < 0 ? 0.1 : -0.1);
}, { passive: false });
$("revert").addEventListener("click", () => {
  if (!changeCount() || confirm("Drop every unsaved change?")) load();
});

document.addEventListener("keydown", (e) => {
  if (document.querySelector("dialog[open]")) return;
  const typing = ["INPUT", "TEXTAREA", "SELECT"].includes(document.activeElement?.tagName);
  if ((e.ctrlKey || e.metaKey) && e.key === "s") { e.preventDefault(); save(); return; }
  if (typing) return;
  if ((e.ctrlKey || e.metaKey) && e.key === "z") { e.preventDefault(); undo(); return; }
  const loc = ui.pick;
  if (e.key === "Escape") { ui.pick = null; render(); return; }
  if (!loc || loc.kind === "compound") return;
  if (e.key === "Delete" || e.key === "Backspace") { e.preventDefault(); removeItem(loc); }
  else if (e.altKey && e.key === "ArrowUp") { e.preventDefault(); moveItem(loc, -1); }
  else if (e.altKey && e.key === "ArrowDown") { e.preventDefault(); moveItem(loc, 1); }
  else if ((e.ctrlKey || e.metaKey) && e.key === "d") { e.preventDefault(); duplicateItem(loc); }
});

window.addEventListener("beforeunload", (e) => {
  if (changeCount()) e.preventDefault();
});

load().catch((error) => {
  $("main").replaceChildren(h("p", { class: "empty" }, `Could not load: ${error.message}`));
});
