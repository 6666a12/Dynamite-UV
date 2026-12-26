import { useSourceReview, Instances, Difference } from "./ReviewPanel"
import { EffectGallery } from "./EffectGallery"
import type { Span } from "./ranges"
import type { EditorView } from "@codemirror/view"
import { EmptyEditor, FileTabs, NewScript, type FileEntry } from "./FileTabs"
import { byName } from "./treeOrder"
import { Splitter, useLayout } from "./Layout"
import { msg } from "../i18n"
import type { Inspection } from "./useInspection"
import { Structure } from "./Inspection"
import { Palette, type Command } from "./Palette"
import { useEffect, useState, useRef, useMemo } from "react"
import {
  Terminal,
  GalleryHorizontalEnd,
  GitCompareArrows,
  Trash2,
  AudioLines,
  Check,
  ChevronDown,
  ChevronUp,
  CircleX,
  Copy,
  FileCode2,
  FileJson,
  Folder,
  FolderOpen,
  FolderPlus,
  Image as ImageIcon,
  Play,
  Plus,
  RotateCcw,
  Save,
  Square,
  TriangleAlert,
} from "lucide-react"
import type { Problem } from "../contract"
import { Editor } from "./Editor"
import { timeLabel, type Project } from "./preview"
import type { Author } from "./useAuthor"
import { useDiagnostics } from "./useDiagnostics"

const title = (file: string) => file.split("/").at(-1)
type Props = {
  span: Span | null
  version: string
  inspect: Inspection
  a: Author
  project: Project
  visible: boolean
  modal: boolean
  report: (msg: string) => void
}

