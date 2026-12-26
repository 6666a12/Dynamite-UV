import { test } from "node:test"
import assert from "node:assert/strict"
import { spawnSync } from "node:child_process"
import { mkdtempSync, readFileSync, writeFileSync, rmSync } from "node:fs"
import { resolve, join } from "node:path"
import { build } from "esbuild"

async function load(path) {
  const result = await build({
    entryPoints: [path],
    bundle: true,
    platform: "node",
    format: "esm",
    write: false,
  })
  return import(
    "data:text/javascript;base64," + Buffer.from(result.outputFiles[0].contents).toString("base64")
  )
}
const { template } = await load("src/template.ts")
const { AuthorProject } = await load("src/projects.ts")
const author = "dist/author/StoryboardIde.Author.dll"
const demo = resolve("dist/demo")
const bridge = ["dist/bridge/StoryboardIde.Bridge.dll", demo]
const open = { method: "open", id: "lunar" }
const frame = { method: "frame", time: 0.25 }
function temp(t) {
  const prefix = resolve("dist/author-")
  const work = mkdtempSync(prefix)
  t.after(() => {
    if (work.startsWith(prefix)) rmSync(work, { recursive: true, force: true })
  })
  return work
}
function dotnet(args, ...queries) {
  const proc = spawnSync("dotnet", args, {
    input: queries.map((q) => JSON.stringify(q) + "\n").join(""),
    encoding: "utf8",
    windowsHide: true,
    maxBuffer: 32 * 1024 * 1024,
    timeout: 30000,
  })
  assert.equal(proc.status, 0, proc.stderr || String(proc.error))
  return proc.stdout.trim()
}
function request(args, ...queries) {
  return dotnet(args, ...queries)
    .split(/\r?\n/)
    .map((line) => {
      const reply = JSON.parse(line)
      assert.ok(!reply.error, reply.error)
      return reply.result
    })
}
test("author project keeps sources outside the pack, reopens exact target and detects conflicting saves", async (t) => {
  const root = temp(t)
  const target = { root: demo, id: "test", chartId: "lunar" }
  const project = await AuthorProject.create(target, join(root, "test.storyboard"), template)
  const file = join(project.root, "project.json")
  const source = join(project.root, "src/Generator.cs")
  await assert.rejects(AuthorProject.create(target, project.root, ""), /EEXIST/)
  await assert.rejects(AuthorProject.create(target, join(demo, "inside"), ""), /谱包内/)
  await assert.rejects(AuthorProject.open({ ...target, chartId: "LUNAR" }, file), /差分/)
  const other = await AuthorProject.open(target, file)
  await project.save("changed")
  await assert.rejects(other.save("overwrite"), /已改变/)
  assert.equal((await AuthorProject.open(target, file)).info().source, "changed")
  writeFileSync(source, "external")
  await assert.rejects(project.save("overwrite"), /已改变/)
  assert.equal(readFileSync(source, "utf8"), "external")
})
test("live Roslyn diagnostics, symbols, definitions, SDK completions and UVSB locations", () => {
  const position = template.indexOf("BeatGrid")
  const [check, broken, members, symbol] = request(
    [author],
    { method: "check", source: template },
    { method: "check", source: template.replace("BeatGrid", "MissingMember") },
    { method: "complete", source: template, position },
    { method: "symbol", source: template, position: position - 3 },
  )
  const [, script, , assets, still] = request(
    bridge,
    open,
    { method: "uvsb", source: "broken" },
    frame,
    { method: "uvsb", source: 'storyboard 0\nasset "x" file="missing.png"\nasset "y" file="also.png"\n' },
    frame,
  )
  assert.deepEqual(
    assets.map((p) => p.line),
    [2, 3],
  )
  assert.ok(still.items.length)
  assert.deepEqual(check.problems, [])
  assert.ok(check.outline.some((s) => s.name.includes("Build")))
  assert.ok(broken.problems.some((p) => p.code === "CS1061" && p.line === 15))
  assert.ok(members.some((s) => s.label === "BeatGrid"))
  assert.equal(symbol.offset, template.indexOf("chart ="))
  assert.equal(script[0].line, 1)
})
function generate(work, source) {
  const stdout = dotnet([author, "--build", work], { source, chart: "lunar", seed: 2026, method: "build" })
  const report = JSON.parse(readFileSync(join(work, "report.json"), "utf8"))
  return { ...report, stdout }
}
test("snapshot, isolated SDK build, deferred publication and pinned A", (t) => {
  const work = temp(t)
  request(bridge, open, { method: "snapshot", work })
  const report = generate(work, template)
  assert.ok(report.ok, JSON.stringify(report))
  assert.match(report.stdout, /lunar · 64 pulses/)
  const [, original, , candidate, before, view, after, ref] = request(
    bridge,
    open,
    frame,
    { method: "pin", compare: true },
    { method: "prepareGenerated", work },
    frame,
    { method: "publishGenerated" },
    frame,
    { ...frame, compare: true },
  )
  assert.match(candidate.source, /pulse-0/)
  assert.equal(view.scene.length, 64)
  assert.equal(view.scene[after.items[0].node].id, "pulse-0")
  assert.ok(view.scene.every((n) => report.lines[n.line] === 18))
  assert.equal(view.scene.find((n) => n.id === "pulse-63").from, 31.5)
  assert.deepEqual(before, original)
  assert.equal(view.background, "#091323FF")
  assert.notDeepEqual(after, original)
  assert.deepEqual(ref, { ...original, compare: true })
})
test("compiler errors and SDK failures report without publishing", (t) => {
  const work = temp(t)
  request(bridge, open, { method: "snapshot", work })
  const bad = generate(work, template.replace("BeatGrid", "MissingMember"))
  assert.equal(bad.ok, false)
  assert.ok(bad.problems.some((d) => d.code === "CS1061"))
  const failed = generate(
    work,
    template.replace("var chart", 'throw new Exception("test failure"); var chart'),
  )
  assert.equal(failed.ok, false)
  assert.ok(
    failed.problems.some(
      (d) => d.message.includes("test failure") && d.line === 8 && d.file === "Generator.cs",
    ),
    JSON.stringify(failed),
  )
})
test("asset snapshot, generated PNG retention and release across A/B", async (t) => {
  const work = temp(t)
  const [, snapshot] = request(bridge, open, { method: "snapshot", work })
  const source = template.replace(
    "int i = 0;",
    `int i = 0;
        var logo = ctx.Assets.Register("logo", "assets/logo.png");
        scene.Media.Sprite("logo-sprite", logo).Position(960, 300).Active(MediaMs.At(0), MediaMs.At(900));`,
  )
  const project = await AuthorProject.create(
    { root: demo, id: snapshot.pack, chartId: snapshot.chart },
    join(work, "sample.storyboard"),
    source,
  )
  const original = readFileSync(join(demo, "storyboard/orbit.png"))
  const path = join(project.root, "assets/logo.png")
  writeFileSync(path, original)
  await project.snapshotAssets(join(work, "author"))
  writeFileSync(path, "changed externally")
  const report = generate(work, source)
  assert.ok(report.ok, JSON.stringify(report))
  const [, candidate, view, draw, , saved, ref, unpin] = request(
    bridge,
    open,
    { method: "prepareGenerated", work },
    { method: "publishGenerated" },
    frame,
    { method: "pin", compare: true },
    { method: "compile", source: null },
    { ...frame, compare: true },
    { method: "pin", compare: false },
  )
  const image = draw.items.find((i) => i.image)?.image
  assert.match(image, /^generated:/)
  assert.equal(candidate.images[image], original.toString("base64"))
  assert.ok(view.retained.includes(image) && saved.retained.includes(image))
  assert.deepEqual(ref, { ...draw, compare: true })
  assert.ok(!unpin.retained.includes(image))
})
test("C# symbol tree includes fields and local functions, diagnostics switch languages", () => {
  const source = template
    .replace("public static void Build", "private static int flag; public static void Build")
    .replace("int i = 0;", "void Blink() {} int i = 0;")
  const [check, cn, en] = request(
    [author],
    { method: "check", source },
    { method: "check", source: "" },
    { method: "check", source: "", locale: "en" },
  )
  assert.ok(check.outline.some((item) => item.kind === "Field" && item.name.includes("flag")))
  assert.ok(check.outline.some((item) => item.depth === 2 && item.name.includes("Blink")))
  assert.match(cn.problems[0].message, /需要静态入口/)
  assert.match(en.problems[0].message, /Expected static entry point/)
})
test("locale dictionaries have equivalent nonempty keys and unsupported languages fall back", async () => {
  const api = await load("src/i18n.ts")
  const catalog = (name) => JSON.parse(readFileSync("src/locales/" + name + ".json", "utf8"))
  const cn = catalog("zh-CN")
  const params = (text) => text.match(/\{\w+\}/g)?.sort() ?? []
  for (const { id } of api.languages) {
    const translated = catalog(id)
    assert.deepEqual(Object.keys(cn).sort(), Object.keys(translated).sort(), id)
    for (const key of Object.keys(cn)) {
      assert.ok(translated[key].trim(), key)
      assert.deepEqual(params(cn[key]), params(translated[key]), key)
    }
  }
  assert.equal(api.msg("marker", { number: 3 }), "标记 3")
  api.setLocale("en")
  assert.equal(api.msg("pick"), "Pick")
  api.setLocale("invalid")
  assert.equal(api.msg("pick"), "拾取")
})
test("Roslyn references distinguish symbols with the same name", () => {
  const source = "class C { void A(int n) { int a=n; } void B(int n) { int b=n; } }"
  const [uses] = request([author], { method: "references", source, position: source.indexOf("n)") })
  assert.deepEqual(
    uses.map((u) => u.column),
    [source.indexOf("=n;") + 2],
  )
})
test("scene tree respects parent and order, natural IDs, and stable renderer indices", async () => {
  const { sceneTree } = await load("src/ui/treeOrder.ts")
  const nodes = [
    { id: "x-10", parent: -1, order: 0 },
    { id: "b-10", parent: 0, order: 1 },
    { id: "b-2", parent: 0, order: 1 },
    { id: "x-2", parent: -1, order: 0 },
    { id: "z", parent: -1, order: -1 },
  ]
  const tree = sceneTree(Object.freeze(nodes))
  assert.deepEqual(tree.rows, [4, 3, 0, 2, 1])
  assert.deepEqual(tree.children.get(0), [2, 1])
  assert.equal(nodes[2].id, "b-2")
})
test("layout keeps both sides usable without rewriting saved dimensions", async () => {
  const { preferences, dimensions } = await load("src/ui/paneSizes.ts")
  assert.deepEqual(
    preferences({ files: -2, editor: 2, notes: null, tree: "invalid", panel: "references", sidebar: "yes" }),
    {},
  )
  const p = Object.freeze({
    files: 320,
    editor: 0.45,
    notes: 400,
    timeline: 380,
    properties: 250,
    problems: 260,
  })
  for (const width of [1040, 1200, 1440, 1920])
    for (const height of [680, 780, 1080]) {
      const sizes = dimensions(width, height, true, true, p)
      const { notes, files, editor, center, timeline, properties, problems } = sizes
      assert.ok(
        notes.value >= 222 && files.value >= 166 && editor.value >= 324 && center - editor.value >= 306,
      )
      assert.equal(notes.value + files.value + center, width)
      assert.ok(height - 71 - timeline.value - properties.value >= 265)
      assert.ok(height - 71 - timeline.value - problems.value >= 240)
      for (const item of [notes, files, editor, timeline, properties, problems]) {
        assert.ok(item.value >= item.min && item.value <= item.max)
      }
    }
  assert.equal(dimensions(1920, 1080, true, true, p).files.value, 320)
})
test("effect templates compile on both clocks including a fractional midpoint", async () => {
  const { buildEffect, effects } = await load("src/ui/effects.ts")
  const snapped = { from: { time: 0.5, bar: "0+1/4" }, until: { time: 1, bar: "0+1/2" } }
  const media = { from: { time: 0.002 }, until: { time: 0.005 } }
  const scripts = []
  for (const span of [snapped, media, null]) {
    let source = "storyboard 0\n"
    for (const kind of effects) {
      const fx = buildEffect(kind, source, span, "orbit.png")
      assert.equal(fx.error, "")
      assert.ok(!fx.code.includes("#{"))
      if (span === snapped && kind === "effectFade") assert.ok(fx.code.includes('"0+3/8"'))
      if (span === media) assert.match(fx.code, /active from=2 until=5/)
      source += fx.code + "\n"
    }
    scripts.push({ method: "compile", source })
  }
  const [, ...results] = request(bridge, open, ...scripts)
  for (const r of results) {
    assert.ok(!r.error, r.error)
    assert.ok(r.scene.length >= 6)
  }
  assert.ok(buildEffect("effectFade", "", null).error)
})
test("project handoff keeps signed ranges, merges different notes and refuses conflicting edits", async (t) => {
  const dir = temp(t),
    target = { root: demo, id: "pack", chartId: "lunar", recordingId: "music" }
  const a = {
    id: "a",
    text: "timing",
    time: 1,
    span: { from: { time: 1, bar: "0+1/2" }, until: { time: 2, bar: "1" } },
    author: "Alice",
    updatedAt: 4,
  }
  const b = { ...a, id: "b", text: "lights", author: "Bob" }
  const writer = await AuthorProject.create(target, join(dir, "song.storyboard"), template, [a])
  const manifest = join(writer.root, "project.json")
  const read = () => AuthorProject.open(target, manifest)
  const other = await read()
  assert.deepEqual(other.info().notes, [a])
  const edited = { ...a, text: "timing 2", editedBy: "Mei" }
  await writer.save(template, [edited])
  assert.deepEqual((await other.save(template, [a, b])).notes, [edited, b])
  await writer.save(template, [])
  await assert.rejects(other.save("bad", [{ ...edited, text: "new" }, b]), /同一条笔记/)
  const info = (await read()).info()
  assert.deepEqual(info.notes, [b])
  assert.equal(info.source, template)
  await assert.rejects(writer.save("bad", [{ ...a, time: -1 }]))
  await assert.rejects(AuthorProject.open({ ...target, recordingId: "different" }, manifest))
  writeFileSync(join(writer.root, "notes.json"), "bad")
  await assert.rejects(read())
})

