import { msg, setLocale } from "./i18n"
import { app, BrowserWindow, dialog, ipcMain, Menu, session } from "electron"
import { join } from "node:path"
import { writeFile } from "node:fs/promises"
import { mkdirSync } from "node:fs"
import { Bridge } from "./bridge"
import { AuthorHost } from "./authorHost"
import type { Song } from "./contract"
import { NativeStage } from "./nativeStage"
import { randomUUID } from "node:crypto"
import { smoke } from "./smoke"

import { recordDemo } from "./recordDemo"
import { nativeSmoke } from "./nativeSmoke"
const recording = process.argv.includes("--record-demo")
const showcase = recording || process.argv.includes("--stage-demo")
const nativeTesting = recording || process.argv.includes("--native-smoke-test")
const testing = nativeTesting || process.argv.includes("--smoke-test")
if (testing) {
  if (recording) app.commandLine.appendSwitch("force-device-scale-factor", "1")
  if (!nativeTesting) app.disableHardwareAcceleration()
  const profile = join(__dirname, nativeTesting ? "../.test/native" : "../.test")
  mkdirSync(profile, { recursive: true })
  app.setPath("userData", profile)
  app.commandLine.appendSwitch("mute-audio")
}
let current: Bridge | undefined
let pending: Bridge | undefined
let directory: string | undefined
let openedDirectory: string | undefined

app.whenReady().then(async () => {
  Menu.setApplicationMenu(null)
  ipcMain.on("locale", (_, value) => setLocale(value))
  const win = new BrowserWindow({
    title: "Storyboard IDE",
    width: 1480,
    height: 930,
    minWidth: 1040,
    minHeight: 680,
    show: false,
    backgroundColor: "#101215",
    titleBarStyle: "hidden",
    titleBarOverlay: { color: "#141619", symbolColor: "#afb6bf", height: 44 },
    webPreferences: {
      preload: join(__dirname, "preload.cjs"),
      sandbox: true,
      contextIsolation: true,
      nodeIntegration: false,
      backgroundThrottling: !testing,
      offscreen: testing && !nativeTesting,
    },
  })
  win.webContents.setWindowOpenHandler(() => ({ action: "deny" }))
  win.webContents.on("will-navigate", (e) => e.preventDefault())
  session.defaultSession.setPermissionRequestHandler((_, __, reply) => reply(false))
  let stage: NativeStage | undefined
  ipcMain.handle("capture", async (event, id, frame) => {
    if (!stage || event.sender !== win.webContents || id !== stage.session) throw Error(msg("expiredPreview"))
    const png = await stage.capture(frame)
    const path = testing
      ? join(__dirname, recording ? "stage-export.png" : "native-test.png")
      : (
          await dialog.showSaveDialog(win, {
            defaultPath: "Storyboard-" + Math.round(frame.state.time * 1000) + ".png",
            filters: [{ name: "PNG", extensions: ["png"] }],
          })
        ).filePath
    if (!path) return null
    await writeFile(path, png)
    return path
  })
  ipcMain.on("stage", (event, session, frame) => {
    if (stage && event.sender === win.webContents && session === stage.session) stage.update(frame)
  })
  win.webContents.on("did-start-loading", () => stage?.close())
  let closing = false
  win.on("close", (event) => {
    if (!stage) return
    event.preventDefault()
    if (closing) return
    closing = true
    void stage.close().finally(() => {
      stage = undefined
      if (!win.isDestroyed()) win.close()
    })
  })
  const author = new AuthorHost(win, testing)
  let prepared: Song | undefined
  app.on("will-quit", () => author.close())
  ipcMain.handle("choose", async (_, demo) => {
    const root = demo
      ? join(__dirname, showcase ? "showcase" : "demo")
      : (await dialog.showOpenDialog(win, { title: msg("openPackTitle"), properties: ["openDirectory"] }))
          .filePaths[0]
    if (!root) return null
    pending?.stop()
    prepared = undefined
    pending = new Bridge(root)
    directory = root
    return pending.request("list")
  })
  ipcMain.handle("prepare", async (_, id) => {
    if (!directory || typeof id !== "string") throw Error(msg("selectPackFirst"))
    pending ??= new Bridge(directory)
    const bridge = pending
    prepared = undefined
    const song = (await bridge.request("open", { id })) as Song
    if (pending !== bridge) throw Error(msg("expiredPreview"))
    if ((!testing || nativeTesting) && process.platform === "win32") song.stageSession = randomUUID()
    song.recording = recording
    prepared = song
    return song
  })
  ipcMain.handle("commit", async () => {
    if (!pending || !prepared || !directory) throw Error(msg("expiredPreview"))
    await stage?.close()
    if (!pending || !prepared || !directory || closing) throw Error(msg("expiredPreview"))
    stage = prepared.stageSession
      ? new NativeStage(
          win,
          pending,
          prepared.stageSession,
          recording && directory === join(__dirname, "showcase"),
        )
      : undefined
    author.attach(pending, directory, prepared)
    prepared = undefined
    current?.stop()
    openedDirectory = directory
    current = pending
    pending = undefined
  })
  ipcMain.handle("cancel", () => {
    pending?.stop()
    pending = undefined
    prepared = undefined
    directory = openedDirectory
  })
  ipcMain.handle("frame", (_, time, compare) => current!.request("frame", { time, compare }))
  ipcMain.handle("pin", (_, compare) => current!.request("pin", { compare }))
  ipcMain.handle("compile", async (_, source) => {
    try {
      return { view: await current!.request("compile", { source }) }
    } catch (e) {
      return { error: (e as Error).message }
    }
  })
  if (!testing) win.once("ready-to-show", () => win.show())
  if (testing) await session.defaultSession.clearStorageData({ storages: ["localstorage"] })
  await win.loadFile(join(__dirname, "index.html"))
  if (testing) {
    try {
      if (nativeTesting) {
        win.setPosition(-3800, -2200)
        win.showInactive()
        if (recording) await recordDemo(win, () => stage?.lastReply)
        else await nativeSmoke(win, () => stage?.lastReply)
      } else await smoke(win)
      await stage?.close()
      if (stage?.errors.length) throw Error(stage.errors.join("\n"))
      closeBridges()
      app.exit(0)
    } catch (e) {
      await stage?.close()
      console.error(e)
      closeBridges()
      app.exit(1)
    }
  }
})
app.on("window-all-closed", () => app.quit())
function closeBridges() {
  pending?.stop()
  current?.stop()
}
app.on("will-quit", closeBridges)
