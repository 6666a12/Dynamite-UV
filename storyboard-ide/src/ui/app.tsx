import { Layout, Splitter, useWorkspaceLayout } from "./Layout"
import { PanelsTopLeft } from "lucide-react"
import { msg, setLocale, locale, languages } from "../i18n"
import { useInspection, type Snapshot } from "./useInspection"
import { PickLayer, Inspector } from "./Inspection"
import { MousePointerSquareDashed } from "lucide-react"
import { StageViewport } from "./StageTools"
import { useNativePreview } from "./NativePreview"
import { Notebook } from "./Notebook"
import { useReview } from "./useReview"
import { createRoot } from "react-dom/client"
import { useEffect, useLayoutEffect, useRef, useState } from "react"
import {
  ChevronDown,
  ChevronRight,
  CodeXml,
  Disc3,
  FolderOpen,
  ListMusic,
  Maximize,
  Minimize,
  MonitorPlay,
  PanelRight,
  Pause,
  Play,
  Repeat,
  SkipBack,
  StepBack,
  StepForward,
  Volume2,
  VolumeX,
  X,
  CircleAlert,
  Film,
} from "lucide-react"
import type { Pack, Frame } from "../contract"
import { Professional } from "./Professional"
import { errorText, useAuthor } from "./useAuthor"
import { decode, paint, Transport, timeLabel, type Project } from "./preview"
import { Timeline } from "./Timeline"
import "./style.css"
import "./authorTools.css"

const api = window.studio
function changeLanguage(next: unknown) {
  const language = setLocale(next)
  document.documentElement.lang = language
  api.setLocale(language)
  return language
}
changeLanguage(localStorage.getItem("studio:locale"))
const audio = new AudioContext()
const empty: Frame = {
  sceneId: -1,
  time: 0,
  bar: 0,
  bpm: 0,
  items: [],
  compare: false,
  background: "#10151e",
}

