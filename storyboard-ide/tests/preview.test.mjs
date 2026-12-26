import { test, after } from "node:test"
import assert from "node:assert/strict"
import { createHash } from "node:crypto"
import { spawn } from "node:child_process"
import { createInterface } from "node:readline"
import { cpSync, readFileSync, writeFileSync, readdirSync, mkdtempSync, rmSync } from "node:fs"
import { join, resolve } from "node:path"
import { once } from "node:events"

const root = resolve("dist/demo")
const fixture = () => {
  const dir = mkdtempSync(resolve("dist/test-"))
  after(() => {
    if (dir.startsWith(resolve("dist/test-"))) rmSync(dir, { recursive: true })
  })
  cpSync(root, dir, { recursive: true })
  return dir
}
function hash(dir) {
  const h = createHash("sha256")
  for (const path of readdirSync(dir, { recursive: true, withFileTypes: true })) {
    if (path.isFile()) h.update(path.name).update(readFileSync(join(path.parentPath, path.name)))
  }
  return h.digest("hex")
}
async function probe(dir, ...commands) {
  const previous = hash(dir)
  const cache = mkdtempSync(resolve("dist/test-"))
  after(() => rmSync(cache, { recursive: true }))
  const proc = spawn("dotnet", ["dist/bridge/StoryboardIde.Bridge.dll", dir, cache], {
    windowsHide: true,
  })
  const lines = createInterface({ input: proc.stdout, crlfDelay: Infinity })
  const replies = []
  const done = once(proc, "close")
  proc.stdin.end(commands.map((v) => JSON.stringify(v) + "\n").join(""))
  for await (const line of lines) replies.push(JSON.parse(line))
  assert.equal((await done)[0], 0)
  assert.equal(replies.length, commands.length)
  assert.equal(hash(dir), previous)
  return replies
}
const open = { method: "open", id: "lunar" }
const frame = { method: "frame", time: 8 }
test("exact ID, audio, sample, draft swap, diagnostic, rollback and seek", async () => {
  const [bad, song, a, b, c, d, e, f, g, h] = await probe(
    root,
    { ...open, id: "LUNAR" },
    open,
    frame,
    { method: "compile", source: 'storyboard 0\nbackdrop mode="replace" color="#334455"\n' },
    frame,
    { method: "compile", source: "broken" },
    frame,
    { method: "compile", source: null },
    { ...frame, time: 22 },
    frame,
  )
  assert.ok(bad.error)
  assert.equal(song.result.status, "Valid")
  assert.equal(song.result.duration, 32)
  assert.equal(a.result.items.length, 3)
  assert.equal(a.result.bar, 4)
  assert.equal(b.result.background, "#334455FF")
  assert.deepEqual(c.result.items, [])
  assert.match(d.error, /UVSB/)
  assert.deepEqual(e.result, c.result)
  assert.equal(f.result.end, 32)
  assert.notDeepEqual(g.result.items, a.result.items)
  assert.deepEqual(h.result, a.result)
})
test("unbound still validates the chart and preserves music", async () => {
  const dir = fixture(),
    empty = { method: "open", id: "empty" }
  const [a, b] = await probe(dir, empty, frame)
  assert.equal(a.result.status, "NotBound")
  assert.equal(a.result.notes.length, 60)
  assert.equal(b.result.bpm, 120)
  writeFileSync(join(dir, "empty.json"), "{}")
  const [broken] = await probe(dir, empty)
  assert.ok(broken.error)
})
test("malformed index leaves a valid chart browsable", async () => {
  const dir = fixture()
  writeFileSync(join(dir, "storyboard", "index.json"), "{")
  const [a, b] = await probe(dir, open, frame)
  assert.equal(a.result.status, "Invalid")
  assert.ok(a.result.diagnostics.length)
  assert.equal(b.result.bar, 4)
  assert.deepEqual(b.result.items, [])
})
test("invalid asset does not expose a partial preview", async () => {
  const dir = fixture()
  writeFileSync(join(dir, "storyboard", "stars.png"), "bad")
  const [a] = await probe(dir, open)
  assert.equal(a.result.status, "Invalid")
  assert.equal(a.result.available, false)
  assert.deepEqual(a.result.images, {})
})

