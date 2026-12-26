import { useEffect, useRef, useState, useMemo, type ReactNode } from "react"
import { ChevronLeft, ChevronRight, ZoomIn, ZoomOut } from "lucide-react"
import { msg } from "../i18n"
import { timeLabel } from "./preview"

const home = { x: 0, y: 0, k: 1 }
const clamp = (v: number, k: number) => Math.max((1 - k) / 2, Math.min((k - 1) / 2, v))
export function useCamera() {
  const [view, set] = useState(home)
  const [guides, show] = useState(false)
  const fit = () => set(home)
  function zoom(factor: number, x = 0, y = 0) {
    set((old) => {
      const k = Math.max(1, Math.min(6, old.k * factor))
      const translate = (p: number, c: number) => clamp(c - ((c - p) * k) / old.k, k)
      return { k, x: translate(old.x, x), y: translate(old.y, y) }
    })
  }
  const controls = (
    <div className="stageGroup" title={msg("stageZoom")}>
      <button id="zoomOut" disabled={view.k <= 1} onClick={() => zoom(0.8)}>
        <ZoomOut />
      </button>
      <button id="stageFit" title={msg("stageFit")} onClick={fit}>
        {Math.round(view.k * 100)}%
      </button>
      <button id="zoomIn" disabled={view.k >= 6} onClick={() => zoom(1.25)}>
        <ZoomIn />
      </button>
      <button id="stageGuides" aria-pressed={guides} onClick={() => show(!guides)}>
        {msg("stageGuides")}
      </button>
    </div>
  )
  return { view, zoom, set, fit, guides, controls }
}

export function StageViewport({
  camera,
  picking,
  children,
}: {
  camera: ReturnType<typeof useCamera>
  picking: boolean
  children: ReactNode
}) {
  const { view, zoom, fit, set, guides } = camera
  const { x, y, k } = view
  const drag = useRef<{ id: number; x: number; y: number } | null>(null)
  useEffect(() => {
    function end() {
      drag.current = null
    }
    window.addEventListener("blur", end)
    return () => window.removeEventListener("blur", end)
  }, [])
  return (
    <div
      className="stageViewport"
      style={{ cursor: k > 1 && !picking ? "grab" : undefined }}
      onWheel={(e) => {
        const r = e.currentTarget.getBoundingClientRect()
        zoom(
          Math.exp(-Math.sign(e.deltaY) * 0.18),
          (e.clientX - r.left) / r.width - 0.5,
          (e.clientY - r.top) / r.height - 0.5,
        )
      }}
      onDoubleClick={() => {
        if (!picking) fit()
      }}
      onPointerDown={(e) => {
        if (k <= 1 || drag.current || (e.button !== 1 && (e.button !== 0 || picking))) return
        e.preventDefault()
        e.currentTarget.setPointerCapture(e.pointerId)
        drag.current = { id: e.pointerId, x: e.clientX, y: e.clientY }
      }}
      onPointerMove={(e) => {
        const d = drag.current
        if (!d || d.id !== e.pointerId) return
        const r = e.currentTarget.getBoundingClientRect()
        const dx = (e.clientX - d.x) / r.width,
          dy = (e.clientY - d.y) / r.height
        d.x = e.clientX
        d.y = e.clientY
        set((v) => ({ ...v, x: clamp(v.x + dx, v.k), y: clamp(v.y + dy, v.k) }))
      }}
      onLostPointerCapture={() => {
        drag.current = null
      }}
    >
      <div
        className="stageTransform"
        style={{
          transform: k === 1 ? "none" : "translate(" + x * 100 + "%," + y * 100 + "%) scale(" + k + ")",
        }}
      >
        {children}
        {guides && (
          <svg className="stageGuides" viewBox="0 0 1920 1080" fill="none" strokeWidth={2.5 / k}>
            <path
              fill="#70d4ff20"
              d="M0 0H1920V72H0Z M0 72H184V901H0Z M1736 72H1920V901H1736Z M0 901H1920V1080H0Z"
            />
            <path stroke="#ffd492" d="M0 72H1920 M184 72V901 M1736 72V901 M0 901H1920" />
            <path stroke="#a4ebff" strokeDasharray="14 10" d="M960 0V1080 M0 540H1920 M96 54H1824V1026H96Z" />
            <circle cx="960" cy="540" r="19" stroke="#a4ebff" />
            <g fill="#ccedff" fontSize="26">
              <text x="207" y="47">
                HUD
              </text>
              <text x="205" y="884">
                L
              </text>
              <text x="1672" y="884">
                R
              </text>
              <text x="974" y="938">
                C
              </text>
            </g>
          </svg>
        )}
      </div>
    </div>
  )
}

export function StageSteps({
  notes,
  keys,
  time,
  end,
  jump,
}: {
  notes: number[]
  keys: number[]
  time: number
  end: number
  jump: (t: number) => void
}) {
  const sorted = useMemo(() => [...new Set(notes)].sort((a, b) => a - b), [notes])
  function step(list: number[], forward: boolean, note: boolean) {
    let lo = 0,
      hi = list.length
    while (lo < hi) {
      const mid = (lo + hi) >>> 1
      if (forward ? list[mid] <= time + 1e-7 : list[mid] < time - 1e-7) lo = mid + 1
      else hi = mid
    }
    const target = list[forward ? lo : lo - 1]
    const valid = target >= 0 && target <= end
    const id = note ? (forward ? "nextNote" : "prevNote") : forward ? "nextKey" : "prevKey"
    return (
      <button
        id={id}
        disabled={!valid}
        title={msg(id) + (valid ? " · " + timeLabel(target) : "")}
        onClick={() => jump(target)}
      >
        {forward ? <ChevronRight /> : <ChevronLeft />}
      </button>
    )
  }
  return (
    <>
      {[true, false].map((n) => {
        const list = n ? sorted : keys
        return (
          <div className="stageGroup" key={String(n)}>
            {step(list, false, n)}
            {msg(n ? "stageNotes" : "stageKey")}
            {step(list, true, n)}
          </div>
        )
      })}
    </>
  )
}
