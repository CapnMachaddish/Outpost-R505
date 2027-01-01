import assert from "node:assert/strict";
import test from "node:test";
import { buildState, familyComponents, isLive, validate } from "./model.js";

const idle = "WGNumobSlotIdle";
const duty = "WGNumobSlotDuty";
const branch = (task) => ({ tasks: [{ "!type": "HTNCompoundTask", task }] });

function fixture() {
  const schema = { knownKeys: [], compounds: ["IdleCompound"], nodes: {} };
  const prototypes = [
    { type: "htnCompound", id: idle, branches: [] },
    { type: "htnCompound", id: duty, branches: [] },
    { type: "htnCompound", id: "WGVisit", branches: [branch("IdleCompound")] },
    { type: "mobTrait", id: "WGVisits", slots: { [idle]: ["WGVisit"] } },
    { type: "mobFamily", id: "WGClerks", traits: ["WGVisits"] },
    { type: "mobFamily", id: "WGOther", traits: [] },
  ];
  return buildState(schema, {}, [{ path: "test.yml", comments: {}, prototypes }]);
}

test("a component-identical family needs its own trait to run a slot", () => {
  const state = fixture();
  assert.deepEqual(validate(state), []);
  assert.equal(isLive(state, idle, familyComponents(state, "WGClerks")), true);
  assert.equal(isLive(state, idle, familyComponents(state, "WGOther")), false);
});

test("injected branches cannot close a cycle through another slot", () => {
  const state = fixture();
  state.compounds.get("WGVisit").data.branches = [branch(duty)];
  state.traits.get("WGVisits").slots[duty] = [idle];
  assert.ok(validate(state).some((problem) => problem.message.includes("cycle")));
});

test("an arbitrary empty compound is not a shared slot", () => {
  const state = fixture();
  state.compounds.set("WGOtherSlot", { id: "WGOtherSlot", data: { branches: [] } });
  state.traits.get("WGVisits").slots.WGOtherSlot = ["WGVisit"];
  assert.ok(validate(state).some((problem) => problem.message.includes("shared Numob slot")));
});