test("pin keeps a compiled sampler, asset paths and tail across failed edits", async () => {
  const short =
    'storyboard 0\nbackdrop mode="replace" color="#334455"\nshape "s" kind="rect" width=30 height=10 clock="media-ms" { active from=0 until=1000 }\n'
  const long = short.replace("until=1000", "until=39000")
  const [song, a, pinned, b, blank, fail, ref, c, extend, another, tail, old, unpin, gone] = await probe(
    root,
    open,
    frame,
    { method: "pin", compare: true },
    { method: "compile", source: short },
    frame,
    { method: "compile", source: "broken" },
    { ...frame, compare: true },
    { method: "compile", source: long },
    { method: "pin", compare: true },
    { method: "compile", source: null },
    { ...frame, time: 36, compare: true },
    { ...frame, time: 36 },
    { method: "pin", compare: false },
    { ...frame, compare: true },
  )
  assert.equal(b.result.end, 32)
  assert.deepEqual(blank.result.items, [])
  assert.equal(blank.result.background, "#10151e")
  assert.match(fail.error, /UVSB/)
  assert.deepEqual(ref.result, { ...a.result, compare: true })
  assert.equal(another.result.end, 39)
  assert.equal(tail.result.items.length, 1)
  assert.deepEqual(old.result.items, [])
  assert.equal(unpin.result.end, 32)
  assert.ok(gone.error)
})
test("grid uses the resolved offset and exact quarter bars across BPM changes", async () => {
  const dir = fixture(),
    path = join(dir, "lunar.json")
  const chart = JSON.parse(readFileSync(path, "utf8"))
  chart.audioOffsetSec = 0.125
  chart.timing.bpms.push({ time: { bar: 2, numerator: 0, denominator: 1 }, bpm: 160 })
  writeFileSync(path, JSON.stringify(chart))
  const [song, tick] = await probe(dir, open, { ...frame, time: 4.5 })
  assert.deepEqual(song.result.beats[9], { time: 4.5, bar: "2+1/4", beat: 9 })
  assert.equal(tick.result.bar, 2.25)
  assert.equal(tick.result.bpm, 160)
})
test("structure disambiguates placements, reports repeat windows and indexes hidden objects", async () => {
  const source = `storyboard 0
fragment "cue" clock="bar" duration="1" {
    shape "pulse" kind="rect" width=14 height=8 { active from="0" until="1" }
}
clip "left" use="cue" at="0" { repeat count=2 period="1" }
clip "right" use="cue" at="1"
shape "future" kind="ellipse" width=12 height=10 clock="media-ms" { active from=6900 until=7100 }
`
  const [, result, a, b, c] = await probe(
    root,
    open,
    { method: "compile", source },
    ...[1, 2.25, 7].map((time) => ({ method: "frame", time })),
  )
  assert.ok(result.result, result.error)
  const { scene, sceneId } = result.result
  assert.equal(scene.length, 5)
  assert.equal(a.result.sceneId, sceneId)
  const first = scene[a.result.items[0].node]
  assert.equal(first.id, "pulse")
  assert.equal(first.repeats, 2)
  assert.equal(first.until, 4)
  assert.deepEqual(b.result.items.map((i) => scene[scene[i.node].parent].id).sort(), ["left", "right"])
  assert.equal(b.result.items.find((i) => i.node === a.result.items[0].node).repeat, 1)
  assert.equal(scene[c.result.items[0].node].id, "future")
})
test("live preview diagnostics follow locale without changing the sampled scene", async () => {
  const check = { method: "uvsb", source: 'storyboard 0\nasset "a" file="missing.png"' }
  const [, before, cn, en, after] = await probe(root, open, frame, check, { ...check, locale: "en" }, frame)
  assert.match(cn.result[0].message, /未加载图片/)
  assert.match(en.result[0].message, /Image unavailable/)
  assert.deepEqual(before, after)
})
test("stage resources, exact clip boundaries and keyframes follow the published version", async () => {
  const show = resolve("dist/showcase")
  const source = readFileSync(join(show, "storyboard/scene.uvsb"), "utf8")
  const [song, first, cut, end, , draft, b, a, failed, retained] = await probe(
    show,
    open,
    { ...frame, time: 0 },
    { ...frame, time: 10 },
    { ...frame, time: 30 },
    { method: "pin", compare: true },
    {
      method: "compile",
      source: source
        .replace("at=0 until=10000", "at=0 until=9000 source-in=500")
        .replace('at="2" value=1', 'at="2+1/2" value=1'),
    },
    { ...frame, time: 0 },
    { ...frame, time: 0, compare: true },
    { method: "compile", source: source.replace("ice.gdshader", "absent.gdshader") },
    { ...frame, time: 0 },
  )
  assert.deepEqual(song.result.keyframes, [0, 2, 4, 6, 8, 16, 32])
  assert.equal(first.result.videoFrame, 0)
  assert.equal(cut.result.videoFrame, 0)
  assert.equal(end.result.videoFrame, -1)
  assert.ok(draft.result?.keyframes.includes(5), draft.error)
  assert.equal(b.result.videoFrame, 12)
  assert.equal(a.result.videoFrame, 0)
  assert.ok(failed.error)
  assert.deepEqual(retained, b)
})

test("native preview takes only the published or pinned chart snapshot and omits unused textures", async () => {
  const native = (sceneId) => ({ method: "native", sceneId })
  const source = 'storyboard 0\nasset "sky" file="lake.png"\n'
  const [loaded, , draft, a, b, failed, kept, , expired] = await probe(
    root,
    open,
    { method: "pin", compare: true },
    { method: "compile", source },
    native(1),
    native(2),
    { method: "compile", source: "bad" },
    native(2),
    { method: "pin", compare: false },
    native(1),
  )
  assert.equal(a.result.source, loaded.result.source)
  assert.equal(b.result.sceneId, draft.result.sceneId)
  assert.equal(b.result.source, source)
  assert.equal(b.result.chart.id, "lunar")
  assert.equal(Buffer.from(b.result.chart.data, "base64").toString(), loaded.result.chartSource)
  assert.deepEqual(Object.keys(b.result.images), ["lake.png"])
  assert.deepEqual(b.result.paths, { sky: "lake.png" })
  assert.ok(failed.error)
  assert.deepEqual(kept, b)
  assert.ok(expired.error)
})
