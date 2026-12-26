import { byName, sceneTree } from "./treeOrder"
import { msg } from "../i18n"
import { useLayoutEffect, useMemo, useRef, useState } from "react"
import {
  ChevronDown,
  ChevronRight,
  Circle,
  Box,
  Eye,
  EyeOff,
  Focus,
  LocateFixed,
  Search,
  X,
} from "lucide-react"
import type { Analysis } from "../contract"
import { applyTransform, outlinePath, timeLabel, type Project } from "./preview"
import type { Inspection } from "./useInspection"
import { pick } from "./picking"

export function PickLayer({
  s,
  project,
  masks,
}: {
  s: Inspection
  project: Project
  masks?: Record<number, string>
}) {
  const canvas = useRef<HTMLCanvasElement>(null)
  const worlds = useMemo(
    () =>
      new Map(
        Object.entries(masks ?? {}).map(([index, encoded]) => [
          Number(index),
          new DataView(Uint8Array.from(atob(encoded), (c) => c.charCodeAt(0)).buffer),
        ]),
      ),
    [masks],
  )
  const pixel = useMemo(() => {
    const c = document.createElement("canvas")
    c.width = c.height = 1
    return c.getContext("2d", { willReadFrequently: true })!
  }, [])
  const last = useRef<
    { x: number; y: number; items: typeof s.items; target: ReturnType<typeof pick> } | undefined
  >(undefined)
  const [pos, set] = useState({ x: 0, y: 0 })
  useLayoutEffect(() => {
    const ctx = canvas.current!.getContext("2d")!
    ctx.clearRect(0, 0, 1920, 1080)
    for (const item of s.hover ? [s.hover] : s.picking ? [] : s.draws) {
      ctx.save()
      applyTransform(ctx, item)
      outlinePath(ctx, item)
      ctx.fillStyle = "#68c9f125"
      ctx.fill()
      ctx.strokeStyle = "#8bdeff"
      ctx.resetTransform()
      ctx.lineWidth = 3
      ctx.stroke()
      ctx.restore()
    }
  }, [s.draws, s.hover, s.picking])
  function resolve(e: React.PointerEvent<HTMLCanvasElement>) {
    const r = e.currentTarget.getBoundingClientRect()
    const x = ((e.clientX - r.left) / r.width) * 1920,
      y = ((e.clientY - r.top) / r.height) * 1080
    const cached = last.current
    if (cached && cached.x === x && cached.y === y && cached.items === s.items) return cached.target
    const target = pick(s.items, project, x, y, pixel, worlds)
    last.current = { x, y, items: s.items, target }
    set({ x: (x * e.currentTarget.clientWidth) / 1920, y: (y * e.currentTarget.clientHeight) / 1080 })
    return target
  }
  return (
    <div className="pickLayer">
      <canvas
        ref={canvas}
        id="pickLayer"
        width={1920}
        height={1080}
        className={s.picking ? "armed" : ""}
        onPointerMove={(e) => s.preview(resolve(e))}
        onPointerLeave={() => s.preview(undefined)}
        onPointerDown={(e) => {
          if (!s.picking || e.button !== 0) return
          const target = resolve(e)
          if (target) s.choose(target.node, true)
        }}
      />
      {s.hover && s.node && (
        <div
          className="pickTag"
          style={{ left: "clamp(2px, " + (pos.x + 12) + "px, 100% - 186px)", top: Math.max(0, pos.y - 33) }}
        >
          {s.node.id} · {s.node.kind}
        </div>
      )}
    </div>
  )
}

