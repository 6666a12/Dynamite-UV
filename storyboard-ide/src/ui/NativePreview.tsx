import { useLayoutEffect, useState, useRef, type RefObject } from "react"
import { useCamera, StageSteps } from "./StageTools"
import { Camera, SlidersHorizontal, X } from "lucide-react"
import type { Frame, StageMode, StageOptions, StageStatus, StageFrame } from "../contract"
import { msg } from "../i18n"
import type { Inspection } from "./useInspection"
import type { Transport } from "./preview"
import { useLayout } from "./Layout"
import { NativeResize } from "./nativeResize"
import "./nativePreview.css"

const defaults: StageOptions = {
  mode: "game",
  speed: 10,
  mirror: false,
  dim: 50,
  hud: true,
  notes: true,
  lines: true,
  effects: true,
  background: true,
}
const modes = { game: "compositeMode", show: "performanceMode", chart: "chartMode" } as const
const labels = Object.keys(modes) as StageMode[]
function preferences(): StageOptions {
  try {
    const value = JSON.parse(localStorage.getItem("studio:stage") ?? "null")
    if (
      value &&
      labels.includes(value.mode) &&
      [value.speed, value.dim].every(Number.isInteger) &&
      value.speed >= 1 &&
      value.speed <= 20 &&
      value.dim >= 0 &&
      value.dim <= 100 &&
      typeof value.mirror === "boolean" &&
      typeof value.hud === "boolean"
    )
      return { ...defaults, ...value }
  } catch {}
  return defaults
}