export function Professional({ span, version, inspect, a, project, visible, modal, report }: Props) {
  const { song } = project
  const layout = useLayout()
  const { selected, select, building, dirty, showPanel } = a
  const { list, checking, outline, script, generator } = useDiagnostics(a, song, visible)
  const [palette, show] = useState<"" | "commands" | "gotoSymbol" | "gotoFile">("")
  const previous = useRef<HTMLElement | null>(null)
  function launch(mode: Exclude<typeof palette, "">) {
    previous.current = document.activeElement as HTMLElement
    show(mode)
  }
  function close() {
    show("")
    previous.current?.focus()
  }
  const { jump, locate, go } = inspect
  const [filter, setFilter] = useState("")
  const [copied, copy] = useState(false)
  const { script: scriptId, scripts, current } = a.docs
  const [creating, create] = useState(false)
  const [cursors, position] = useState<Record<string, string>>({})
  const cursor = cursors[scriptId] ?? "1:1"
  useEffect(() => {
    position((old) =>
      Object.fromEntries(Object.entries(old).filter(([id]) => id === "uvsb" || a.docs.opened.includes(id))),
    )
  }, [a.docs.opened])
  const csOffset = useRef(0)
  const [referenceAt, queryReferences] = useState<{ position: number; source: string }>()
  const panel = a.panel === "references" && !referenceAt ? "problems" : a.panel
  const [references, showReferences] = useState<{ text: string; line: number; column: number }[]>()
  function findReferences() {
    showReferences(undefined)
    queryReferences({ position: csOffset.current, source: a.cs })
    showPanel("references")
  }
  useEffect(() => {
    if (!referenceAt) return
    if (referenceAt.source !== a.cs) {
      queryReferences(undefined)
      if (panel === "references") showPanel("outline")
      return
    }
    let active = true
    window.studio
      .language({ method: "references", ...referenceAt })
      .then((value) => {
        if (active) showReferences(value as typeof references)
      })
      .catch((e) => {
        if (active) {
          showReferences([])
          report(String(e))
        }
      })
    return () => {
      active = false
    }
  }, [referenceAt, a.cs])
  const [csCursor, csPosition] = useState("1:1")
  const last = useRef<Problem | null>(null)
  const cs = selected === "cs"
  const file = title(song.file || "scene.uvsb")
  const locked = building || a.saving
  const projectDirty = dirty || a.notebook.changed
  const docView = useRef<EditorView | null>(null)
  const [gallery, setGallery] = useState<EditorView>()
  const canInsert = selected === scriptId && a.draft !== null && !locked
  function openGallery() {
    if (canInsert && docView.current) setGallery(docView.current)
  }
  const {
    review,
    panel: reviewPanel,
    close: hideReview,
  } = useSourceReview(a, inspect, song.available ? song.source : "", visible)
  const diff = review.diff
  const showReview = () => review.compare(0)
  const diffTitle =
    msg("previewDiff") +
    " · " +
    (diff === undefined
      ? msg("noDiffBase")
      : diff.length
        ? msg("changeCount", { count: diff.length })
        : msg("diffUnchanged"))
  const compareButton = (
    <button
      id="previewDiff"
      title={diffTitle}
      aria-label={diffTitle}
      disabled={!diff?.length}
      aria-pressed={reviewPanel?.kind === "diff"}
      onClick={reviewPanel?.kind === "diff" ? hideReview : showReview}
    >
      <GitCompareArrows />
      {diff?.length || ""}
    </button>
  )
  const errors = list.filter((p) => p.severity === "error").length
  const fileLabel = (p: Problem) => (script.includes(p) ? (current?.name ?? file) : p.file)
  const filtered = list.filter((p) =>
    [p.message, p.code, fileLabel(p), p.severity]
      .join(" ")
      .toLowerCase()
      .includes(filter.trim().toLowerCase()),
  )
  const destination = (p: Problem) =>
    !p.line ? "" : generator.includes(p) ? "cs" : script.includes(p) ? scriptId : ""
  function open(p: Problem) {
    const dest = destination(p)
    if (!dest) return
    last.current = p
    go(dest, p.line, p.column)
  }
  function nextProblem(back: boolean) {
    const items = filtered.filter(destination)
    if (!items.length) return
    const i = last.current ? items.indexOf(last.current) : -1
    showPanel("problems")
    open(items[i < 0 ? (back ? items.length - 1 : 0) : (i + (back ? -1 : 1) + items.length) % items.length])
  }
  function execute() {
    if (locked || (!cs && selected !== scriptId)) return
    const blocking =
      cs &&
      generator.find(
        (p) =>
          p.severity === "error" && p.code !== "IDE" && p.code !== "SDK" && !a.result?.problems.includes(p),
      )
    if (blocking) {
      setFilter("")
      showPanel("problems")
      open(blocking)
      return
    }
    void a.preview(cs ? "cs" : "uvsb")
  }
  useEffect(() => {
    if (jump && jump.file !== selected) locate(undefined)
  }, [selected])
  useEffect(() => {
    locate(undefined)
    csPosition("1:1")
    csOffset.current = 0
  }, [a.generation])
  useEffect(() => {
    copy(false)
  }, [a.source, scriptId])
  useEffect(() => {
    if (a.result) setFilter("")
  }, [a.result])
  useEffect(() => {
    if (!visible || modal) {
      if (palette) show("")
      return
    }
    function key(e: KeyboardEvent) {
      if (e.isComposing || creating || palette || gallery) return
      const input = (e.target as HTMLElement).closest("textarea,input,select")
      if (e.key === "Escape" && reviewPanel) {
        hideReview()
        return
      }
      if (e.ctrlKey && !e.shiftKey && !e.altKey && (e.code === "KeyN" || e.code === "KeyW")) {
        e.preventDefault()
        if (!e.repeat && !input) {
          if (e.code === "KeyN") create(true)
          else if (selected) a.docs.close(selected)
        }
        return
      }
      if (e.ctrlKey && e.code === "KeyP") launch(e.shiftKey ? "commands" : "gotoFile")
      else if (e.ctrlKey && e.shiftKey && e.code === "KeyO") launch("gotoSymbol")
      else if (e.ctrlKey && e.shiftKey && e.code === "KeyM") showPanel(panel === "problems" ? "" : "problems")
      else if (cs && e.shiftKey && e.key === "F12" && !input) findReferences()
      else if (e.key === "F8") nextProblem(e.shiftKey)
      else if (input) return
      else if (e.key === "F5" && e.shiftKey) a.stop()
      else if (e.key === "F5") {
        if (!e.repeat) execute()
      } else if (e.ctrlKey && e.code === "KeyS" && cs) {
        if (!e.repeat) void a.manage(e.shiftKey ? "create" : "save")
      } else return
      e.preventDefault()
    }
    window.addEventListener("keydown", key)
    return () => window.removeEventListener("keydown", key)
  })
  const start: Command[] = [
    { name: msg("newScript"), shortcut: "Ctrl+N", run: () => create(true) },
    { name: msg("gotoFile"), shortcut: "Ctrl+P", run: () => launch("gotoFile") },
    { name: msg("commands"), shortcut: "Ctrl+Shift+P", run: () => launch("commands") },
  ]
  const commands: Command[] = [
    ...start.slice(0, 2),
    { name: msg("gotoSymbol"), shortcut: "Ctrl+Shift+O", run: () => launch("gotoSymbol") },
    { name: msg("pickElement"), shortcut: "Ctrl+Shift+C", run: inspect.toggle },
    { name: msg("viewScene"), run: () => inspect.show("scene") },
    { name: msg("viewCode"), run: () => inspect.show("code") },
    { name: msg("viewProblems"), shortcut: "Ctrl+Shift+M", run: () => showPanel("problems") },
    { name: msg("resetLayout"), run: layout.reset },
    { name: msg("viewOutput"), run: () => showPanel("output") },
    { name: msg("nextProblem"), shortcut: "F8", run: () => nextProblem(false) },
  ]
  if (canInsert) commands.push({ name: msg("insertEffect"), run: openGallery })
  if (diff?.length) commands.push({ name: msg("previewDiff"), run: showReview })
  if (cs) commands.push({ name: msg("findReferences"), shortcut: "Shift+F12", run: findReferences })
  if (!locked) {
    commands.push(
      { name: msg("fromSource"), shortcut: "Ctrl+Shift+S", run: () => a.manage("create") },
      { name: msg("openProject"), run: () => a.manage("open") },
      { name: msg("saveSource"), shortcut: cs ? "Ctrl+S" : "", run: () => a.manage("save") },
    )
    if (cs || (selected === scriptId && a.draft !== null))
      commands.push({ name: cs ? msg("runCS") : msg("previewScript"), shortcut: "F5", run: execute })
  }
  if (a.applied && !locked) commands.push({ name: msg("resetPreview"), run: () => a.preview("uvsb", true) })
  if (a.canStop) commands.push({ name: msg("stop"), shortcut: "Shift+F5", run: a.stop })
  const images = useMemo(() => Object.keys(song.images).sort(byName), [song])
  function entry(id: string, name: string, dirty = false): FileEntry {
    return { id, name, dirty, run: () => select(id) }
  }
  const quickFiles = [
    entry("cs", "Generator.cs", dirty),
    entry("uvsb", file!, a.isModified("uvsb")),
    ...scripts.map((s) => entry(s.id, s.name, a.isModified(s.id))),
    entry("chart", song.chartFile),
    entry("@audio", song.audioName),
    ...images.map((name) => entry(name, name)),
  ]
  if (a.generated) quickFiles.push(entry("output", msg("generatedFile")))
  const activeFile = quickFiles.find((f) => f.id === selected)
  if (activeFile)
    commands.push({
      name: msg("closeFile", { name: activeFile.name }),
      shortcut: "Ctrl+W",
      run: () => a.docs.close(selected),
    })
  const projectButtons = (
    <>
      <button disabled={locked} onClick={() => a.manage("create")} title={msg("createHint")}>
        <FolderPlus />
      </button>
      <button disabled={locked} onClick={() => a.manage("open")} title={msg("openHint")}>
        <FolderOpen />
      </button>
      <button disabled={locked} onClick={() => a.manage("save")} title={msg("saveHint")}>
        <Save />
      </button>
    </>
  )
  return (
    <>
      {gallery && (
        <EffectGallery
          editor={gallery}
          project={project}
          span={span}
          images={images}
          close={() => setGallery(undefined)}
        />
      )}
      {creating && <NewScript a={a} files={quickFiles} close={() => create(false)} />}
      {palette && (
        <Palette
          key={palette}
          close={close}
          mode={msg(palette)}
          commands={
            palette === "gotoFile"
              ? quickFiles
              : palette === "gotoSymbol"
                ? outline.map((s) => ({
                    name: s.name,
                    shortcut: msg("line") + s.line,
                    run: () => go("cs", s.line),
                  }))
                : commands
          }
        />
      )}
      <div className={"files " + (inspect.tab === "files" ? "" : "structured")}>
        <div className="treeTabs">
          {(["files", "scene", "code"] as const).map((mode) => (
            <button key={mode} aria-pressed={inspect.tab === mode} onClick={() => inspect.show(mode)}>
              {msg(mode)}
            </button>
          ))}
        </div>
        {inspect.tab !== "files" ? (
          <Structure s={inspect} outline={outline} cursor={Number(csCursor.split(":")[0])} />
        ) : (
          <>
            <div className="fileTools">
              <h3>{msg("authorProject")}</h3>
              {projectButtons}
            </div>
            <b title={a.file?.root}>
              <ChevronDown />
              {a.file?.name ?? msg("localDraft")}
              {a.notebook.changed ? " •" : ""}
            </b>
            <button onClick={() => select("cs")} className={cs ? "current" : ""}>
              <FileCode2 />
              Generator.cs{dirty ? " •" : ""}
            </button>
            {a.file && (
              <b className="nested" title={a.file.root + "/assets"}>
                <Folder />
                assets
              </b>
            )}
            {a.generated && (
              <button className={selected === "output" ? "current" : ""} onClick={() => select("output")}>
                <FileCode2 />
                {msg("generatedFile")}
              </button>
            )}
            {!!scripts.length && (
              <>
                <h3>{msg("localScripts")}</h3>
                {scripts.map((s) => (
                  <button
                    key={s.id}
                    title={s.name}
                    onClick={() => select(s.id)}
                    className={selected === s.id ? "current" : ""}
                  >
                    <FileCode2 />
                    {s.name}
                  </button>
                ))}
              </>
            )}
            <h3>{msg("readOnlyPack")}</h3>
            <b>
              <ChevronDown />
              {song.title}
            </b>
            <button onClick={() => select("chart")} className={selected === "chart" ? "current" : ""}>
              <FileJson />
              {title(song.chartFile)}
            </button>
            <button onClick={() => select("@audio")} className={selected === "@audio" ? "current" : ""}>
              <AudioLines />
              {title(song.audioName)}
            </button>
            <b>
              <ChevronDown />
              <Folder />
              storyboard
            </b>
            <button
              className={"nested " + (selected === "uvsb" ? "current" : "")}
              onClick={() => select("uvsb")}
            >
              <FileCode2 />
              {file}
            </button>
            {images.map((name) => (
              <button
                key={name}
                className={"nested " + (selected === name ? "current" : "")}
                title={name}
                onClick={() => select(name)}
              >
                <ImageIcon />
                {title(name)}
              </button>
            ))}
            <h3>{msg("outlineTitle")}</h3>
            {outline.map((s, i) => (
              <button key={i} title={s.name} onClick={() => go("cs", s.line)}>
                <span className="cyan">{s.name.includes("(") ? "ƒ" : "◇"}</span>
                {s.name.split("(")[0]}
              </button>
            ))}
          </>
        )}
      </div>
      {visible && <Splitter pane="files" />}
      <div className="code">
        <FileTabs a={a} files={quickFiles} visible={visible} create={() => create(true)} />
        {!selected && <EmptyEditor commands={start} report={report} />}
        {[{ id: "uvsb", source: a.packSource }, ...scripts.filter((s) => a.docs.opened.includes(s.id))].map(
          ({ id, source }) => (
            <Editor
              key={id === "uvsb" ? (a.packDraft === null ? "saved" : "draft") : id}
              hidden={selected !== id}
              initial={source}
              script={{ images, span }}
              activeView={docView}
              review={selected === id ? review : undefined}
              change={(v) => a.change(v, id)}
              locked={(id === "uvsb" && a.packDraft === null) || building}
              cursor={(v) => position((old) => ({ ...old, [id]: v }))}
              problems={id === scriptId ? script : undefined}
              jump={selected === id && jump?.file === id ? jump : undefined}
            />
          ),
        )}
        <Editor
          key={"cs" + a.generation}
          cs
          hidden={!cs}
          initial={a.cs}
          review={cs ? review : undefined}
          change={a.changeCs}
          locked={locked}
          cursor={(value, offset) => {
            csPosition(value)
            csOffset.current = offset
          }}
          problems={generator}
          jump={cs && jump?.file === "cs" ? jump : undefined}
        />
        {selected === "output" && a.generated && (
          <Editor
            key={a.revision}
            initial={a.generated.source}
            jump={jump?.file === "output" ? jump : undefined}
            locked
            change={() => {}}
          />
        )}
        {selected === "chart" && <Editor key="chart" initial={song.chartSource} locked change={() => {}} />}
        {selected === "@audio" ? (
          <div className="inspect">
            <AudioLines />
            {song.audioName}
            <span>
              {timeLabel(song.duration)} · {project.sound.sampleRate} Hz
            </span>
          </div>
        ) : (
          project.images.has(selected) && (
            <div className="inspect">
              <img src={project.images.get(selected)?.src} />
              {selected}
            </div>
          )
        )}
        {reviewPanel?.kind === "instances" && (
          <Instances
            key={reviewPanel.index}
            s={inspect}
            span={span}
            line={reviewPanel.index}
            close={hideReview}
          />
        )}
        {reviewPanel?.kind === "diff" && diff?.length ? (
          <Difference
            diff={diff}
            index={reviewPanel.index}
            change={review.compare}
            close={hideReview}
            version={version}
            go={(line) => go(selected, line)}
          />
        ) : null}
        {(selected || a.canStop) && (
          <div className="commands">
            {a.canStop ? (
              <button onClick={a.stop} id="stop" title="Shift+F5">
                <Square />
                {msg("stop")}
              </button>
            ) : cs ? (
              <>
                <button id="generate" disabled={locked} onClick={execute} title={msg("runHint")}>
                  <Play />
                  {msg("generate")}
                </button>
                <span
                  className="fileState"
                  title={a.file ? a.file.root + msg("seed") + a.file.seed : msg("defaultSeed")}
                >
                  {a.saving
                    ? msg("saving")
                    : a.file
                      ? projectDirty
                        ? msg("unsaved")
                        : msg("saved")
                      : msg("localDraft")}
                </span>
                <span className="spacer" />
                {compareButton}
                {projectButtons}
                <span>C#　{csCursor}</span>
              </>
            ) : selected !== scriptId ? (
              <span>
                {selected === "output" ? a.generated?.label + msg("readOnlySuffix") : msg("packReadOnly")}
              </span>
            ) : a.draft === null ? (
              <>
                <span>{msg("readOnly")}</span>
                <button id="edit" onClick={() => a.change(a.original)}>
                  <Plus />
                  {msg("createDraft")}
                </button>
              </>
            ) : (
              <>
                <button id="compile" disabled={building} onClick={execute}>
                  <Play />
                  {msg("preview")}
                </button>
                <button id="effects" title={msg("insertEffect")} disabled={!canInsert} onClick={openGallery}>
                  <GalleryHorizontalEnd />
                  <span className="effectLabel">{msg("effectGallery")}</span>
                </button>
                {compareButton}
                <button
                  title={msg("copyDraft")}
                  onClick={() =>
                    navigator.clipboard
                      .writeText(a.source)
                      .then(() => copy(true))
                      .catch(() => report(msg("copyError")))
                  }
                >
                  {copied ? <Check /> : <Copy />}
                </button>
                <button
                  id="discardScript"
                  title={msg(current ? "deleteScript" : "discardHint")}
                  disabled={building}
                  onClick={() => {
                    if (
                      !window.confirm(
                        current ? msg("confirmDeleteScript", { name: current.name }) : msg("discard"),
                      )
                    )
                      return
                    locate(undefined)
                    if (a.applied?.documentId === scriptId) void a.preview("uvsb", true, true)
                    else a.change(null)
                  }}
                >
                  {current ? <Trash2 /> : <RotateCcw />}
                </button>
                <span>
                  {msg("localDraft")}　{cursor}
                </span>
              </>
            )}
          </div>
        )}
        {visible && panel && <Splitter pane="problems" />}
        <div className="dock">
          <button id="palette" title={msg("commandHint")} onClick={() => launch("commands")}>
            <Terminal />
          </button>
          <button
            id="problems"
            className={panel === "problems" ? "chosen" : ""}
            title={msg("problemsHint")}
            onClick={() => showPanel("problems")}
          >
            {msg("problems")} <CircleX className={errors ? "error" : ""} />
            {errors}
            <TriangleAlert className={list.length - errors ? "warn" : ""} />
            {list.length - errors}
          </button>
          <button className={panel === "output" ? "chosen" : ""} onClick={() => showPanel("output")}>
            {msg("output")}
          </button>
          <button className={panel === "outline" ? "chosen" : ""} onClick={() => showPanel("outline")}>
            {msg("outline")}
          </button>
          {referenceAt && (
            <button
              className={panel === "references" ? "chosen" : ""}
              onClick={() => showPanel("references")}
            >
              {msg("references")} {references?.length}
            </button>
          )}
          <span className="spacer" />
          {panel === "problems" && (
            <input
              value={filter}
              aria-label={msg("filter")}
              placeholder={msg("filter")}
              onChange={(e) => setFilter(e.target.value)}
            />
          )}
          <button
            title={panel ? msg("collapsePanel") : msg("expandPanel")}
            onClick={() => showPanel(panel ? "" : "problems")}
          >
            {panel ? <ChevronDown /> : <ChevronUp />}
          </button>
        </div>
        {panel && (
          <div className="problems">
            {panel === "problems" ? (
              <>
                {checking && <div>{msg("checking")}</div>}
                {!checking && !filtered.length && (filter ? msg("noProblems") : msg("checkPassed"))}
                {filtered.map((p, i) => (
                  <button
                    key={i}
                    onClick={() => open(p)}
                    className={
                      "diagnostic " +
                      (destination(p) ? "jump " : "") +
                      (p.severity === "warning" ? "warn" : "error")
                    }
                    title={destination(p) ? msg("goSource") : msg("noLocation")}
                  >
                    {p.severity === "error" ? <CircleX /> : <TriangleAlert />}
                    <span>
                      <strong>{p.code}</strong> {p.message}
                      <small>
                        {fileLabel(p)}
                        {p.line > 0 ? "  [" + p.line + ", " + p.column + "]" : ""}
                      </small>
                    </span>
                  </button>
                ))}
              </>
            ) : panel === "references" ? (
              !references ? (
                msg("checking")
              ) : !references.length ? (
                msg("noReferences")
              ) : (
                references.map((ref, i) => (
                  <button
                    className="outline reference"
                    key={i}
                    onClick={() => go("cs", ref.line, ref.column)}
                  >
                    {ref.line}:{ref.column}　{ref.text}
                  </button>
                ))
              )
            ) : panel === "output" ? (
              <pre>{building ? msg("generating") : a.logText || msg("noBuild")}</pre>
            ) : (
              outline.map((s, i) => (
                <button key={i} className="outline" onClick={() => go("cs", s.line)}>
                  {s.line}　{s.name}
                </button>
              ))
            )}
          </div>
        )}
      </div>
    </>
  )
}
