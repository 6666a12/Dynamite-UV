import { test } from "node:test"
import assert from "node:assert/strict"
import { listeningRange, resolveRange, viewport } from "../src/ui/ranges.ts"

const beats = [0, 0.5, 1, 1.5, 2, 3, 4, 5, 6].map((time, beat) => ({ time, beat, bar: String(beat / 4) }))
const drag = { mode: "new", origin: 2.04, initial: null }
test("reverse selection snaps and retains the original exact points", () => {
  const selected = resolveRange(drag, 0.43, beats, 6, false)
  assert.equal(selected.from, beats[1])
  assert.equal(selected.until, beats[4])
  assert.deepEqual(listeningRange(selected, beats, 6, true), { from: beats[0], until: beats[5] })
  assert.equal(resolveRange(drag, 2, beats, 6, false), null)
  assert.deepEqual(resolveRange(drag, 0.43, beats, 6, true), { from: { time: 0.43 }, until: { time: 2.04 } })
})
test("translation across a tempo change retains beat count, resizing retains the opposite edge", () => {
  const initial = { from: beats[1], until: beats[4] }
  const moved = resolveRange({ mode: "move", origin: 1, initial }, 3, beats, 6, false)
  assert.deepEqual(moved, { from: beats[4], until: beats[7] })
  const resized = resolveRange({ mode: "right", origin: 2, initial }, 3.8, beats, 6, false)
  assert.deepEqual(resized, { from: beats[1], until: beats[6] })
  assert.deepEqual(resolveRange({ mode: "move", origin: 1, initial }, -3, beats, 6, true), {
    from: { time: 0 },
    until: { time: 1.5 },
  })
})
test("no negative viewport at full zoom or past the tail", () => {
  assert.deepEqual(viewport(-1, 10, 6), { left: 0, width: 6 })
  assert.deepEqual(viewport(8, 0.1, 6), { left: 5.75, width: 0.25 })
})