export function useNativePreview(
  session: string | undefined,
  canvas: RefObject<HTMLCanvasElement | null>,
  transport: RefObject<Transport | null>,
  frame: Frame,
  playing: boolean,
  inspect: Inspection,
  modal: boolean,
  tools: {
    recording?: boolean
    notes: number[]
    keys: number[]
    end: number
    pause: () => void
    seek: (t: number) => void
  },
) {
  const [options, set] = useState(preferences)
  const [status, report] = useState<StageStatus>({ kind: "loading" })
  const [sketch, selectSketch] = useState(!session)
  const [settings, expand] = useState(false)
  const checking =
    inspect.inspecting &&
    (inspect.picking || inspect.index >= 0 || inspect.solo >= 0 || inspect.hidden.size > 0)
  const enabled = !!session && !sketch
  const camera = useCamera()
  const [monitor, watch] = useState(false)
  const [saving, save] = useState(false)
  const [message, notify] = useState("")
  const needsSurface = !!(tools.recording || checking || camera.guides || camera.view.k !== 1)
  const requestOptions = useRef({ surface: false, monitor: false, picking: false })
  requestOptions.current = { surface: needsSurface, monitor, picking: inspect.picking }
  const revision = useRef(0)
  const [shown, mark] = useState(-1)
  const mode = checking && options.mode === "chart" ? "game" : options.mode
  const visible = inspect.items === frame.items ? null : new Set(inspect.items)
  const excluded = visible ? frame.items.flatMap((item, i) => (visible.has(item) ? [] : [i])) : undefined
  const last = useRef("")
  const { prepareResize } = useLayout()
  const surface = useRef<NativeResize | null>(null)
  const displayed = useRef<StageFrame | null>(null)
  const covered = useRef(false)
  const latest = useRef<StageFrame["state"] | null>(null)
  latest.current =
    enabled && inspect.valid && !modal
      ? {
          ...options,
          mode,
          background: options.background && !(inspect.inspecting && inspect.solo >= 0),
          excluded,
          video: frame.video,
          videoFrame: frame.videoFrame,
          sceneId: frame.sceneId,
          time: frame.time,
          playing,
          epoch: transport.current?.epoch ?? 0,
        }
      : null
  const sync = () => {
    if (!session || !canvas.current) return
    const state = latest.current
    let request: StageFrame | null = null
    if (state && !covered.current) request = surface.current?.request(state) ?? null
    else surface.current?.cancel()
    if (state && !covered.current && !request) {
      const box = canvas.current.closest(".stageViewport")!.getBoundingClientRect(),
        scale = window.devicePixelRatio
      const px = (n: number) => Math.round(n * scale)
      if (box.width && box.height)
        request = {
          state,
          ...requestOptions.current,
          bounds: {
            x: px(box.left),
            y: px(box.top),
            width: px(box.right) - px(box.left),
            height: px(box.bottom) - px(box.top),
          },
        }
    }
    if (!request?.resize) displayed.current = request
    const key = JSON.stringify(request)
    if (key !== last.current) {
      last.current = key
      revision.current++
      if (request?.surface) request.revision = revision.current
      else delete canvas.current.dataset.surface
      window.studio.stage(session, request)
    }
  }
  useLayoutEffect(() => {
    if (!session) return
    const resize = (surface.current = new NativeResize(canvas.current!, sync))
    prepareResize.current = (resume) => {
      if (displayed.current && !displayed.current.surface) return resize.start(displayed.current, resume)
      resume()
      return () => {}
    }
    let active = true,
      painted = -1
    const paint = async (value: Extract<StageStatus, { kind: "ready" }>) => {
      const seq = value.revision!
      const image = new Image()
      image.src = "data:image/jpeg;base64," + value.jpeg
      try {
        await image.decode()
      } catch {
        return
      }
      if (
        !active ||
        seq <= painted ||
        displayed.current?.state.sceneId !== value.sceneId ||
        displayed.current.state.mode !== value.mode ||
        !displayed.current?.surface ||
        !canvas.current ||
        (seq !== revision.current && !latest.current?.playing)
      )
        return
      painted = seq
      canvas.current.getContext("2d")!.drawImage(image, 0, 0, 1920, 1080)
      canvas.current.dataset.surface = String(seq)
      mark(seq)
    }
    const off = window.studio.onStage((target, value) => {
      if (target !== session) return
      if (value.kind === "resize") return void resize.receive(value)
      if (value.kind === "ready") {
        resize.restored()
        if (value.jpeg) {
          void paint(value)
          report({ ...value, jpeg: undefined })
          return
        }
      }
      report(value)
      if (value.kind === "failed" || value.kind === "missing") selectSketch(true)
    })
    const size = new ResizeObserver(sync)
    size.observe(canvas.current!)
    size.observe(canvas.current!.closest(".viewer")!)
    const checkDialogs = () => {
      const open = !!document.querySelector("dialog[open],.paletteBackdrop")
      if (covered.current === open) return
      covered.current = open
      sync()
    }
    checkDialogs()
    const overlay = new MutationObserver(checkDialogs)
    overlay.observe(document.querySelector("main")!, {
      childList: true,
      subtree: true,
      attributes: true,
      attributeFilter: ["open"],
    })
    window.addEventListener("resize", sync)
    return () => {
      active = false
      prepareResize.current = null
      surface.current = null
      resize.cancel()
      size.disconnect()
      overlay.disconnect()
      off()
      window.removeEventListener("resize", sync)
      window.studio.stage(session, null)
    }
  }, [session])
  useLayoutEffect(sync)
  useLayoutEffect(() => {
    if (!monitor || playing || !enabled || modal) return
    const timer = setInterval(() => {
      const f = displayed.current
      if (f && !f.surface && !canvas.current?.dataset.resizing && !canvas.current?.dataset.preparing)
        window.studio.stage(session!, f)
    }, 600)
    return () => clearInterval(timer)
  }, [monitor, session, playing, enabled, modal])
  async function capture() {
    if (!session || !displayed.current || saving) return
    const f = displayed.current
    tools.pause()
    if (f.state.playing) tools.seek(f.state.time)
    save(true)
    notify("")
    try {
      const paused = { ...f, state: { ...f.state, playing: false } }
      if (await window.studio.capture(session, paused)) notify(msg("stageSaved"))
    } catch (e) {
      notify(String(e))
    } finally {
      save(false)
    }
  }
  function change(patch: Partial<StageOptions>) {
    const next = { ...options, ...patch }
    set(next)
    try {
      localStorage.setItem("studio:stage", JSON.stringify(next))
    } catch {}
  }
  const failed = status.kind === "failed" || status.kind === "missing"
  const ready =
    enabled &&
    status.kind === "ready" &&
    status.sceneId === frame.sceneId &&
    status.mode === mode &&
    (!needsSurface || (status.revision != null && shown >= 0))
  const label = failed
    ? msg(status.kind === "missing" ? "noEngine" : "stageError")
    : sketch
      ? msg("qualityHint")
      : ready
        ? msg("nativeReady")
        : msg("stageLoading")
  const controls = (
    <div className="stageControls" data-stage={sketch ? "sketch" : ready ? "ready" : "loading"}>
      <select
        id="previewMode"
        aria-label={msg("previewMode")}
        title={label}
        value={sketch ? "sketch" : mode}
        onChange={(e) => {
          const mode = e.target.value
          if (checking) inspect.show("files")
          selectSketch(mode === "sketch")
          if (mode !== "sketch") {
            if (failed) report({ kind: "loading" })
            change({ mode: mode as StageMode })
          }
          e.currentTarget.blur()
        }}
      >
        {labels.map((mode) => (
          <option disabled={!session} key={mode} value={mode}>
            {msg(modes[mode])}
          </option>
        ))}
        <option value="sketch">{msg("sketchMode")}</option>
      </select>
      <button
        id="stageSettings"
        aria-pressed={settings}
        title={msg("stageSettings")}
        onClick={() => expand(!settings)}
      >
        <SlidersHorizontal />
      </button>
    </div>
  )
  const panel = settings ? (
    <div className="stageSettings">
      <span>{label}</span>
      <button title={msg("close")} onClick={() => expand(false)}>
        <X />
      </button>
      {status.kind === "failed" && <small>{status.reason}</small>}
      {enabled && status.kind === "ready" && status.videoError && (
        <small title={status.videoError}>{msg("stageVideoError")}</small>
      )}
      {enabled && mode !== "show" && (
        <>
          <label>
            {msg("stageSpeed")}
            <input
              type="range"
              min="1"
              max="20"
              value={options.speed}
              onChange={(e) => change({ speed: +e.target.value })}
            />
            {(options.speed / 10).toFixed(1)}×
          </label>
          <label>
            {msg("stageDim")}
            <input
              type="range"
              min="0"
              max="100"
              value={options.dim}
              onChange={(e) => change({ dim: +e.target.value })}
            />
            {options.dim}%
          </label>
          <button
            id="stageMirror"
            aria-pressed={options.mirror}
            onClick={() => change({ mirror: !options.mirror })}
          >
            {msg("stageMirror")}
          </button>
          {(["notes", "lines", "effects"] as const).map((key) => (
            <button
              key={key}
              id={"layer-" + key}
              aria-pressed={options[key]}
              onClick={() => change({ [key]: !options[key] })}
            >
              {msg(({ notes: "stageNotes", lines: "stageLines", effects: "stageEffects" } as const)[key])}
            </button>
          ))}
          <button id="stageHud" aria-pressed={options.hud} onClick={() => change({ hud: !options.hud })}>
            HUD
          </button>
        </>
      )}
      {enabled && (
        <>
          <button
            id="layer-background"
            aria-pressed={options.background}
            onClick={() => change({ background: !options.background })}
          >
            {msg("stageBackground")}
          </button>
          <button id="stageReset" onClick={() => change({ ...defaults, mode: options.mode })}>
            {msg("stageReset")}
          </button>
        </>
      )}
      <div className="stageActions">
        {camera.controls}
        <StageSteps
          {...tools}
          time={frame.time}
          jump={(t) => {
            tools.pause()
            tools.seek(t)
          }}
        />
        {enabled && (
          <>
            <button id="stageMonitor" aria-pressed={monitor} onClick={() => watch(!monitor)}>
              {msg("stageStats")}
            </button>
            <button
              id="stageCapture"
              disabled={!ready || saving}
              title={msg("stageCapture")}
              onClick={capture}
            >
              <Camera /> PNG
            </button>
          </>
        )}
      </div>
      {(message || saving) && <small role="status">{saving ? msg("stageSaving") : message}</small>}
    </div>
  ) : null
  const metrics = enabled && monitor && status.kind === "ready" && status.metrics
  const stats = metrics ? (
    <div id="stageMetrics" title={msg("stageStatsHint")}>
      {metrics.fps} FPS · {metrics.ms.toFixed(1)} ms · {metrics.objects} {msg("stageObjects")} ·{" "}
      {msg("stageTexture")} {(metrics.bytes / 1048576).toFixed(1)} MiB
    </div>
  ) : null
  const canPick =
    !enabled ||
    (ready &&
      status.kind === "ready" &&
      displayed.current?.picking === inspect.picking &&
      shown === revision.current &&
      status.revision === shown &&
      JSON.stringify(displayed.current?.state) === JSON.stringify(latest.current))
  return {
    masks: enabled && status.kind === "ready" ? status.masks : undefined,
    enabled,
    ready,
    controls,
    panel,
    label,
    camera,
    stats,
    canPick,
    notice: failed
      ? label
      : enabled && status.kind === "ready" && status.videoError
        ? msg("stageVideoError")
        : "",
  }
}
