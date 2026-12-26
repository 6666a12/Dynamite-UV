import { createContext, useContext, useEffect, useState, useRef, type CSSProperties } from "react"
import { msg } from "../i18n"
import { clamp, dimensions, preferences, type Pane, type Preferences } from "./paneSizes"

const key = "studio:layout:1"
function load() {
  try {
    const value = JSON.parse(localStorage.getItem(key) || "{}")
    return {
      pro: value.pro === true,
      professional: preferences(value.professional),
      normal: preferences(value.normal),
    }
  } catch {
    return { pro: false, professional: {}, normal: {} }
  }
}

export function useWorkspaceLayout(focus: boolean, report: (error: string) => void) {
  const prepareResize = useRef<((ready: () => void) => () => void) | null>(null)
  const [saved, save] = useState(load)
  const [draft, preview] = useState<Partial<Record<Pane, number>>>({})
  const [[width, height], resize] = useState([innerWidth, innerHeight])
  useEffect(() => {
    function update() {
      resize([innerWidth, innerHeight])
    }
    window.addEventListener("resize", update)
    return () => window.removeEventListener("resize", update)
  }, [])
  useEffect(() => {
    try {
      localStorage.setItem(key, JSON.stringify(saved))
    } catch {
      report(msg("storageFull"))
    }
  }, [saved])
  const { pro, professional } = saved
  const mode = pro ? "professional" : "normal"
  const prefs: Preferences = saved[mode]
  const sidebar = prefs.sidebar ?? !pro
  const sizes = dimensions(width, height, pro && !focus, sidebar && !focus, { ...prefs, ...draft })
  const style = Object.fromEntries(
    (["files", "editor", "notes", "timeline", "problems", "properties"] as const).map((k) => [
      "--" + k,
      sizes[k].value + "px",
    ]),
  ) as CSSProperties
  function change(patch: Preferences, target: "normal" | "professional" = mode) {
    save((s) => ({ ...s, [target]: { ...s[target], ...patch } }))
  }
  function reset() {
    preview({})
    save((s) => ({ ...s, [mode]: {} }))
  }
  function switchMode(pro: boolean) {
    preview({})
    save((s) => ({ ...s, pro }))
  }
  return {
    pro,
    switchMode,
    prefs,
    professional: professional as Preferences,
    change,
    sidebar,
    reset,
    style,
    sizes,
    prepareResize,
    preview,
  }
}

type LayoutState = ReturnType<typeof useWorkspaceLayout>
export const Layout = createContext<LayoutState>(null!)
export const useLayout = () => useContext(Layout)

export function Splitter({ pane }: { pane: Pane }) {
  const { sizes, change, preview, pro, prepareResize } = useLayout()
  const vertical = pane === "files" || pane === "editor" || pane === "notes"
  const sign = pane === "files" || pane === "editor" ? 1 : -1
  const { min, max, value } = sizes[pane]
  const drag = useRef<{
    id?: number
    reset?: boolean
    start: number
    value: number
    handle: HTMLDivElement
    next?: number
    ready: boolean
    released?: boolean
    restore?: () => void
  } | null>(null)
  function size(px: number) {
    const n = clamp(px, min, max)
    return pane === "editor" ? n / sizes.center : n
  }
  function begin(handle: HTMLDivElement, start = 0, id?: number) {
    drag.current = { id, handle, start, value, ready: true }
    const d = drag.current
    if (pane !== "problems" && prepareResize.current) {
      d.ready = false
      d.restore = prepareResize.current(() => {
        if (drag.current !== d) return
        d.ready = true
        if (d.released) end()
        else if (d.next !== undefined) preview({ [pane]: d.next })
      })
    }
    return d
  }
  function end(cancel = false) {
    const d = drag.current
    if (!d) return
    if (d.id !== undefined && d.handle.hasPointerCapture(d.id)) d.handle.releasePointerCapture(d.id)
    if (!cancel && !d.ready && (d.next !== undefined || d.reset)) {
      d.released = true
      return
    }
    drag.current = null
    if (!cancel && (d.next !== undefined || d.reset)) change({ [pane]: d.next })
    preview({})
    d.restore?.()
  }
  useEffect(() => {
    function stop() {
      end()
    }
    function escape(e: KeyboardEvent) {
      if (e.key === "Escape" && drag.current) {
        e.preventDefault()
        e.stopImmediatePropagation()
        end(true)
      }
    }
    window.addEventListener("blur", stop)
    window.addEventListener("resize", stop)
    window.addEventListener("keydown", escape, true)
    return () => {
      window.removeEventListener("blur", stop)
      window.removeEventListener("resize", stop)
      window.removeEventListener("keydown", escape, true)
      if (drag.current) end(true)
    }
  }, [pro])
  return (
    <div
      data-pane={pane}
      role="separator"
      tabIndex={0}
      aria-label={msg(pane)}
      aria-orientation={vertical ? "vertical" : "horizontal"}
      aria-valuemin={min}
      aria-valuemax={max}
      aria-valuenow={value}
      title={msg("resizePane", { name: msg(pane) })}
      className={"splitter " + (vertical ? "vertical" : "horizontal")}
      onPointerDown={(e) => {
        if (e.button !== 0 || !e.isPrimary || drag.current?.id !== undefined) return
        if (drag.current) end()
        e.preventDefault()
        e.currentTarget.setPointerCapture(e.pointerId)
        begin(e.currentTarget, vertical ? e.clientX : e.clientY, e.pointerId)
      }}
      onPointerMove={(e) => {
        const d = drag.current
        if (!d || d.released || d.id !== e.pointerId) return
        const delta = (vertical ? e.clientX : e.clientY) - d.start
        const next = delta === 0 ? undefined : size(d.value + sign * delta)
        if (next === d.next) return
        d.next = next
        if (d.ready) preview(d.next === undefined ? {} : { [pane]: d.next })
      }}
      onPointerUp={(e) => {
        if (drag.current?.id === e.pointerId) end()
      }}
      onLostPointerCapture={(e) => {
        if (drag.current?.id === e.pointerId) end()
      }}
      onPointerCancel={(e) => {
        if (drag.current?.id === e.pointerId) end(true)
      }}
      onDoubleClick={(e) => {
        if (drag.current?.id !== undefined) return
        const d = drag.current ?? begin(e.currentTarget)
        d.next = undefined
        d.reset = true
        end()
      }}
      onBlur={() => {
        if (drag.current?.id === undefined) end()
      }}
      onKeyUp={(e) => {
        if (
          drag.current?.id === undefined &&
          ["Home", "End", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight"].includes(e.key)
        )
          end()
      }}
      onKeyDown={(e) => {
        const dir = vertical ? ["ArrowLeft", "ArrowRight"] : ["ArrowUp", "ArrowDown"]
        if (!dir.includes(e.key) && e.key !== "Home" && e.key !== "End") return
        e.preventDefault()
        e.stopPropagation()
        if (drag.current?.id !== undefined || drag.current?.reset) return
        const d = drag.current ?? begin(e.currentTarget)
        d.released = false
        const next =
          e.key === "Home"
            ? min
            : e.key === "End"
              ? max
              : d.value + (dir[0] === e.key ? -1 : 1) * sign * (e.shiftKey ? 32 : 8)
        d.value = clamp(next, min, max)
        d.next = size(d.value)
        if (e.key === "Home" || e.key === "End") end()
        else if (d.ready) preview({ [pane]: d.next })
      }}
    />
  )
}