function format(v: number) {
  return Number(v.toFixed(2))
}
export function Inspector({ s }: { s: Inspection }) {
  const { node: n, index, draws } = s
  const d = s.hover ?? draws[0]
  const m = d?.matrix
  const center =
    d && m
      ? [m[4] + (m[0] * d.width + m[2] * d.height) / 2, m[5] + (m[1] * d.width + m[3] * d.height) / 2]
      : null
  const filtered = s.hidden.size > 0 || s.solo >= 0
  return (
    <div className="inspector">
      <div className="inspectTools">
        <strong>{s.picking ? msg("picking") : (n?.id ?? msg("properties"))}</strong>
        <span>{n?.kind}</span>
        <span className="spacer" />
        {filtered && <button onClick={s.reset}>{msg("showAll")}</button>}
        {n && !s.picking && (
          <>
            <button
              id="locateTime"
              disabled={n.until <= n.from}
              title={msg("goStart")}
              onClick={() => s.reveal(index)}
            >
              <LocateFixed />
              {msg("start")}
            </button>
            <button
              id="hideNode"
              title={s.hidden.has(index) ? msg("showObject") : msg("hideObject")}
              aria-pressed={s.hidden.has(index)}
              onClick={() => s.toggleHidden(index)}
            >
              {s.hidden.has(index) ? <EyeOff /> : <Eye />}
            </button>
            <button
              id="soloNode"
              title={msg("solo")}
              aria-pressed={s.solo === index}
              onClick={() => s.isolate(s.solo === index ? -1 : index)}
            >
              <Focus />
            </button>
          </>
        )}
        <button title={msg("exitInspector")} onClick={() => s.show("files")}>
          <X />
        </button>
      </div>
      {!n ? (
        <p>{s.picking ? msg("pickHelp") : msg("inspectHelp")}</p>
      ) : (
        <>
          <div className="readouts">
            <span>
              {msg("time")}{" "}
              <b>
                {timeLabel(n.from)} – {timeLabel(n.until)}
              </b>
              {n.repeats > 1 ? " · " + msg("repeats", { count: n.repeats }) : ""}
            </span>
            <span>
              {msg("order")} <b>{n.order}</b> {n.asset ?? n.fragment}
            </span>
            {d && center && n.kind !== "Group" && n.kind !== "Clip" ? (
              <>
                <span>
                  {msg("center")} <b>{center.map(format).join(", ")}</b>
                </span>
                <span>
                  {msg("size")}{" "}
                  <b>
                    {format(d.width)} × {format(d.height)}
                  </b>
                </span>
                <span>
                  {msg("opacity")} <b>{format(d.opacity * 100)}%</b>
                </span>
                <span>
                  {msg("tint")} <i style={{ background: "rgb(" + d.rgb.join(",") + ")" }} />
                  <b>#{d.rgb.map((c) => c.toString(16).padStart(2, "0")).join("")}</b>{" "}
                  {d.add ? msg("additive") : ""}
                </span>
              </>
            ) : (
              <span>{draws.length ? msg("drawing", { count: draws.length }) : msg("notDrawn")}</span>
            )}
            {n.kind === "Emitter" && d && (
              <span>
                {draws.length} {msg("particles")}
              </span>
            )}
            {n.tracks.length > 0 && (
              <span className="tracks">
                {msg("tracks")} <b>{n.tracks.map((t) => t.name + " × " + t.keys).join("　")}</b>
              </span>
            )}
          </div>
          <div className="sources">
            {s.generated && s.line && (
              <button id="goCS" disabled={!s.csCurrent} onClick={() => s.source(index)}>
                Generator.cs · {s.line}
              </button>
            )}
            <button id="goUV" disabled={!s.scriptCurrent} onClick={() => s.source(index, true)}>
              {s.generated ? msg("generated") : "UVSB"} · {n.line}
            </button>
            {((s.generated && !s.csCurrent) || !s.scriptCurrent) && (
              <span className="warn">{msg("sourceMismatch")}</span>
            )}
          </div>
        </>
      )}
    </div>
  )
}