test("UVSB suggestions follow the current block and distinguish paths, ids and units", async () => {
  const { suggest } = await load("src/ui/uvsbCompletion.ts")
  function labels(text) {
    const line = text.slice(text.lastIndexOf("\n") + 1)
    const state = {
      doc: {
        lineAt: () => ({ text: line, number: text.split("\n").length, from: text.length - line.length }),
        toString: () => text,
      },
      sliceDoc: (a, b) => text.slice(a, b),
    }
    return (
      suggest(
        { state, pos: text.length, explicit: true },
        { span: null, images: ["art/sky.png"] },
      )?.options.map((o) => o.label) ?? []
    )
  }
  const assets = 'asset "sky" file="art/sky.png"\nregion "crop" asset="sky"\n'
  assert.deepEqual(labels('asset "sky" file="'), ["art/sky.png"])
  assert.deepEqual(labels(assets + 'sprite "s" asset='), ["sky", "crop"])
  assert.deepEqual(labels(assets + 'region "cut" asset='), ["sky"])
  assert.deepEqual(labels('group "g" {\n clip-rect {\n  track "'), ["x", "y", "width", "height"])
  assert.ok(!labels('group "g" {\n  track "').includes("opacity"))
  assert.ok(!labels('group "g" {\n  sprite "s" ').includes("clock"))
  assert.ok(labels('sprite "s" {\n base "').includes("sampling"))
  assert.deepEqual(labels("path {\n key "), ["at", "x", "y", "ease"])
  assert.deepEqual(labels('// track "'), [])
  assert.ok(labels("storyboard 0\n").includes("fade"))
})

