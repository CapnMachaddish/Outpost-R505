// The numob editor's data rules: what a node needs, which branches a family can run, and what is wrong with a tree.
// Pure functions with no DOM, so they can be checked under node.

export const TYPE = "!type";

/** Builds the editor state from the server's snapshot. */
export function buildState(schema, docs, files) {
  const state = {
    schema,
    docs: docs || {},
    compounds: new Map(),
    families: new Map(),
    traits: new Map(),
    files: files.map((f) => f.path),
  };
  for (const file of files) {
    for (const data of file.prototypes) {
      if (data.type === "htnCompound")
        state.compounds.set(data.id, { id: data.id, file: file.path, data, comment: file.comments[data.id] || "" });
      else if (data.type === "mobFamily")
        state.families.set(data.id, { id: data.id, file: file.path, data, root: data.root || null });
      else if (data.type === "mobTrait")
        state.traits.set(data.id, data);
    }
  }
  return state;
}

/** The component names a trait gives, its parents' included, as prototype inheritance merges them. */
export function traitComponents(state, traitId, components = new Set(), seen = new Set()) {
  if (seen.has(traitId)) return components;
  seen.add(traitId);
  const trait = state.traits.get(traitId);
  if (!trait) return components;
  for (const parent of [trait.parent || []].flat()) traitComponents(state, parent, components, seen);
  for (const entry of trait.components || []) {
    if (entry && entry.type) components.add(entry.type);
  }
  return components;
}

// Keep trait ownership separate from the component names shown by the editor.
class FamilyComponents extends Set {
  constructor(traits) {
    super(["Numob"]);
    this.traits = traits;
  }
}

/** The component names a family's traits give its mobs. */
export function familyComponents(state, familyId) {
  const family = state.families.get(familyId);
  const components = new FamilyComponents(family?.data.traits || []);
  if (!family) return components;
  for (const traitId of family.data.traits || []) traitComponents(state, traitId, components);
  // A family matched by a whitelist of components can count on its members having them.
  for (const name of (family.data.whitelist && family.data.whitelist.components) || []) components.add(name);
  return components;
}

/** A node's schema field, or undefined. */
export function fieldOf(spec, name) {
  return spec && spec.fields.find((f) => f.name === name);
}

/** A field's value on the node, or its default when the node leaves it out. */
export function valueOf(spec, node, name) {
  if (name in node) return node[name];
  const field = fieldOf(spec, name);
  return field ? field.default : undefined;
}

function same(a, b) {
  return JSON.stringify(a) === JSON.stringify(b);
}

/** The components a node needs as configured, or null when its type is unknown. */
export function nodeNeeds(schema, node) {
  const spec = schema.nodes[node[TYPE]];
  if (!spec) return null;
  if (!spec.requires) return [];
  if (!spec.requiresWhen) return spec.requires;

  const rows = spec.requiresWhen;
  const names = Object.keys(rows[0].when);
  const lists = names.filter((n) => Array.isArray(rows[0].when[n]));
  const scalars = names.filter((n) => !lists.includes(n));
  const matching = rows.filter((row) => scalars.every((n) => same(row.when[n], valueOf(spec, node, n))));

  // A list switch means "any of these": a component is needed only if every listed value needs it.
  let choices = [matching];
  for (const name of lists) {
    const value = valueOf(spec, node, name) || [];
    const picks = value.length ? value.map((v) => [v]) : [[]];
    choices = choices.flatMap((set) => picks.map((pick) => set.filter((row) => same(row.when[name], pick))));
  }

  let needs = null;
  for (const set of choices) {
    const row = set[0];
    if (!row) continue;
    const here = new Set(row.requires);
    if (row.listed) {
      for (const entry of node[row.listed] || []) {
        if (entry && entry.type) here.add(entry.type);
      }
    }
    needs = needs ? new Set([...needs].filter((c) => here.has(c))) : here;
  }
  return needs ? [...needs].sort() : spec.requires;
}

/** The first component in needs that the set lacks, or null. */
export function missing(needs, components) {
  return (needs || []).find((c) => !components.has(c)) || null;
}

/** Whether the node leaves the field at its default. */
export function isDefault(spec, node, name) {
  const field = fieldOf(spec, name);
  return !!field && (!(name in node) || same(node[name], field.default));
}

/** The blackboard keys a node uses: { field, role, value, named }, named when the node sets the field itself. */
export function nodeKeys(schema, node) {
  const spec = schema.nodes[node[TYPE]];
  return ((spec && spec.keys) || [])
    .map((key) => ({ ...key, value: valueOf(spec, node, key.field), named: key.field in node }))
    .filter((key) => key.value);
}

/** Every use of each key in the files: key → { writes, reads }, each a list of { compound, type }. */
export function keyUses(state) {
  const uses = new Map();
  for (const compound of state.compounds.values()) {
    for (const branch of compound.data.branches || []) {
      for (const { node } of branchNodes(branch)) {
        for (const key of nodeKeys(state.schema, node)) {
          if (!uses.has(key.value)) uses.set(key.value, { writes: [], reads: [] });
          const entry = { compound: compound.id, type: node[TYPE] };
          if (key.role !== "read") uses.get(key.value).writes.push(entry);
          if (key.role !== "write") uses.get(key.value).reads.push(entry);
        }
      }
    }
  }
  return uses;
}

