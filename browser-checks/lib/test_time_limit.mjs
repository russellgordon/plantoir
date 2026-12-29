// Tests for lib/time_limit.mjs. Run by lib/test_rendered_lib.py.
import assert from "node:assert/strict"
import { withinLimit } from "./time_limit.mjs"

assert.deepEqual(await withinLimit(Promise.resolve(7), 1000), { answer: 7 })
assert.deepEqual(await withinLimit(new Promise(() => {}), 20), { ranOut: true })
await assert.rejects(withinLimit(Promise.reject(new Error("broke")), 1000), /broke/)
// Work that fails after its limit is no longer anyone's failure.
let failLate
const late = new Promise((_, reject) => { failLate = () => reject(new Error("late")) })
assert.deepEqual(await withinLimit(late, 20), { ranOut: true })
failLate()
await new Promise((resolve) => setImmediate(resolve))
console.log("OK: work that never answers is given up at its limit")
