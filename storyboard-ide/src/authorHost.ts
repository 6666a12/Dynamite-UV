import { msg, locale } from "./i18n"
import { randomUUID } from "node:crypto"
import { spawn } from "node:child_process"
import { dialog, ipcMain, type BrowserWindow } from "electron"
import { mkdtemp, readFile, rm } from "node:fs/promises"
import { join, dirname, basename, resolve } from "node:path"
import { tmpdir } from "node:os"
import { Bridge, authorDll } from "./bridge"
import type { Analysis, BuildReport, Song, LanguageQuery } from "./contract"
import { AuthorProject, type Target } from "./projects"
import { template } from "./template"

function checked(source: string) {
  if (typeof source !== "string" || Buffer.byteLength(source) > 4 * 1024 * 1024)
    throw Error(msg("sourceLimit"))
  return source
}

async function run(
  work: string,
  source: string,
  chart: string,
  seed: number,
  signal: AbortSignal,
): Promise<BuildReport> {
  signal.throwIfAborted()
  const worker = spawn("dotnet", [authorDll, "--build", work], { cwd: work, windowsHide: true })
  const stop = () => worker.kill()
  signal.addEventListener("abort", stop, { once: true })
  let log = ""
  function append(data: string) {
    log = (log + data).slice(-64000)
  }
  worker.stdout.setEncoding("utf8").on("data", append)
  worker.stderr.setEncoding("utf8").on("data", append)
  worker.stdin.on("error", () => {})
  const result = new Promise<number | null>((ok, fail) => {
    worker.on("close", ok)
    worker.on("error", fail)
  })
  worker.stdin.end(JSON.stringify({ method: "build", source, chart, seed, locale }) + "\n")
  const code = await result.finally(() => signal.removeEventListener("abort", stop))
  signal.throwIfAborted()
  if (code !== 0) throw Error(msg("processExit") + code + "\n" + log)
  const report = JSON.parse(await readFile(join(work, "report.json"), "utf8"))
  return { ...report, log }
}

export class AuthorHost {
  private project?: AuthorProject
  private target?: Target
  private session?: Bridge
  private service?: Bridge
  private task?: AbortController
  private candidate?: string
  private saving = false

  constructor(
    private win: BrowserWindow,
    private testing: boolean,
  ) {
    ipcMain.handle("language", async (_, query: LanguageQuery) => {
      checked(query.source)
      if (query.method === "uvsb") return this.session!.request("uvsb", { source: query.source })
      this.service ??= new Bridge()
      return this.service.request(query.method, { source: query.source, position: query.position })
    })
    ipcMain.handle("project", async (_, action, source, notes) => {
      if (!this.target || this.task || this.saving) throw Error(msg("projectBusy"))
      this.saving = true
      const target = this.target
      try {
        let project: AuthorProject
        if (action === "open") {
          const choice = await dialog.showOpenDialog(win, {
            title: msg("openProjectTitle"),
            properties: ["openFile"],
            defaultPath: dirname(target.root),
            filters: [{ name: "project.json", extensions: ["json"] }],
          })
          if (choice.canceled) return null
          project = await AuthorProject.open(target, choice.filePaths[0])
        } else if (action === "create") {
          const choice = await dialog.showSaveDialog(win, {
            title: msg("newProjectTitle"),
            buttonLabel: msg("newProject"),
            defaultPath: join(dirname(target.root), basename(target.root) + ".storyboard"),
          })
          if (choice.canceled || !choice.filePath) return null
          project = await AuthorProject.create(target, choice.filePath, checked(source), notes)
        } else if (action === "save" && this.project) return await this.project.save(checked(source), notes)
        else throw Error(msg("selectProject"))
        if (this.target !== target) throw Error(msg("chartChanged"))
        this.project = project
        return project.info()
      } finally {
        this.saving = false
      }
    })
    ipcMain.handle("generate", (_, source) => this.generate(checked(source)))
    ipcMain.handle("stopGeneration", () => {
      this.task?.abort(Error(msg("cancelled")))
      this.candidate = undefined
    })
    ipcMain.handle("useGenerated", (_, id) => {
      if (!this.session || !this.candidate || id !== this.candidate) throw Error(msg("expiredBuild"))
      this.candidate = undefined
      return this.session.request("publishGenerated")
    })
  }

  attach(session: Bridge, root: string, song: Song) {
    this.task?.abort(Error(msg("chartSwitched")))
    this.candidate = undefined
    this.project = undefined
    this.target = { root, id: song.id, chartId: song.chartId, recordingId: song.recordingId }
    this.session = session
  }
  close() {
    this.task?.abort()
    this.service?.stop()
  }

  private async generate(source: string) {
    const session = this.session,
      target = this.target,
      project = this.project
    if (!session || !target || this.task || this.saving) throw Error(msg("busy"))
    const task = (this.task = new AbortController())
    this.candidate = undefined
    let report: BuildReport | undefined
    let work: string | undefined
    let timer: NodeJS.Timeout | undefined
    try {
      // F5 can arrive before the debounced diagnostics. Check this exact buffer before asking to run it.
      this.service ??= new Bridge()
      const check = (await this.service.request("check", { source })) as Analysis
      task.signal.throwIfAborted()
      if (check.problems.some((p) => p.severity === "error"))
        return { ok: false, problems: check.problems, log: msg("compileFailed") }
      if (this.testing) {
        if (project || source !== template || target.root !== resolve(__dirname, "demo"))
          throw Error(msg("testOnly"))
      } else {
        const answer = await dialog.showMessageBox(this.win, {
          type: "warning",
          title: msg("trustTitle"),
          message: msg("trustHeading"),
          detail:
            (project?.root ?? msg("unsavedDraft")) + msg("trustChart") + target.chartId + msg("trustDetail"),
          buttons: [msg("cancel"), msg("runOnce")],
          cancelId: 0,
          defaultId: 0,
        })
        if (answer.response !== 1) return { ok: false, cancelled: true, problems: [], log: msg("cancelled") }
      }
      task.signal.throwIfAborted()
      timer = setTimeout(() => task.abort(Error(msg("timeout"))), 30000)
      const prefix = join(tmpdir(), "du-studio-")
      work = await mkdtemp(prefix)
      await session.request("snapshot", { work })
      task.signal.throwIfAborted()
      await project?.snapshotAssets(join(work, "author"), task.signal)
      report = await run(work, source, target.chartId, project?.seed ?? 2026, task.signal)
      if (!report.ok) return report
      const output = (await session.request("prepareGenerated", { work })) as object
      task.signal.throwIfAborted()
      const id = (this.candidate = randomUUID())
      return { ...report, ...output, id }
    } catch (error) {
      return {
        ok: false,
        problems: report?.problems ?? [],
        log: report?.log ?? "",
        error: String(task.signal.reason ?? error),
      }
    } finally {
      clearTimeout(timer)
      if (work && dirname(work) === resolve(tmpdir()) && basename(work).startsWith("du-studio-")) {
        await rm(work, { recursive: true, force: true, maxRetries: 2 }).catch((e) => console.error(e))
      }
      this.task = undefined
    }
  }
}
