import { blank, useDocuments } from "./useDocuments"
import { useLayout } from "./Layout"
import { msg, type MessageKey } from "../i18n"
import { useRef, useState } from "react"
import type { AuthorFile, Problem, View } from "../contract"
import { useNotebook } from "./useNotebook"
import { template } from "../template"
import { decodeImages, type Project, type Transport } from "./preview"

const api = window.studio
export const errorText = (e: unknown) =>
  String(e).replace(/^.*?Error invoking remote method '[^']+': Error: /, "")
type Options = {
  project: Project
  transport: React.RefObject<Transport | null>
  key: string
  store: (slot: string, value: string | null) => void
  report: (msg: string) => void
  update: (view: View) => void
  pause: () => void
  pinning: boolean
}
type Published = {
  kind: "cs" | "uvsb"
  source: string
  documentId?: string
  revision: number
  name?: string
  root?: string
  lines?: Record<number, number>
  output?: string
}
type Result = { documentId?: string; kind: "cs" | "uvsb"; problems: Problem[]; ok: boolean }
export function useAuthor({ project, transport, key, store, report, update, pause, pinning }: Options) {
  const { song } = project
  const docs = useDocuments(song, key, store)
  const { selected, open: select, script } = docs
  const [packDraft, edit] = useState<string | null>(() => localStorage.getItem(key + ":code"))
  const original = song.source || blank
  const draft = docs.current?.source ?? packDraft
  const packSource = packDraft ?? original
  const sourceFor = (id: string) =>
    id === "uvsb" ? packSource : docs.scripts.find((s) => s.id === id)?.source
  const source = draft ?? original
  const [file, setFile] = useState<AuthorFile>()
  const [cs, setCs] = useState(() => localStorage.getItem(key + ":cs") ?? template)
  const [generation, reload] = useState(0)
  const [saving, setSaving] = useState(false)
  const [phase, setPhase] = useState<MessageKey | "">("")
  const [lastResult, setResult] = useState<Result>()
  const result = lastResult?.kind === "uvsb" && lastResult.documentId !== script ? undefined : lastResult
  const [lastRun, logOutput] = useState<
    (Result & { elapsed: string; log: string; assets?: number }) | "cancelled"
  >()
  const logText =
    lastRun === "cancelled"
      ? msg(lastRun)
      : !lastRun
        ? ""
        : [
            [
              lastRun.kind === "cs" ? "Generator.cs" : "UVSB",
              msg(lastRun.ok ? "success" : "failure"),
              lastRun.elapsed + " s",
            ].join(" · "),
            lastRun.log +
              (lastRun.assets === undefined ? "" : msg("assetSummary", { count: lastRun.assets })),
            ...lastRun.problems.map(
              (p) => p.code + " " + p.file + " (" + p.line + "," + p.column + ") " + p.message,
            ),
          ].join("\n")
  const [cancelled, cancel] = useState(false)
  const [generated, output] = useState<{ source: string; revision: number; name?: string }>()
  const [applied, publish] = useState<Published>()
  const [revision, advance] = useState(0)
  const layout = useLayout()
  const panel = layout.professional.panel ?? "problems"
  const showPanel = (panel: string) => layout.change({ panel }, "professional")
  const job = useRef<"running" | "cancel" | "publish" | null>(null)
  const building = !!phase
  const isModified = (id: string) => {
    if (id === "uvsb" && packDraft === null) return false
    return applied?.kind === "uvsb" && applied.documentId === id
      ? sourceFor(id) !== applied.source
      : id !== "uvsb" || packSource !== song.source
  }
  const modified = isModified(script)
  const dirty = cs !== (file?.source ?? template)
  const outdated =
    applied?.kind === "cs"
      ? applied.source !== cs || applied.root !== file?.root
      : applied
        ? sourceFor(applied.documentId ?? "uvsb") !== applied.source
        : selected === "cs"
          ? dirty
          : modified
  const badge = phase
    ? msg(phase) + msg("keepPreview")
    : cancelled
      ? msg("cancelBadge")
      : result && !result.ok
        ? msg("failedBadge")
        : outdated || (selected === "cs" ? dirty && applied?.kind !== "cs" : selected === script && modified)
          ? msg("modified")
          : ""
  const buildLabel = (v: { revision: number; name?: string }) =>
    msg("buildLabel") + v.revision + " · " + (v.name ?? msg("localDraft"))
  const previewLabel = (v: Published | undefined) =>
    v
      ? v.kind === "cs"
        ? buildLabel(v)
        : (v.name ? v.name + " · " : "") + msg("draftPreview") + v.revision
      : song.available
        ? msg("bound")
        : song.status === "NotBound"
          ? msg("unbound")
          : msg("unavailable")
  const current = previewLabel(applied)
  const slot = (f?: AuthorFile) => (f ? ":cs:" + f.root : ":cs")
  function change(v: string | null, id = script) {
    cancel(false)
    if (id !== "uvsb") docs.editScript(id, v)
    else {
      edit(v)
      store(":code", v)
    }
    if (lastResult?.documentId === id) setResult(undefined)
  }
  function changeCs(v: string) {
    cancel(false)
    setCs(v)
    store(slot(file), v === (file?.source ?? template) ? null : v)
    if (result?.kind === "cs") setResult(undefined)
  }
  const notebook = useNotebook(key, file, store, report)
  async function manage(action: "open" | "save" | "create", keepTab = false) {
    if (saving || building) return
    if (action === "save" && notebook.conflict) {
      report(msg("noteConflict"))
      return
    }
    if (notebook.editing) {
      report(msg("finishNote"))
      return
    }
    if (action === "open" && (dirty || notebook.changed) && !window.confirm(msg("switchProject"))) return
    setSaving(true)
    const t = transport.current
    try {
      const next = await api.project(action === "save" && !file ? "create" : action, cs, notebook.notes)
      if (!next || transport.current !== t) return
      cancel(false)
      setFile(next)
      notebook.load(next, action === "open")
      if (!keepTab) select("cs")
      if (action === "open") {
        const local = localStorage.getItem(key + slot(next))
        const recover = local !== null && local !== next.source && window.confirm(msg("recover"))
        setCs(recover ? local : next.source)
        reload((n) => n + 1)
        logOutput(undefined)
        setResult(undefined)
      } else {
        store(slot(next), null)
        if (!file) store(":cs", null)
      }
    } catch (e) {
      report(errorText(e))
    } finally {
      setSaving(false)
    }
  }
  function refresh(view: View) {
    const keep = new Set(view.retained)
    for (const id of project.images.keys())
      if (id.startsWith("generated:") && !keep.has(id)) project.images.delete(id)
    update(view)
  }
  function stop() {
    if (job.current !== "running") return
    job.current = "cancel"
    setPhase("stopping")
    void api.stopGeneration()
  }
  async function preview(kind: "cs" | "uvsb", reset = false, discard = false) {
    if (building || pinning || saving || job.current || (kind === "uvsb" && !reset && draft === null)) return
    const t = transport.current!
    const started = performance.now()
    pause()
    cancel(false)
    setResult(undefined)
    const problems: Problem[] = []
    let log = ""
    let assets: number | undefined
    setPhase(kind === "cs" ? "waiting" : "validating")
    function ensureActive() {
      if (transport.current !== t || job.current === "cancel") throw Error(msg("cancelled"))
    }
    function finish(ok: boolean) {
      const elapsed = ((performance.now() - started) / 1000).toFixed(2)
      logOutput({ kind, ok, problems, elapsed, log, assets })
      setResult({ kind, ok, problems, documentId: kind === "uvsb" ? script : undefined })
      showPanel(!ok || problems.length ? "problems" : "output")
    }
    try {
      if (kind === "cs") {
        job.current = "running"
        const r = await api.generate(cs)
        if (r.cancelled) job.current = "cancel"
        ensureActive()
        log = r.log
        problems.push(...r.problems)
        if (!r.ok) throw Error(r.error || msg("buildError"))
        setPhase("decoding")
        const images = await decodeImages(r.images!)
        ensureActive()
        job.current = "publish"
        setPhase("publishing")
        const view = await api.useGenerated(r.id!)
        ensureActive()
        for (const [id, image] of images) project.images.set(id, image)
        refresh(view)
        const version = { revision: revision + 1, name: file?.name }
        select("output", false)
        output({ source: r.source!, ...version })
        publish({ kind, source: cs, ...version, root: file?.root, lines: r.lines, output: r.source })
        assets = r.assets ?? 0
      } else {
        const view = await api.compile(reset ? null : source)
        ensureActive()
        refresh(view)
        if (reset) {
          if (discard) change(null)
          publish(undefined)
        } else publish({ kind, source, documentId: script, name: docs.current?.name, revision: revision + 1 })
      }
      if (!reset) advance((n) => n + 1)
      finish(true)
    } catch (e) {
      if (transport.current !== t) return
      if (job.current === "cancel") {
        cancel(true)
        logOutput("cancelled")
        showPanel("output")
        return
      }
      const message = errorText(e)
      log += "\n" + message
      if (!problems.some((p) => p.severity === "error")) {
        const pos = message.match(/untitled\.uvsb:(\d+):(\d+):/)
        problems.push({
          code: kind === "cs" ? "SDK" : "UVSB",
          severity: "error",
          file: kind === "cs" ? "Generator.cs" : "scene.uvsb",
          line: Number(pos?.[1] ?? 0),
          column: Number(pos?.[2] ?? 0),
          length: 1,
          message,
        })
      }
      finish(false)
    } finally {
      job.current = null
      setPhase("")
    }
  }
  return {
    docs,
    packDraft,
    packSource,
    sourceFor,
    isModified,
    selected,
    select,
    file,
    cs,
    changeCs,
    dirty,
    generation,
    saving,
    manage,
    notebook,
    source,
    original,
    draft,
    change,
    preview,
    stop,
    building,
    logText,
    canStop: job.current === "running",
    applied,
    badge,
    current,
    result,
    previewLabel,
    generated: generated && { source: generated.source, label: buildLabel(generated) },
    panel,
    showPanel,
    refresh,
    revision,
  }
}
export type Author = ReturnType<typeof useAuthor>