function App() {
  const [language, updateLanguage] = useState(locale)
  const [project, show] = useState<Project>()
  const [pack, setPack] = useState<Pack>()
  const [focus, expand] = useState(false)
  const [busy, wait] = useState("")
  const [error, report] = useState("")
  const layout = useWorkspaceLayout(focus, report)
  const { pro, switchMode: professional, sidebar: panel } = layout
  const side = (sidebar: boolean) => layout.change({ sidebar })
  const [nonce, reload] = useState(0)
  const [demo, isDemo] = useState(true)
  const openingDemo = useRef(false)
  const transport = useRef<Transport | null>(null)
  const [volume, adjust] = useState(0.5)

  async function open(id: string) {
    wait(msg("opening"))
    report("")
    try {
      const next = await decode(await api.prepare(id), audio)
      await api.commit()
      transport.current?.dispose()
      show(next)
      isDemo(openingDemo.current)
      reload((n) => n + 1)
      setPack(undefined)
    } catch (e) {
      report(errorText(e))
    } finally {
      wait("")
    }
  }
  async function choose(sample: boolean) {
    transport.current?.pause()
    wait(msg("choosing"))
    report("")
    try {
      const list = await api.choose(sample)
      if (list) {
        openingDemo.current = sample
        if (sample || list.charts.length === 1) {
          await open(list.charts[0])
          return
        }
        setPack(list)
      }
    } catch (e) {
      report(errorText(e))
    } finally {
      wait("")
    }
  }
  function selectChart() {
    transport.current?.pause()
    openingDemo.current = demo
    setPack(project?.song)
  }
  function cancel() {
    void api.cancel()
    setPack(undefined)
    report("")
  }
  useEffect(() => {
    void choose(true)
  }, [])
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (e.key === "Escape" && !busy) {
        if (pack || error) cancel()
        else expand(false)
      }
      if (!e.shiftKey && e.ctrlKey && e.key.toLowerCase() === "o" && !pack && !busy) void choose(false)
    }
    window.addEventListener("keydown", key)
    return () => window.removeEventListener("keydown", key)
  })
  return (
    <Layout.Provider value={layout}>
      <main
        style={layout.style}
        className={(pro ? "pro " : "simple ") + (focus ? "focus " : "") + (panel ? "" : "hiddenPanel")}
      >
        <header>
          <div className="brand">
            <svg
              width="25"
              height="25"
              viewBox="0 0 28 28"
              fill="none"
              stroke="currentColor"
              strokeWidth="1.7"
            >
              <path d="m2 12 8-8h15l-8 8z M2 18l6-6m3 6 6-6m-6 6H2m23-8-8 8h-6m14-2-8 8H2l6-6" />
            </svg>
            Storyboard <small>IDE</small>
          </div>
          <button
            className="open"
            onClick={() => choose(false)}
            disabled={!!busy}
            title={msg("openPackHint")}
          >
            <FolderOpen />
            {msg("openPack")}
          </button>
          {!demo && <button onClick={() => choose(true)}>{msg("demo")}</button>}
          <nav>
            <button id="normal" aria-pressed={!pro} onClick={() => professional(false)}>
              <MonitorPlay />
              {msg("normal")}
            </button>
            <button id="pro" aria-pressed={pro} onClick={() => professional(true)}>
              <CodeXml />
              {msg("pro")}
            </button>
          </nav>
          <select
            id="language"
            title={msg("language")}
            aria-label={msg("language")}
            value={language}
            onChange={(e) => {
              const next = changeLanguage(e.target.value)
              updateLanguage(next)
              try {
                localStorage.setItem("studio:locale", next)
              } catch {
                report(msg("storageFull"))
              }
            }}
          >
            {languages.map(({ id, name }) => (
              <option key={id} value={id} lang={id}>
                {name}
              </option>
            ))}
          </select>
          <button
            className="asideToggle"
            title={msg("toggleNotes")}
            aria-pressed={panel && !focus}
            onClick={() => {
              if (focus) {
                expand(false)
                side(true)
              } else side(!panel)
            }}
          >
            <PanelRight />
          </button>
          <button
            id="resetLayout"
            title={msg("resetLayout")}
            onClick={() => {
              expand(false)
              layout.reset()
            }}
          >
            <PanelsTopLeft />
          </button>
        </header>
        {project && (
          <Workspace
            key={nonce}
            {...{ project, transport, selectChart, demo, pro, focus, expand, volume, adjust, report }}
            panel={panel}
            modal={!!pack || !!busy || !!error}
          />
        )}
        {(pack || busy || error) && (
          <div className="overlay">
            <section role="dialog">
              {busy ? (
                <p>{busy}</p>
              ) : (
                <>
                  <button className="close" onClick={cancel} title={msg("close")}>
                    <X />
                  </button>
                  {error && (
                    <p className="error">
                      <CircleAlert />
                      {error}
                    </p>
                  )}
                  {pack && (
                    <>
                      <h2>{pack.title}</h2>
                      <p>{msg("chooseChart")}</p>
                      {pack.charts.map((id) => (
                        <button className="choice" key={id} onClick={() => open(id)}>
                          <ListMusic />
                          {id}
                          <ChevronRight />
                        </button>
                      ))}
                    </>
                  )}
                  {!project && !pack && <button onClick={() => choose(false)}>{msg("otherPack")}</button>}
                </>
              )}
            </section>
          </div>
        )}
      </main>
    </Layout.Provider>
  )
}

type Props = {
  project: Project
  transport: React.RefObject<Transport | null>
  selectChart: () => void
  panel: boolean
  pro: boolean
  demo: boolean
  focus: boolean
  modal: boolean
  expand: (v: boolean) => void
  volume: number
  adjust: (v: number) => void
  report: (msg: string) => void
}

