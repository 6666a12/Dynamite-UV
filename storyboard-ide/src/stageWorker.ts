import { spawn } from "node:child_process"
import { createInterface } from "node:readline"
import { parentPort, workerData } from "node:worker_threads"

// A cross-process child HWND can synchronously block Electron's UI thread in SendMessage.
// Keep draining both pipes even then, or a Godot log flush can block its window procedure.
const port = parentPort!
const { engine, project, handle } = workerData
const stage = spawn(
  engine,
  [
    "--path",
    project,
    "--audio-driver",
    "Dummy",
    "--resolution",
    "32x18",
    "--wid",
    handle,
    "--",
    "--embed",
    handle,
  ],
  { windowsHide: true },
)
const fail = (error: Error) => port.postMessage({ error: error.message })
stage.on("error", fail)
stage.stdin.on("error", fail)
stage.stderr.on("data", (data) => port.postMessage({ log: String(data) }))
const lines = createInterface({ input: stage.stdout, crlfDelay: Infinity })
lines.on("line", (line) => {
  if (line.startsWith("STUDIO_STAGE ")) port.postMessage({ reply: line.slice(13) })
})
let timer: NodeJS.Timeout | undefined
function stop() {
  if (timer) return
  timer = setTimeout(() => stage.kill(), 3000)
  stage.stdin.end()
}
port.on("message", (command) => {
  if (command === null) stop()
  else if (!timer) stage.stdin.write(JSON.stringify(command) + "\n")
})
port.once("close", stop)
stage.once("close", (code) => {
  clearTimeout(timer)
  port.off("close", stop)
  port.postMessage({ error: "Godot exited (" + code + ")" })
  port.close()
})