/** The traits whose components include the component. */
export function traitsGiving(state, component) {
  return [...state.traits.values()].filter((t) => !t.abstract && traitComponents(state, t.id).has(component)).map((t) => t.id).sort();
}

/**
 * Why a branch can never run for a mob with only these components, or null when it can: { node, lacks } for a node
 * that needs components the mob lacks, or { subtree, lacks } for a subtree with no branch it can run, where lacks
 * holds every component whose absence stops one of the subtree's branches.
 */
export function deadReason(state, branch, components, live = new Map(), seen = new Set()) {
  const lacking = (node) => {
    const lacks = (nodeNeeds(state.schema, node) || []).filter((c) => !components.has(c));
    return lacks.length ? { node: node[TYPE], lacks } : null;
  };
  for (const condition of branch.preconditions || []) {
    const reason = lacking(condition);
    if (reason) return reason;
  }
  for (const task of branch.tasks || []) {
    if (task[TYPE] === "HTNCompoundTask") {
      if (isLive(state, task.task, components, live)) continue;
      const lacks = new Set();
      if (!seen.has(task.task)) {
        const inner = new Set([...seen, task.task]);
        for (const sub of state.compounds.get(task.task)?.data.branches || []) {
          for (const c of deadReason(state, sub, components, live, inner)?.lacks || []) lacks.add(c);
        }
      }
      return { subtree: task.task, lacks: [...lacks].sort() };
    }
    for (const condition of task.preconditions || []) {
      const reason = lacking(condition);
      if (reason) return reason;
    }
    if (task.operator) {
      const reason = lacking(task.operator);
      if (reason) return reason;
    }
  }
  return null;
}

/** Why a branch can never run for a mob with only these components, as text, or null when it can. */
export function whyDead(state, branch, components, live = new Map()) {
  return reasonText(deadReason(state, branch, components, live));
}

/** A deadReason as text, or null. */
export function reasonText(reason) {
  if (!reason) return null;
  return reason.subtree ? `no branch of ${reason.subtree} can run` : `${reason.node} needs ${reason.lacks[0]}`;
}

/** Whether any branch of the compound can run for a mob with only these components. */
export function isLive(state, id, components, live = new Map()) {
  if (live.has(id)) return live.get(id);
  live.set(id, true);
  const compound = state.compounds.get(id);
  if (components instanceof FamilyComponents && sharedSlots.has(id)) {
    const owned = components.traits.some((trait) =>
      (state.traits.get(trait)?.slots?.[id] || []).some((tree) => isLive(state, tree, components, live)));
    live.set(id, owned);
    return owned;
  }
  // A compound outside the numob files is upstream's, whose nodes need no numob components.
  const result = compound
    ? (compound.data.branches || []).some((b) => !whyDead(state, b, components, live))
    : state.schema.compounds.includes(id);
  live.set(id, result);
  return result;
}

/** Compounds and families that point at the compound. */
export function references(state, id) {
  const compounds = [];
  for (const compound of state.compounds.values()) {
    if (compound.id !== id && JSON.stringify(compound.data.branches || []).includes(`"task":${JSON.stringify(id)}`))
      compounds.push(compound.id);
  }
  const families = [...state.families.values()].filter((f) => f.root === id).map((f) => f.id);
  return { compounds, families };
}

/** Every operator and precondition in a branch, with a path that names where it sits. */
export function* branchNodes(branch) {
  for (const [i, condition] of (branch.preconditions || []).entries()) yield { node: condition, where: `condition ${i + 1}` };
  for (const [i, task] of (branch.tasks || []).entries()) {
    if (task[TYPE] === "HTNCompoundTask") continue;
    if (task.operator) yield { node: task.operator, where: `task ${i + 1}`, writes: true };
    for (const [j, condition] of (task.preconditions || []).entries())
      yield { node: condition, where: `task ${i + 1} condition ${j + 1}` };
  }
}

/** Blackboard keys some node in the tree fills, plus the keys the game sets itself. */
export function knownKeys(state) {
  const keys = new Set(state.schema.knownKeys);
  for (const [key, uses] of keyUses(state)) {
    if (uses.writes.length) keys.add(key);
  }
  return keys;
}

function checkNode(state, node, report) {
  const spec = state.schema.nodes[node[TYPE]];
  if (!spec) {
    report("error", `unknown node ${node[TYPE]}`);
    return;
  }
  for (const field of spec.fields) {
    if (field.required && !(field.name in node)) report("error", `${node[TYPE]} needs ${field.name}`);
  }
  for (const [name, value] of Object.entries(node)) {
    if (name === TYPE) continue;
    const field = fieldOf(spec, name);
    if (!field) {
      report("error", `${node[TYPE]} has no field ${name}`);
      continue;
    }
    if (field.type === "enum" && value !== null && !field.values.includes(value))
      report("error", `${node[TYPE]}.${name} is ${value}, not one of ${field.values.join(", ")}`);
    if (field.type === "list" && field.values && Array.isArray(value)) {
      for (const item of value) {
        if (!field.values.includes(item)) report("error", `${node[TYPE]}.${name} has ${item}, not one of ${field.values.join(", ")}`);
      }
    }
  }
}

