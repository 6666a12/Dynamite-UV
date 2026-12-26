import { effectRange } from "./effects"
import { msg, locale } from "../i18n"
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react"
import { Copy, Check, ZoomIn, ZoomOut, Scan, X, Repeat, LocateFixed } from "lucide-react"
import type { View } from "../contract"
import { clamp, resolveRange, viewport, type Gesture, type Span, type Point } from "./ranges"
import { timeLabel, type Project } from "./preview"

export type Note = import("../contract").NotebookNote
type Props = {
  project: Project
  view: View
  time: number
  notes: Note[]
  seek: (time: number) => void
  pause: () => void
  span: Span | null
  select: (span: Span | null) => void
  padded: boolean
  pad: () => void
  audition: () => void
  loop: boolean
  rate: number
  speed: (rate: number) => void
}

const label = (p: Point) => p.bar ?? timeLabel(p.time)
const percentage = (ratio: number) => ratio * 100 + "%"

export function Timeline({
  project,
  view,
  time,
  notes,
  seek,
  pause,
  span,
  select,
  pad,
  padded,
  audition,
  loop,
  rate,
  speed,
}: Props) {
  const { beats, end } = view
  const ruler = useRef<HTMLCanvasElement>(null)
  const rail = useRef<HTMLDivElement>(null)
  const drag = useRef<(Gesture & { pointer: number }) | null>(null)
  const z = useRef(false)
  const [bars, showBars] = useState(false)
  const [windowed, pan] = useState({ left: 0, width: Infinity })
  const { left, width } = viewport(windowed.left, windowed.width, end)
  const ratio = (t: number) => (t - left) / width
  const position = (t: number) => percentage(ratio(t))
  const [copied, copyState] = useState("")
  const [free, unsnap] = useState(false)
  const [invalid, reject] = useState(false)
  const exact = span?.from.bar != null && span.until.bar != null
  const text = useMemo(() => (span ? effectRange(span).active : ""), [span])

  function zoom(factor: number, pivot = clamp(ratio(time), 0, 1)) {
    if (drag.current) return
    const next = clamp(width * factor, Math.min(0.25, end), end)
    pan(viewport(left + pivot * (width - next), next, end))
  }

  function release() {
    const active = drag.current
    drag.current = null
    if (active && rail.current?.hasPointerCapture(active.pointer))
      rail.current.releasePointerCapture(active.pointer)
    reject(false)
  }
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (
        e.code === "KeyZ" &&
        !e.ctrlKey &&
        !e.metaKey &&
        !e.isComposing &&
        !(e.target as HTMLElement)?.closest?.("textarea,input:not([type=range]),[contenteditable=true]")
      ) {
        z.current = true
        unsnap(true)
      }
      if (e.key === "Escape" && drag.current) {
        e.stopImmediatePropagation()
        select(drag.current.initial)
        release()
      }
    }
    const up = (e: KeyboardEvent) => {
      if (e.code === "KeyZ") {
        z.current = false
        unsnap(false)
      }
    }
    const blur = () => {
      z.current = false
      unsnap(false)
      release()
    }
    window.addEventListener("keydown", key, true)
    window.addEventListener("keyup", up)
    window.addEventListener("blur", blur)
    return () => {
      window.removeEventListener("keydown", key, true)
      window.removeEventListener("keyup", up)
      window.removeEventListener("blur", blur)
    }
  }, [select])

  const toTime = (clientX: number) => {
    const rect = rail.current!.getBoundingClientRect()
    return left + width * clamp((clientX - rect.left) / rect.width, 0, 1)
  }

  useLayoutEffect(() => {
    const canvas = ruler.current!
    const draw = () => {
      const { clientWidth: w, clientHeight: h } = canvas
      if (!w || !h) return
      canvas.width = w * devicePixelRatio
      canvas.height = h * devicePixelRatio
      const ctx = canvas.getContext("2d")!
      ctx.scale(devicePixelRatio, devicePixelRatio)
      ctx.font = "11px Consolas,monospace"
      const x = (t: number) => Math.round(((t - left) * w) / width)
      const bottom = h - 12,
        mid = (28 + bottom) / 2
      const audioEnd = x(project.song.duration)
      if (audioEnd < w) {
        ctx.fillStyle = "#26222b"
        ctx.fillRect(Math.max(0, audioEnd), 27, w, bottom - 27)
        ctx.fillStyle = "#a798b4"
        ctx.fillText(msg("tail"), Math.max(0, audioEnd) + 6, mid)
      }
      let lastLabel = -100,
        lastBeat = -10
      for (const tick of beats) {
        const px = x(tick.time)
        if (px < 0 || px > w) continue
        const whole = tick.beat % 4 === 0
        if (!whole && px - lastBeat < 5) continue
        lastBeat = px
        ctx.fillStyle = whole ? "#647381" : "#384452"
        ctx.fillRect(px, whole ? 15 : 20, 1, whole ? 10 : 5)
        if (whole) {
          ctx.fillStyle = "#28313b"
          ctx.fillRect(px, 26, 1, h - 26)
        }
        if (bars && whole && px - lastLabel > 46) {
          ctx.fillStyle = "#98acbd"
          ctx.fillText(tick.bar, px + 2, 12)
          lastLabel = px
        }
      }
      if (!bars || !beats.length) {
        const step =
          [0.02, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600].find(
            (s) => (s * w) / width >= 86,
          ) ?? width / 10
        ctx.fillStyle = "#93a1b1"
        for (let i = Math.ceil(left / step); i * step < left + width; i++) {
          const t = i * step
          ctx.fillText(timeLabel(t).slice(0, step >= 1 ? 5 : 9), x(t) + 2, 12)
        }
      }
      const length = project.peaks.length / project.song.duration
      ctx.fillStyle = "#648b9f"
      for (let px = 0; px < Math.min(w, audioEnd); px += 2) {
        const a = Math.floor((left + (px / w) * width) * length),
          b = Math.ceil((left + ((px + 2) / w) * width) * length)
        let peak = 0
        for (let i = a; i < Math.min(b, project.peaks.length); i++) peak = Math.max(peak, project.peaks[i])
        const scale = peak * (bottom - 28)
        ctx.fillRect(px, mid - scale / 2, 1.5, Math.max(1, scale))
      }
      ctx.fillStyle = "#687887"
      for (const t of project.song.notes) ctx.fillRect(x(t), h - 5, 2.5, 4)
    }
    const observer = new ResizeObserver(draw)
    observer.observe(canvas)
    draw()
    return () => observer.disconnect()
  }, [project, beats, width, left, bars, locale])

  return (
    <div className="timeline">
      <div className="timelineTools">
        <button title={msg("toggleScale")} disabled={!beats.length} onClick={() => showBars(!bars)}>
          {bars ? msg("bar") : msg("time")}
        </button>
        <select
          aria-label={msg("speed")}
          value={rate}
          onChange={(e) => speed(+e.target.value)}
          title={msg("speed")}
        >
          {[0.5, 0.75, 1, 1.25, 1.5].map((v) => (
            <option key={v} value={v}>
              {v}×
            </option>
          ))}
        </select>
        {span ? (
          <>
            <button onClick={() => seek(span.from.time)} title={timeLabel(span.from.time)}>
              {label(span.from)}
            </button>
            <span>—</span>
            <button onClick={() => seek(span.until.time)} title={timeLabel(span.until.time)}>
              {label(span.until)}
            </button>
            <span>{exact ? msg("bar") : msg("recording")}</span>
            <button
              className="copyRange"
              title={msg("copy") + text}
              disabled={!exact && Math.round(span.from.time * 1000) >= Math.round(span.until.time * 1000)}
              onClick={async () => {
                try {
                  await navigator.clipboard.writeText(text)
                  copyState(text)
                  setTimeout(() => copyState(""), 1400)
                } catch {
                  copyState("failed")
                }
              }}
            >
              {copied === text ? <Check /> : copied === "failed" ? msg("copyFailed") : <Copy />}
            </button>
            <button id="listen" onClick={audition} aria-pressed={loop}>
              <Repeat />
              {msg("audition")}
            </button>
            <button aria-pressed={padded} disabled={!beats.length} onClick={pad} title={msg("padHint")}>
              {msg("pad")}
            </button>
            <button title={msg("clearRange")} id="clearRange" onClick={() => select(null)}>
              <X />
            </button>
          </>
        ) : (
          <span className="hint">{msg("timelineHint")}</span>
        )}
        {invalid ? <span className="rangeError">{msg("tooShort")}</span> : free && <span>{msg("free")}</span>}
        <span className="spacer" />
        <button title={msg("playhead")} onClick={() => pan(viewport(time - width / 2, width, end))}>
          <LocateFixed />
        </button>
        <button title={msg("zoomOut")} onClick={() => zoom(2)}>
          <ZoomOut />
        </button>
        <button title={msg("zoomIn")} onClick={() => zoom(0.5)}>
          <ZoomIn />
        </button>
        <button title={msg("fit")} onClick={() => pan({ left: 0, width: Infinity })}>
          <Scan />
        </button>
      </div>
      <div
        className="ruler"
        onWheel={(e) => {
          if (drag.current) return
          const rect = rail.current!.getBoundingClientRect()
          if (e.shiftKey || Math.abs(e.deltaX) > Math.abs(e.deltaY))
            pan(viewport(left + (width * (e.deltaX || e.deltaY)) / rect.width, width, end))
          else zoom(e.deltaY > 0 ? 1.3 : 1 / 1.3, clamp((e.clientX - rect.left) / rect.width, 0, 1))
        }}
      >
        <canvas ref={ruler} />
        <div className="played" style={{ width: percentage(clamp(ratio(time), 0, 1)) }} />
        {span && (
          <div
            className="band"
            style={{
              left: position(span.from.time),
              width: percentage((span.until.time - span.from.time) / width),
            }}
          />
        )}
        <i className="head" style={{ left: time === left + width ? "calc(100% - 1px)" : position(time) }} />
        <input
          aria-label={msg("position")}
          type="range"
          min={left}
          max={left + width}
          step="any"
          value={clamp(time, left, left + width)}
          onChange={(e) => seek(+e.target.value)}
        />
        <div
          className="rail"
          ref={rail}
          title={msg("rangeHint")}
          onDoubleClick={() => {
            pause()
            select({ from: { time: 0 }, until: { time: end } })
          }}
          onPointerDown={(e) => {
            if (e.button !== 0 || drag.current) return
            const mode = ((e.target as HTMLElement).dataset.mode ?? "new") as Gesture["mode"]
            e.currentTarget.setPointerCapture(e.pointerId)
            drag.current = { mode, initial: span, origin: toTime(e.clientX), pointer: e.pointerId }
            pause()
          }}
          onPointerMove={(e) => {
            const active = drag.current
            if (!active || e.pointerId !== active.pointer) return
            const result = resolveRange(active, toTime(e.clientX), beats, end, z.current)
            reject(!result)
            if (result) select(result)
          }}
          onLostPointerCapture={(e) => {
            if (e.pointerId === drag.current?.pointer) release()
          }}
          onPointerCancel={release}
          onPointerUp={(e) => {
            if (e.pointerId === drag.current?.pointer) release()
          }}
        >
          {span && (
            <div
              className="region"
              data-mode="move"
              style={{
                left: position(span.from.time),
                width: percentage((span.until.time - span.from.time) / width),
              }}
            >
              <i data-mode="left" />
              <i data-mode="right" />
            </div>
          )}
        </div>
        {notes.map(
          (n) =>
            n.time <= end && (
              <button
                key={n.id}
                className="marker"
                style={{ left: position(n.time) }}
                title={(n.author || msg("anonymous")) + " · " + n.text}
                onClick={() => seek(n.time)}
              />
            ),
        )}
      </div>
    </div>
  )
}