function Workspace({
  project,
  transport,
  selectChart,
  demo,
  panel,
  pro,
  focus,
  modal,
  expand,
  volume,
  adjust,
  report,
}: Props) {
  const { song } = project
  const canvas = useRef<HTMLCanvasElement>(null)
  const [frame, setFrame] = useState(empty)
  const [reference, remember] = useState<Snapshot>()
  const { playing, run, repeat, update, toggle, timeline, restore } = useReview(transport, song)
  const {
    seek,
    loop,
    view: { end },
  } = timeline
  const [pinning, setPinning] = useState(false)
  const version = JSON.stringify([song.instance, song.id, song.chartId, song.recordingId])
  const key = "studio:" + version
  const store = (slot: string, value: string | null) => {
    try {
      if (value === null) localStorage.removeItem(key + slot)
      else localStorage.setItem(key + slot, value)
    } catch {
      report(msg("storageFull"))
    }
  }
  const author = useAuthor({ project, transport, key, store, report, update, pause: timeline.pause, pinning })
  const { notes, saveNotes, signature } = author.notebook
  const { applied, building, current } = author
  const pinned = reference && author.previewLabel(reference.applied)
  const active = frame.compare ? "A · " + pinned : pinned ? "B · " + current : current
  const snapshot = {
    keyframes: timeline.view.keyframes,
    sceneId: timeline.view.sceneId,
    scene: timeline.view.scene,
    applied,
  }
  const inspect = useInspection({
    frame,
    project,
    author,
    snapshot: frame.compare && reference ? reference : snapshot,
    visible: pro && !focus && !modal,
    playing,
    pause: timeline.pause,
    seek,
  })
  const stage = useNativePreview(song.stageSession, canvas, transport, frame, playing, inspect, modal, {
    recording: song.recording,
    notes: song.notes,
    keys: (frame.compare && reference ? reference : snapshot).keyframes,
    end,
    pause: timeline.pause,
    seek,
  })
  const [approx, setApprox] = useState(false)
  useLayoutEffect(() => {
    if (stage.enabled || !inspect.valid) return
    setApprox(paint(canvas.current!, { ...frame, items: inspect.items }, project))
  }, [frame, inspect.items, inspect.valid, project, stage.enabled])
  const unavailable =
    stage.enabled && !song.available && !frame.compare && !applied && song.status !== "NotBound"
  const draftBadge = [
    author.badge,
    stage.notice || (unavailable ? song.diagnostics[0] : !stage.enabled && approx ? msg("approx") : ""),
  ]
    .filter(Boolean)
    .join(" · ")
  async function pinFrame() {
    if (pinning || building) return
    const t = transport.current
    setPinning(true)
    try {
      const view = await api.pin(!pinned)
      if (t !== transport.current) return
      remember(pinned ? undefined : snapshot)
      author.refresh(view)
    } catch (e) {
      report(errorText(e))
    } finally {
      setPinning(false)
    }
  }
  useEffect(() => {
    const t = new Transport(
      project,
      audio,
      (f) => {
        setFrame(f)
        run(t.playing)
      },
      (e) => {
        run(false)
        report(errorText(e))
      },
    )
    transport.current = t
    t.volume(volume)
    t.seek(0)
    return () => t.dispose()
  }, [project])
  useEffect(() => transport.current!.volume(volume), [volume])
  useEffect(() => {
    function onKey(e: KeyboardEvent) {
      if (modal || e.isComposing) return
      if (e.ctrlKey || e.altKey || e.metaKey) return
      if ((e.target as HTMLElement).closest("textarea,input:not([type=range]),select,[contenteditable=true]"))
        return
      if (e.code === "KeyM" && !e.repeat && !e.ctrlKey && !e.altKey && !e.metaKey) {
        if (!author.saving)
          saveNotes([
            ...notes,
            {
              id: crypto.randomUUID(),
              time: frame.time,
              text: msg("marker", { number: notes.length + 1 }),
              author: signature.trim(),
              updatedAt: Date.now(),
            },
          ])
      }
      if ((e.target as HTMLElement).closest("input")) return
      if (e.code === "Space" && !(e.target as HTMLElement).closest("button")) {
        e.preventDefault()
        if (!e.repeat) toggle()
      }
      if (e.code === "ArrowLeft") seek(frame.time - 1 / 60)
      if (e.code === "ArrowRight") seek(frame.time + 1 / 60)
    }
    window.addEventListener("keydown", onKey)
    return () => window.removeEventListener("keydown", onKey)
  })
  return (
    <>
      <div className="content">
        <Professional
          inspect={inspect}
          span={timeline.span}
          version={active}
          a={author}
          project={project}
          report={report}
          visible={pro && !focus}
          modal={modal}
        />
        {pro && !focus && <Splitter pane="editor" />}
        <div className="viewer">
          <div className="toolbar">
            <Disc3 className="cyan" />
            <strong>{song.title}</strong>
            {demo && <span className="tag">{msg("demo")}</span>}
            <button id="chart" onClick={selectChart} title={msg("chooseChart")}>
              {song.chartId}
              <ChevronDown />
            </button>
            <span className="spacer" />
            {pro && !focus && (
              <button
                id="pick"
                aria-pressed={inspect.picking}
                disabled={!inspect.ready || !inspect.nodes.length}
                title={msg("pickHint")}
                onClick={inspect.toggle}
              >
                <MousePointerSquareDashed />
                {msg("pick")}
              </button>
            )}
            <div className="versions">
              {pinned && (
                <>
                  <button
                    id="showA"
                    aria-pressed={frame.compare}
                    title={pinned}
                    disabled={building || pinning}
                    onClick={() => transport.current!.showReference(true)}
                  >
                    A
                  </button>
                  <button
                    id="showB"
                    aria-pressed={!frame.compare}
                    title={current}
                    disabled={building || pinning}
                    onClick={() => transport.current!.showReference(false)}
                  >
                    B
                  </button>
                </>
              )}
              <button
                id="pin"
                disabled={building || pinning || (!pinned && !song.available && applied === undefined)}
                title={pinned ? msg("unpin") : msg("pinHint")}
                onClick={pinFrame}
              >
                {pinned ? <X /> : msg("pin")}
              </button>
            </div>
            {stage.controls}
            <button id="focus" title={msg("focus")} onClick={() => expand(!focus)}>
              {focus ? <Minimize /> : <Maximize />}
            </button>
          </div>
          {stage.panel}
          <div className={"stage" + (stage.enabled ? " native" : "")}>
            <StageViewport camera={stage.camera} picking={inspect.picking}>
              <canvas id="stage" ref={canvas} width="1920" height="1080" />
              {stage.canPick && inspect.inspecting && (
                <PickLayer s={inspect} project={project} masks={stage.masks} />
              )}
            </StageViewport>
            {stage.enabled && (!stage.ready || (inspect.picking && !stage.canPick)) && (
              <div className="fallback" role="status">
                {stage.ready ? msg("stagePending") : stage.label}
              </div>
            )}
            {!stage.enabled && !frame.compare && !song.available && applied === undefined && (
              <div className="fallback">
                <Film />
                {active}
                <small>{song.diagnostics[0] || msg("audioReady")}</small>
              </div>
            )}
            {!stage.enabled && draftBadge && (
              <span className="warning" title={author.logText || draftBadge}>
                {draftBadge}
              </span>
            )}
          </div>
          {stage.stats}
          {inspect.inspecting && (
            <>
              <Splitter pane="properties" />
              <Inspector s={inspect} />
            </>
          )}
          <div className="transport">
            <div className="times">
              <strong>{timeLabel(frame.time)}</strong>
              <span>/</span>
              {timeLabel(end)}
            </div>
            <div className="controls">
              <button title={msg("rewind")} onClick={() => seek(0)}>
                <SkipBack />
              </button>
              <button title={msg("prevFrame")} onClick={() => seek(frame.time - 1 / 60)}>
                <StepBack />
              </button>
              <button className="play" id="play" title={msg("playPause")} onClick={toggle}>
                {playing ? <Pause /> : <Play />}
              </button>
              <button title={msg("nextFrame")} onClick={() => seek(frame.time + 1 / 60)}>
                <StepForward />
              </button>
              <button
                title={timeline.span ? msg("loopRange") : msg("loopAll")}
                aria-pressed={loop}
                onClick={() => {
                  repeat(!loop)
                }}
              >
                <Repeat />
              </button>
            </div>
            <div className="volume">
              <button title={msg("mute")} onClick={() => adjust(volume ? 0 : 0.5)}>
                {volume ? <Volume2 /> : <VolumeX />}
              </button>
              <input
                type="range"
                aria-label={msg("volume")}
                value={volume}
                min="0"
                max="1"
                step=".01"
                onChange={(e) => adjust(+e.target.value)}
              />
            </div>
          </div>
        </div>
        {panel && !focus && <Splitter pane="notes" />}
        <Notebook
          key={author.file?.root ?? "local"}
          stageLabel={stage.label}
          author={author}
          song={song}
          active={active}
          notes={notes}
          save={saveNotes}
          span={timeline.span}
          end={end}
          restore={restore}
          time={frame.time}
          seek={seek}
          storageKey={key + author.notebook.scope}
          store={(slot, v) => store(author.notebook.scope + slot, v)}
        />
        <Splitter pane="timeline" />
      </div>
      <Timeline {...timeline} project={project} notes={notes} time={frame.time} />
      <footer>
        <span className="state">
          <i />
          {active}
        </span>
        {stage.enabled && draftBadge && (
          <span className="warning" title={author.logText || draftBadge}>
            {draftBadge}
          </span>
        )}
        <span className="resolution">1920 × 1080</span>
        <span className="spacer" />
        <span>
          {song.notes.length} {msg("notesCount")}
        </span>
        <span>{frame.bpm.toFixed(2)} BPM</span>
        <span>
          {msg("bar")} {frame.bar.toFixed(3)}
        </span>
      </footer>
    </>
  )
}

createRoot(document.querySelector("#root")!).render(<App />)