const sharedSlots = new Set(["WGNumobSlotReflex", "WGNumobSlotCombat", "WGNumobSlotDuty", "WGNumobSlotIdle"]);

// Follow both YAML edges and the branches that the server injects at load time.
function reachesSlot(state, id, slot, seen = new Set()) {
  if (id === slot) return true;
  if (seen.has(id)) return false;
  seen.add(id);
  for (const branch of state.compounds.get(id)?.data.branches || []) {
    for (const task of branch.tasks || []) {
      if (task[TYPE] === "HTNCompoundTask" && reachesSlot(state, task.task, slot, seen)) return true;
    }
  }
  if (sharedSlots.has(id)) {
    for (const trait of state.traits.values()) {
      if (trait.abstract) continue;
      for (const child of trait.slots?.[id] || []) {
        if (reachesSlot(state, child, slot, seen)) return true;
      }
    }
  }
  return false;
}

/** Every problem in the tree: { level, compound, branch, message }. */
export function validate(state) {
  const problems = [];
  const keys = knownKeys(state);
  for (const compound of state.compounds.values()) {
    const branches = compound.data.branches || [];
    // An explicit `branches: []` is a slot the traits' `slots` fill at runtime (MobTraitSlotSystem).
    if (!branches.length && !Array.isArray(compound.data.branches))
      problems.push({ level: "error", compound: compound.id, branch: null, message: "has no branches" });
    for (const [b, branch] of branches.entries()) {
      const report = (level, message) => problems.push({ level, compound: compound.id, branch: b, message });
      if (!(branch.tasks || []).length) report("error", "has no tasks");
      for (const task of branch.tasks || []) {
        if (task[TYPE] === "HTNCompoundTask") {
          if (task !== branch.tasks[branch.tasks.length - 1])
            report("error", "Put subtrees last. The planner queues their children after the remaining tasks.");
          if (!state.compounds.has(task.task) && !state.schema.compounds.includes(task.task))
            report("error", `runs ${task.task || "nothing"}, which does not exist`);
        } else if (task[TYPE] === "HTNPrimitiveTask") {
          if (!task.operator) report("error", "has a task with no operator");
        } else {
          report("error", `has an unknown task ${task[TYPE]}`);
        }
      }
      for (const { node } of branchNodes(branch)) {
        checkNode(state, node, report);
        const spec = state.schema.nodes[node[TYPE]];
        for (const key of (spec && spec.keys) || []) {
          const value = valueOf(spec, node, key.field);
          if (key.role === "read" && value && !keys.has(value))
            report("warn", `${node[TYPE]}.${key.field} reads ${value}, which nothing sets`);
        }
      }
    }
  }

  for (const family of state.families.values()) {
    if (!family.root) continue;
    if (!state.compounds.has(family.root)) {
      problems.push({ level: "error", family: family.id, compound: null, branch: null, message: `root ${family.root} does not exist` });
      continue;
    }
    const components = familyComponents(state, family.id);
    const live = new Map();
    for (const [b, branch] of (state.compounds.get(family.root).data.branches || []).entries()) {
      const why = whyDead(state, branch, components, live);
      if (why) problems.push({ level: "error", family: family.id, compound: family.root, branch: b, message: `${family.id} can never run this branch: ${why}` });
    }
  }
  for (const trait of state.traits.values()) {
    for (const [slot, subtrees] of Object.entries(trait.slots || {})) {
      const report = (message) => problems.push({ level: "error", compound: slot, branch: null, message });
      const target = state.compounds.get(slot);
      if (!target) report(`trait ${trait.id} fills a slot that doesn't exist`);
      else if (!sharedSlots.has(slot)) report(`trait ${trait.id} needs a shared Numob slot`);
      else if ((target.data.branches || []).length) report(`trait ${trait.id} fills it, but it is not an empty slot`);
      for (const subtree of subtrees || []) {
        if (!state.compounds.has(subtree)) report(`trait ${trait.id} adds ${subtree}, which doesn't exist`);
        else if (reachesSlot(state, subtree, slot)) report(`trait ${trait.id} introduces a cycle through ${subtree}`);
      }
    }
  }
  return problems;
}

/** A copy of the default root keeping only the branches the family can run. */
export function rootFor(state, familyId, id) {
  const components = familyComponents(state, familyId);
  const source = state.compounds.get(state.schema.defaultRoot);
  const live = new Map();
  const branches = (source.data.branches || []).filter((b) => !whyDead(state, b, components, live));
  return { type: "htnCompound", id, branches: structuredClone(branches) };
}

/** A new node of the type, with its required fields filled with their defaults. */
export function newNode(schema, type) {
  const node = { [TYPE]: type };
  for (const field of schema.nodes[type].fields) {
    if (field.required) node[field.name] = field.default ?? (field.type === "list" ? [] : field.type === "string" ? "" : null);
  }
  return node;
}
