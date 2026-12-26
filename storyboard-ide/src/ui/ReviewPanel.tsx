import { useEffect, useState, useRef, useMemo } from "react"
import { X, LocateFixed, Focus, FileCode2, ChevronUp, ChevronDown } from "lucide-react"
import { msg, locale } from "../i18n"
import type { Inspection } from "./useInspection"
import type { Span } from "./ranges"
import { timeLabel } from "./preview"
import { changes, type Changes } from "./sourceReview"
import type { Author } from "./useAuthor"
import type { Review } from "./reviewMarkers"

type Panel = { kind: "instances" | "diff"; index: number; file: string; scene: number }
export function useSourceReview(a: Author, s: Inspection, pack: string, visible: boolean) {
  const [open, set] = useState<Panel>()
  const file = a.selected,
    scene = s.sceneId,
    applied = s.applied
  let base: string | undefined
  if (visible && s.valid) {
    if (!applied && file === "uvsb" && pack) base = pack
    else if (applied?.kind === "cs" && file === "cs" && applied.root === a.file?.root) base = applied.source
    else if (applied?.kind === "uvsb" && applied.documentId === file) base = applied.source
  }
  const source = base === undefined ? undefined : file === "cs" ? a.cs : a.sourceFor(file)
  // Coalesce keystrokes on long scripts. Stale marks cannot point into the new document.
  const [settled, settle] = useState(source)
  const large = base !== undefined && source !== undefined && base.length + source.length > 120000
  useEffect(() => {
    if (!large) return
    const timer = setTimeout(() => settle(source), 180)
    return () => clearTimeout(timer)
  }, [large, source])
  const ready = !large || source === settled
  const diff = useMemo(
    () => (ready && base !== undefined && source !== undefined ? changes(base, source) : undefined),
    [base, source, ready],
  )
  const groups = visible && file === "cs" && s.valid && s.csCurrent ? s.instances : undefined
  const review = useMemo<Review>(
    () => ({
      groups,
      diff,
      inspect: (index) => set({ kind: "instances", index, file, scene }),
      compare: (index) => set({ kind: "diff", index, file, scene }),
    }),
    [groups, diff, file, scene, locale],
  )
  const available =
    open &&
    open.file === file &&
    open.scene === scene &&
    visible &&
    (open.kind === "diff" ? !!diff?.length : !!groups?.has(open.index))
  useEffect(() => {
    if (!available && open) set(undefined)
  }, [available, open])
  return { panel: available ? open : undefined, review, close: () => set(undefined) }
}

export function Instances({
  s,
  span,
  line,
  close,
}: {
  s: Inspection
  span: Span | null
  line: number
  close: () => void
}) {
  const [query, filter] = useState("")
  const [mode, setMode] = useState("allTimes")
  const [limit, more] = useState(60)
  const drawn = new Set(s.items.map((d) => d.node))
  const term = query.trim().toLowerCase()
  const ids = s.instances.get(line) ?? []
  const rows = ids.filter((i) => {
    const n = s.nodes[i]
    if (mode === "visibleNow" && !drawn.has(i)) return false
    if (
      mode === "range" &&
      span &&
      !(n.until > span.from.time && n.from < span.until.time && n.until > n.from)
    )
      return false
    return !term || (n.id + " " + (s.nodes[n.parent]?.id ?? "")).toLowerCase().includes(term)
  })
  function choose(i: number, seek = false, solo = false) {
    s.show("scene")
    s.choose(i)
    if (solo) s.isolate(s.solo === i ? -1 : i)
    if (seek) s.reveal(i)
  }
  return (
    <div
      className="reviewPanel instances"
      onKeyDown={(e) => {
        if (e.key === "Escape") close()
      }}
    >
      <div className="reviewHead">
        <strong title={msg("instanceList")}>Generator.cs · {line}</strong>
        <span>
          {rows.length}/{ids.length}
        </span>
        <input
          aria-label={msg("instanceFind")}
          placeholder={msg("instanceFind")}
          value={query}
          onChange={(e) => filter(e.target.value)}
        />
        <select
          aria-label={msg("instanceList")}
          title={msg("instanceRange")}
          value={mode === "range" && !span ? "allTimes" : mode}
          onChange={(e) => setMode(e.target.value)}
        >
          <option value="allTimes">{msg("allTimes")}</option>
          <option value="visibleNow">{msg("visibleNow")}</option>
          <option value="range" disabled={!span}>
            {msg("filterObjectsByRange")}
          </option>
        </select>
        <button title={msg("close")} onClick={close}>
          <X />
        </button>
      </div>
      <div className="reviewScroll">
        {!rows.length && <p>{msg("noInstances")}</p>}
        {rows.slice(0, limit).map((i) => {
          const n = s.nodes[i]
          const label = (n.parent >= 0 ? s.nodes[n.parent].id + " / " : "") + n.id
          return (
            <div key={i} className={"instance" + (s.selected === i ? " current" : "")}>
              <button
                title={msg("instanceFocus") + " · " + label}
                data-instance={n.id}
                onClick={() => choose(i)}
              >
                <span className={drawn.has(i) ? "cyan" : ""}>{drawn.has(i) ? "●" : "○"}</span>
                <strong>{label}</strong>
                <span>
                  {timeLabel(n.from)} – {timeLabel(n.until)}
                </span>
              </button>
              <button
                className="revealInstance"
                title={msg("goStart")}
                disabled={n.until <= n.from}
                onClick={() => choose(i, true)}
              >
                <LocateFixed />
              </button>
              <button
                title={msg("instanceSolo")}
                aria-pressed={s.solo === i}
                onClick={() => choose(i, true, true)}
              >
                <Focus />
              </button>
              <button
                title={msg("instanceSource")}
                disabled={!s.scriptCurrent}
                onClick={() => s.source(i, true)}
              >
                <FileCode2 />
              </button>
            </div>
          )
        })}
        {rows.length > limit && <button onClick={() => more(limit + 60)}>{msg("viewMore")}</button>}
      </div>
    </div>
  )
}

export function Difference({
  diff,
  index,
  change,
  close,
  version,
  go,
}: {
  diff: Changes
  index: number
  change: (i: number) => void
  close: () => void
  version: string
  go: (line: number) => void
}) {
  const i = Math.min(index, diff.length - 1)
  const item = diff[i]
  const area = useRef<HTMLDivElement>(null)
  useEffect(() => {
    area.current?.scrollTo(0, 0)
  }, [i])
  return (
    <div className="reviewPanel difference">
      <div className="reviewHead">
        <strong title={version}>
          {version} → {msg("diffDraft")}
        </strong>
        <span>
          {i + 1}/{diff.length}
        </span>
        <button title={msg("previous")} onClick={() => change((i + diff.length - 1) % diff.length)}>
          <ChevronUp />
        </button>
        <button title={msg("next")} onClick={() => change((i + 1) % diff.length)}>
          <ChevronDown />
        </button>
        <button className="cyan" title={msg("diffLocation")} onClick={() => go(item.first)}>
          {msg("line")}
          {item.first}
        </button>
        <button title={msg("close")} onClick={close}>
          <X />
        </button>
      </div>
      <div ref={area} className="reviewScroll">
        {!item.precise && <p>{msg("diffApprox")}</p>}
        {item.kind !== "diffAdded" && (
          <pre className="before" title={msg("diffBase")}>
            − {item.old.split("\n").join("\n− ")}
          </pre>
        )}
        {item.kind !== "diffRemoved" && (
          <pre className="after" title={msg("diffDraft")}>
            + {item.next.split("\n").join("\n+ ")}
          </pre>
        )}
      </div>
    </div>
  )
}
