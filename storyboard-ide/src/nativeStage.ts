import { msg } from "./i18n"
import { dialog, type BrowserWindow } from "electron"
import { Worker } from "node:worker_threads"
import { existsSync } from "node:fs"
import { resolve } from "node:path"
import type { Bridge } from "./bridge"
import type { StageFrame, StageStatus } from "./contract"

const project = resolve(__dirname, "../stage")
const engine =
  process.env.STORYBOARD_GODOT ||
  resolve(__dirname, "../../../godot/Godot_v4.7.1-stable_mono_win64/Godot_v4.7.1-stable_mono_win64.exe")

type Reply = {
  ready?: boolean
  hidden?: boolean
  error?: string
  sceneId?: number
  mode?: string
  time?: number
  notes?: number
  attached?: boolean
  visible?: boolean
  size?: string
  resize?: number
  parked?: boolean
  jpeg?: string
  masks?: Record<number, string>
  png?: string
  videoError?: string
  videoFrame?: number
  metrics?: import("./contract").Metrics
}

// One acknowledged command in flight. During import, scrubbing or slow rendering only
// the latest requested media position is retained. A new chart gets a new process.
export class NativeStage {
  private trusted = false
  private shot?: { frame: StageFrame; resolve: (b: Buffer) => void; reject: (e: Error) => void }
  private taking = false
  private child?: Worker
  private latest?: StageFrame | null
  private waiting = false
  private timer?: NodeJS.Timeout
  private loaded?: string
  private sent?: StageFrame | null
  private status?: string
  private stopped?: Promise<void>
  private closing = false
  private failed = false
  errors: string[] = []
  lastReply?: Reply
  constructor(
    private win: BrowserWindow,
    private bridge: Bridge,
    readonly session: string,
    private readonly bundledTest = false,
  ) {}
  private report(value: StageStatus) {
    if (value.kind === "ready" && value.jpeg) {
      this.status = undefined
      if (!this.win.isDestroyed()) this.win.webContents.send("stageStatus", this.session, value)
      return
    }
    const key = JSON.stringify(value)
    if (this.status === key || this.win.isDestroyed()) return
    this.status = key
    this.win.webContents.send("stageStatus", this.session, value)
  }
  capture(frame: StageFrame) {
    return new Promise<Buffer>((resolve, reject) => {
      if (
        this.shot ||
        !this.child ||
        this.closing ||
        !frame ||
        this.loaded !== frame.state.sceneId + ":" + frame.state.mirror
      )
        return reject(Error(msg("stageLoading")))
      this.shot = { frame, resolve, reject }
      this.latest ??= frame
      void this.flush()
    })
  }
  update(frame: StageFrame | null) {
    if (this.closing) return
    if (frame) {
      const { x, y, width, height } = frame.bounds
      if (
        ![x, y, width, height].every(Number.isSafeInteger) ||
        width < 1 ||
        height < 1 ||
        width > 16384 ||
        height > 16384 ||
        !Number.isSafeInteger(frame.state.sceneId) ||
        !Number.isFinite(frame.state.time)
      )
        return
    }
    if (!this.child) {
      if (!frame) {
        this.status = undefined
        this.failed = false
        return
      }
      if (this.failed) return
      if (!existsSync(engine) || !existsSync(resolve(project, ".godot/ide-fonts.ready"))) {
        this.report({ kind: "missing" })
        return
      }
      this.start()
    }
    this.latest = frame
    void this.flush()
  }
  private watch(child: Worker) {
    clearTimeout(this.timer)
    this.timer = setTimeout(() => this.fail(child, "Godot stage timed out"), 20000)
  }
  private start() {
    const handle = this.win.getNativeWindowHandle().readBigUInt64LE().toString()
    const child = (this.child = new Worker(resolve(__dirname, "stageWorker.cjs"), {
      workerData: { engine, project, handle },
    }))
    this.stopped = new Promise<void>((done) => child.once("exit", () => done()))
    this.waiting = true
    this.report({ kind: "loading" })
    this.watch(child)
    child.on("error", (err) => this.fail(child, String(err)))
    child.once("exit", () => this.fail(child, "Godot transport closed"))
    child.on("message", ({ log, error, reply: json }) => {
      if (log) {
        if (log.includes("ERROR:") && this.errors.length < 10) this.errors.push(log)
        console.error(log)
        return
      }
      if (child !== this.child) return
      if (error) return this.fail(child, error)
      try {
        const reply: Reply = JSON.parse(json)
        if (reply.error) throw Error(reply.error)
        clearTimeout(this.timer)
        const { jpeg, png, masks, ...diagnostic } = reply
        this.lastReply = diagnostic
        this.waiting = false
        if (!reply.ready && !reply.hidden) {
          if (!reply.attached || reply.sceneId !== this.sent?.state.sceneId)
            throw Error("Stage attachment mismatch")
          if (this.taking) {
            if (!png) throw Error("Missing PNG")
            this.shot?.resolve(Buffer.from(png, "base64"))
            this.shot = undefined
            this.taking = false
          } else if (reply.resize) {
            this.status = undefined
            this.win.webContents.send("stageStatus", this.session, {
              kind: "resize",
              id: reply.resize,
              parked: !!reply.parked,
              jpeg,
            } satisfies StageStatus)
          } else if (this.latest !== null)
            this.report({
              kind: "ready",
              sceneId: reply.sceneId!,
              mode: this.sent!.state.mode,
              videoError: reply.videoError,
              metrics: reply.metrics,
              masks,
              jpeg,
              revision: this.sent?.surface ? this.sent.revision : undefined,
            })
        }
        void this.flush()
      } catch (error) {
        this.fail(child, String(error))
      }
    })
  }
  private async flush() {
    const child = this.child
    if (!child || this.waiting || this.latest === undefined) return
    this.waiting = true
    this.watch(child)
    this.taking = !!this.shot
    const frame = this.shot?.frame ?? this.latest
    if (!this.taking) this.latest = undefined
    this.sent = frame
    try {
      let load: unknown
      if (frame) {
        const key = frame.state.sceneId + ":" + frame.state.mirror
        if (key !== this.loaded) {
          this.report({ kind: "loading" })
          // Keep the native surface attached during swaps. Godot replaces the
          // previous scene only once the new snapshot has been drawn successfully.
          load = await this.bridge.request("native", { sceneId: frame.state.sceneId })
          const data = (load as { stageData?: Record<string, string> }).stageData
          if (!this.bundledTest && !this.trusted && data && Object.keys(data).length) {
            clearTimeout(this.timer)
            const result = await dialog.showMessageBox(this.win, {
              type: "warning",
              message: msg("trustStage"),
              buttons: [msg("cancel"), msg("trustLoad")],
              defaultId: 0,
              cancelId: 0,
            })
            if (result.response !== 1) throw Error(msg("cancel"))
            this.trusted = true
            this.watch(child)
          }
          if (this.child !== child) return
          if (this.latest !== undefined) {
            const newer = this.latest as StageFrame | null
            if (
              !newer ||
              newer.state.sceneId !== frame.state.sceneId ||
              newer.state.mirror !== frame.state.mirror
            ) {
              this.waiting = false
              return void this.flush()
            }
            this.sent = newer
            this.latest = undefined
          }
          this.loaded = key
        }
      }
      const s = this.sent
      child.postMessage({
        state: s?.state,
        bounds: s?.bounds,
        park: s?.park,
        resize: s?.resize,
        surface: s?.surface,
        monitor: s?.monitor,
        picking: s?.picking,
        png: this.taking,
        load,
      })
    } catch (err) {
      this.fail(child, String(err))
    }
  }
  private fail(child: Worker, reason: string) {
    if (this.child !== child) return
    this.failed = true
    this.stop()
    this.report({ kind: "failed", reason })
  }
  close() {
    this.closing = true
    this.stop()
    return this.stopped ?? Promise.resolve()
  }
  private stop() {
    this.shot?.reject(Error(msg("stageError")))
    this.shot = undefined
    this.taking = false
    const child = this.child
    clearTimeout(this.timer)
    this.loaded = undefined
    this.child = undefined
    this.latest = undefined
    this.lastReply = undefined
    this.waiting = false
    child?.postMessage(null)
  }
}
