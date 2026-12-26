import { spawn, spawnSync } from "node:child_process"
import { resolve } from "node:path"
import { createInterface } from "node:readline"
import { readFileSync } from "node:fs"
import assert from "node:assert/strict"
import { PNG } from "pngjs"

const engine =
  process.env.STORYBOARD_GODOT ||
  resolve("../../godot/Godot_v4.7.1-stable_mono_win64/Godot_v4.7.1-stable_mono_win64.exe")
const snapshot = (id, pack = "demo") => {
  const { stdout } = spawnSync(
    "dotnet",
    ["dist/bridge/StoryboardIde.Bridge.dll", resolve("dist/" + pack), resolve("dist")],
    {
      input:
        JSON.stringify({ method: "open", id }) +
        "\n" +
        JSON.stringify({ method: "native", sceneId: 1 }) +
        "\n",
      encoding: "utf8",
      maxBuffer: 64 * 1024 * 1024,
    },
  )
  const reply = JSON.parse(stdout.trim().split("\n")[1])
  assert.ok(reply.result, reply.error)
  return reply.result
}
const processStage = spawn(
  engine,
  [
    "--path",
    resolve("stage"),
    "--audio-driver",
    "Dummy",
    "--position",
    "-3000,-3000",
    "--",
    "--check",
    resolve("dist"),
  ],
  { windowsHide: true },
)
const timer = setTimeout(() => processStage.kill(), 35000)
const closed = new Promise((resolve) => processStage.once("close", resolve))
let errors = ""
processStage.stderr.on("data", (v) => {
  errors += v
  console.error(String(v))
})
const lines = createInterface({ input: processStage.stdout })[Symbol.asyncIterator]()
async function receive() {
  for (;;) {
    const { value, done } = await lines.next()
    assert.ok(!done, "Stage closed unexpectedly")
    console.log(value)
    if (value.startsWith("STUDIO_STAGE ")) {
      const result = JSON.parse(value.slice(13))
      assert.ok(!result.error, result.error)
      return result
    }
  }
}
function draw(mode, time, capture, load, options = {}) {
  const state = {
    sceneId: 1,
    mode,
    time,
    playing: false,
    epoch: 0,
    dim: 50,
    speed: 10,
    mirror: false,
    hud: true,
    ...options,
  }
  processStage.stdin.write(JSON.stringify({ state, load, capture }) + "\n")
  return receive()
}
try {
  assert.ok((await receive()).ready)
  const demo = snapshot("lunar")
  const first = await draw("game", 0.72, "stage-game", demo)
  assert.ok(first.notes > 0 && first.combo === 1)
  assert.equal((await draw("show", 0.72, "stage-show")).notes, 0)
  assert.equal((await draw("chart", 0.72, "stage-chart")).notes, first.notes)
  await draw("game", 0.92, undefined, undefined, { playing: true })
  assert.equal((await draw("game", 1.04, "stage-hit", undefined, { playing: true })).combo, 2)
  assert.equal((await draw("game", 1.05, "stage-pause")).combo, 2)
  await draw("game", 1.05, "stage-seek", undefined, { epoch: 1 })
  assert.equal((await draw("game", 0.72, "stage-return", undefined, { epoch: 1 })).combo, 1)
  assert.ok(
    (await draw("game", 0.72, "stage-unbound", snapshot("empty"), { speed: 8, mirror: true, hud: false }))
      .notes > 0,
  )
  // A chart containing a Hold and Mixer must reconstruct active paths from a seek.
  const chart = JSON.parse(Buffer.from(demo.chart.data, "base64").toString())
  const point = (bar) => ({ bar, numerator: 0, denominator: 1 })
  function path(type, center) {
    return {
      type,
      id: type,
      time: point(0),
      center,
      width: 1,
      curveToNext: "linear",
      nodes: [
        {
          id: type + "-tail",
          time: point(1),
          center: center + 1,
          width: 1,
          ...(type === "hold" ? { judge: true } : {}),
        },
      ],
    }
  }
  chart.notesCenter = [path("hold", 2)]
  chart.notesLeft = [path("mixer", 1.5)]
  chart.notesRight = [chart.notesRight[0]]
  const paths = {
    ...demo,
    chart: { ...demo.chart, data: Buffer.from(JSON.stringify(chart)).toString("base64") },
  }
  await draw("game", 1.12, "stage-paths", paths)
  await draw("game", 2.2, "stage-paths-finished")
  await draw("game", 1.12, "stage-paths-seek")
  await draw("game", 1.12, "stage-dim", undefined, { dim: 100 })
  const image = (name) => PNG.sync.read(readFileSync("dist/stage-" + name + ".png")).data
  const pathFrame = image("paths")
  assert.ok(!pathFrame.equals(image("paths-finished")))
  assert.ok(!pathFrame.equals(image("dim")))
  // Verify the actual path geometry with an identical paused time after crossing both tails.
  const restored = image("paths-seek")
  let pathDelta = 0
  for (let i = 0; i < restored.length; i++) if (Math.abs(restored[i] - pathFrame[i]) > 10) pathDelta++
  console.log("Changed path channels", pathDelta)
  assert.ok(pathDelta < restored.length * 0.005)
  const game = image("game")
  // Freezing playback preserves the hit, explicitly seeking to that instant clears it.
  assert.ok(!image("pause").equals(image("seek")))
  for (const name of ["chart", "show", "unbound"]) assert.ok(!game.equals(image(name)))
  const back = image("return")
  let different = 0
  for (let i = 0; i < game.length; i++) if (Math.abs(game[i] - back[i]) > 10) different++
  console.log("Changed channels after rewind", different)
  assert.ok(different < game.length * 0.005)
  const prism = snapshot("lunar", "showcase")
  assert.ok(prism.stageData["ice.gdshader"] && prism.stageData["halo.gdshader"])
  const sky = { video: "sky", videoFrame: 42 }
  const loaded = await draw("show", 1.75, "stage-prism", prism, sky)
  if (process.env.DUV_STORYBOARD_FFMPEG) {
    assert.equal(loaded.videoError, null)
    assert.equal(loaded.videoFrame, 42)
    assert.equal(
      (await draw("show", 2, "stage-forward", undefined, { ...sky, videoFrame: 48 })).videoFrame,
      48,
    )
    assert.equal((await draw("show", 1.75, "stage-back", undefined, sky)).videoFrame, 42)
    assert.ok(image("prism").equals(image("back")))
  } else assert.match(loaded.videoError, /DUV_STORYBOARD_FFMPEG/)
  await draw("show", 1.75, "stage-without-box", undefined, { ...sky, excluded: [1] })
  await draw("show", 1.75, "stage-without-ring", undefined, { ...sky, excluded: [0] })
  await draw("show", 1.75, "stage-without-sky", undefined, { ...sky, background: false })
  for (const layer of ["box", "ring", ...(loaded.videoFrame >= 0 ? ["sky"] : [])])
    assert.ok(!image("prism").equals(image("without-" + layer)), layer + " did not render")
  assert.equal((await draw("chart", 1.75, "stage-mute", undefined, { ...sky, notes: false })).notes, 0)
} finally {
  processStage.stdin.end()
  const code = await closed
  clearTimeout(timer)
  console.log("Stage exit", code)
  assert.equal(code, 0)
}
assert.doesNotMatch(errors, /ERROR:/)
console.log("STANDALONE STAGE PASS")