export function Structure({
  s,
  outline,
  cursor,
}: {
  s: Inspection
  outline: Analysis["outline"]
  cursor: number
}) {
  const [query, search] = useState("")
  const [folded, fold] = useState(new Set<number>())
  const tree = useRef<HTMLDivElement>(null)
  const needle = query.trim().toLowerCase()
  const code = s.tab === "code"
  const scene = useMemo(() => sceneTree(s.nodes), [s.nodes])
  const links = useMemo(() => {
    const result = new Map<number, number[]>()
    if (!s.lines || !s.csCurrent) return result
    const methods = outline
      .map((symbol, i) => ({ symbol, i }))
      .filter((m) => m.symbol.kind === "Method")
      .reverse()
    for (const [line, indices] of s.instances) {
      const owner = methods.find(({ symbol }) => symbol.line <= line && symbol.end >= line)
      if (!owner) continue
      if (!result.has(owner.i)) result.set(owner.i, [])
      for (const i of indices) result.get(owner.i)!.push(i)
    }
    for (const group of result.values()) group.sort((a, b) => byName(s.nodes[a].id, s.nodes[b].id))
    return result
  }, [s.lines, s.csCurrent, s.nodes, outline, s.instances])
  const active = outline.findLastIndex((x) => x.line <= cursor && x.end >= cursor)
  const drawn = new Set(s.items.map((item) => item.node))
  function toggle(i: number) {
    const next = new Set(folded)
    if (next.has(i)) next.delete(i)
    else next.add(i)
    fold(next)
  }
  useLayoutEffect(() => {
    fold(new Set())
    search("")
  }, [s.tab, s.sceneId])
  useLayoutEffect(() => {
    if (s.selected < 0 || code) return
    search("")
    fold((prev) => {
      const next = new Set(prev)
      for (let i = s.nodes[s.selected]?.parent; i >= 0; i = s.nodes[i].parent) next.delete(i)
      return next
    })
  }, [s.selected, s.sceneId])
  useLayoutEffect(() => {
    tree.current
      ?.querySelector(code ? ".symbol.active" : ".nodeRow.current")
      ?.scrollIntoView({ block: "nearest" })
  }, [s.selected, code, active, query, folded])
  function arrow(i: number) {
    return (
      <button
        className="twist"
        title={folded.has(i) ? msg("expand") : msg("collapse")}
        onClick={() => toggle(i)}
      >
        {folded.has(i) ? <ChevronRight /> : <ChevronDown />}
      </button>
    )
  }
  function row(i: number, depth: number) {
    const n = s.nodes[i]
    const branch = !code && scene.children.has(i)
    return (
      <div
        key={"n" + i}
        className={"nodeRow " + (s.index === i ? "current" : "")}
        style={{ paddingLeft: 5 + depth * 13 }}
      >
        {branch ? arrow(i) : <span className="twist" />}
        <button
          data-node={n.id}
          title={n.id + " · " + n.kind + " · " + timeLabel(n.from)}
          onClick={() => s.choose(i)}
          onDoubleClick={() => s.reveal(i)}
        >
          {s.hidden.has(i) ? <EyeOff /> : drawn.has(i) ? <Circle className="live" /> : <Box />}
          <span>{n.id}</span>
        </button>
      </div>
    )
  }
  const output: React.ReactNode[] = []
  if (code) {
    let skip = Infinity
    outline.forEach((symbol, i) => {
      if (!needle && symbol.depth > skip) return
      skip = Infinity
      const children = links.get(i) ?? []
      const matches = symbol.name.toLowerCase().includes(needle)
      const found = matches ? children : children.filter((n) => s.nodes[n].id.toLowerCase().includes(needle))
      if (!matches && !found.length) return
      const has = children.length || outline[i + 1]?.depth > symbol.depth
      output.push(
        <div
          key={"s" + i}
          className={"symbol " + (active === i ? "active" : "")}
          style={{ paddingLeft: 5 + symbol.depth * 12 }}
        >
          {has ? arrow(i) : <span className="twist" />}
          <button title={symbol.name} onClick={() => s.go("cs", symbol.line)}>
            <span>{symbol.name.split("(")[0]}</span>
            {children.length > 0 && <small>{children.length}</small>}
          </button>
        </div>,
      )
      if (!needle && folded.has(i)) skip = symbol.depth
      else for (const n of found) output.push(row(n, symbol.depth + 1))
    })
  } else {
    const depths: number[] = []
    const closed = new Set<number>()
    scene.rows.forEach((i) => {
      const n = s.nodes[i]
      depths[i] = n.parent < 0 ? 0 : depths[n.parent] + 1
      if (!needle && (closed.has(n.parent) || folded.has(n.parent))) {
        closed.add(i)
        return
      }
      if (![n.id, n.kind, n.asset, n.fragment].join(" ").toLowerCase().includes(needle)) return
      output.push(row(i, needle ? 0 : depths[i]))
    })
  }
  return (
    <>
      <div className="treeSearch">
        <Search />
        <input
          aria-label={msg("searchStructure")}
          placeholder={code ? msg("findSymbol") : msg("findObject") + s.nodes.length}
          value={query}
          onChange={(e) => search(e.target.value)}
        />
      </div>
      {s.generated && !s.csCurrent && <p className="treeInfo warn">{msg("linksPaused")}</p>}
      {s.solo >= 0 && (
        <p className="treeInfo">
          {msg("soloLabel")} {s.nodes[s.solo]?.id}
        </p>
      )}
      <div className="treeScroll" ref={tree}>
        {output.length ? (
          output
        ) : (
          <p className="treeInfo">{needle ? msg("noResults") : code ? msg("noSymbols") : msg("noObjects")}</p>
        )}
      </div>
    </>
  )
}