test("source comparisons keep CRLF, blank lines and end-of-file edits in bounds", async () => {
  const { changes, instances } = await load("src/ui/sourceReview.ts")
  assert.deepEqual(changes("a\r\nb", "a\nb"), [])
  const compact = (a, b) => changes(a, b).map((c) => [c.kind, c.first, c.last, c.old, c.next])
  assert.deepEqual(compact("one", "one\ntwo"), [["diffAdded", 2, 2, "", "two"]])
  assert.deepEqual(compact("one\ntwo", "one"), [["diffRemoved", 1, 1, "two", ""]])
  assert.deepEqual(compact("one\nx\nthree", "one\ny\nthree"), [["diffModified", 2, 2, "x", "y"]])
  for (const a of ["", "a", "\n", "a\nb", "\na\n", "a\n\n"])
    for (const b of ["", "\n", "a", "\na\n", "a\nb"]) {
      for (const item of changes(a, b))
        assert.ok(item.first > 0 && item.last >= item.first && item.last <= b.split("\n").length)
    }
  const nodes = [
    { line: 12, id: "n10" },
    { line: 20, id: "n2" },
    { line: 1, id: "other" },
  ]
  assert.deepEqual([...instances(nodes, { 12: 7, 20: 7 })], [[7, [1, 0]]])
})

test("projects without notes open unchanged and gain the file after their first signed note", async (t) => {
  const root = temp(t),
    target = { root: demo, id: "pack", chartId: "lunar", recordingId: "track" }
  const project = await AuthorProject.create(target, join(root, "old.storyboard"), template)
  const manifest = join(project.root, "project.json")
  rmSync(join(project.root, "notes.json"))
  const old = await AuthorProject.open(target, manifest)
  assert.deepEqual(old.info().notes, [])
  const note = { id: "1", text: "review", time: 3, author: "Lin", updatedAt: 1 }
  await old.save(template, [note])
  assert.deepEqual((await AuthorProject.open(target, manifest)).info().notes, [note])
  await assert.rejects(old.save(template, [note, note]))
})
