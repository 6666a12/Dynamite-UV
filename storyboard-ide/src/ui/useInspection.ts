import { instances } from "./sourceReview"
import { useLayout } from "./Layout"
import { useEffect, useLayoutEffect, useMemo, useState } from "react"
import type { Frame, View, Drawing } from "../contract"
import { type Project } from "./preview"
import type { Author } from "./useAuthor"
import { belongs, visibleItems } from "./picking"

export type Snapshot = Pick<View, "sceneId" | "scene" | "keyframes"> & { applied: Author["applied"] }
type Options = {
  project: Project
  frame: Frame
  author: Author
  snapshot: Snapshot
  visible: boolean
  pause: () => void
  seek: (time: number) => void
  playing: boolean
}
export type Location = { file: string; line: number; column: number }

export function useInspection({ project, frame, author, snapshot, visible, pause, seek, playing }: Options) {
  const { scene: nodes, sceneId, applied } = snapshot
  const valid = frame.sceneId === sceneId
  const { professional, change } = useLayout()
  const tab = professional.tree ?? "files"
  const switchTab = (tree: string) => change({ tree }, "professional")
  const [picking, arm] = useState(false)
  const [selected, select] = useState(-1)
  const [hover, preview] = useState<Drawing>()
  const [hidden, hide] = useState(new Set<number>())
  const [solo, isolate] = useState(-1)
  const [jump, locate] = useState<Location>()
  const inspecting = visible && valid && tab !== "files"
  const ready = visible && valid && !author.building
  const items = useMemo(
    () => (inspecting ? visibleItems(nodes, frame.items, hidden, solo) : frame.items),
    [inspecting, nodes, frame, hidden, solo],
  )
  const index = valid ? (hover?.node ?? selected) : -1
  const node = nodes[index]
  const draws = useMemo(
    () => (inspecting && node ? items.filter((i) => belongs(nodes, i.node, index)) : []),
    [inspecting, node, items, nodes, index],
  )
  const lines = applied?.lines
  const sourceIndex = useMemo(() => instances(nodes, lines), [nodes, lines])
  const csCurrent =
    applied?.kind === "cs" && author.cs === applied.source && author.file?.root === applied.root
  const documentId = applied?.documentId ?? "uvsb"
  const scriptCurrent =
    applied?.kind === "cs"
      ? author.generated?.source === applied.output
      : author.sourceFor(documentId) === (applied?.source ?? project.song.source)
  const line = node && lines?.[node.line]
  function go(file: string, line: number, column = 1) {
    author.select(file)
    locate({ file, line, column })
  }
  function source(n: number, script = false) {
    const target = nodes[n]
    const cs = lines?.[target.line]
    if (!script && cs && csCurrent) go("cs", cs)
    else if (scriptCurrent) go(applied?.kind === "cs" ? "output" : documentId, target.line, target.column)
  }
  function stop() {
    arm(false)
    preview(undefined)
  }
  function show(mode: string) {
    if (mode === "files") stop()
    switchTab(mode)
  }
  function toggle() {
    if (picking) {
      stop()
      return
    }
    if (!ready || !nodes.length) return
    pause()
    switchTab("scene")
    arm(true)
  }
  function choose(n: number, picked = false) {
    stop()
    select(n)
    if (picked) source(n)
  }
  function reveal(n: number) {
    const target = nodes[n]
    if (target.from < target.until) {
      pause()
      seek(target.from)
    }
  }
  function reset() {
    hide(new Set())
    isolate(-1)
  }
  function toggleHidden(n: number) {
    const next = new Set(hidden)
    if (next.has(n)) next.delete(n)
    else next.add(n)
    hide(next)
  }
  useLayoutEffect(() => {
    stop()
    select(-1)
    reset()
  }, [sceneId, frame.compare])
  useLayoutEffect(() => {
    if (!ready || playing) stop()
  }, [ready, playing])
  useLayoutEffect(() => {
    preview(undefined)
  }, [frame])
  useEffect(() => {
    if (!visible) return
    function key(e: KeyboardEvent) {
      if (e.isComposing) return
      if (e.ctrlKey && e.shiftKey && e.code === "KeyC") {
        e.preventDefault()
        if (!e.repeat) toggle()
      } else if (e.key === "Escape" && picking) stop()
    }
    window.addEventListener("keydown", key, true)
    window.addEventListener("blur", stop)
    return () => {
      window.removeEventListener("keydown", key, true)
      window.removeEventListener("blur", stop)
    }
  })
  return {
    instances: sourceIndex,
    applied,
    tab,
    show,
    ready,
    valid,
    inspecting,
    picking,
    toggle,
    stop,
    selected,
    index,
    node,
    choose,
    reveal,
    hover,
    preview,
    hidden,
    toggleHidden,
    solo,
    isolate,
    reset,
    items,
    draws,
    nodes,
    lines,
    line,
    source,
    csCurrent,
    scriptCurrent,
    generated: applied?.kind === "cs",
    sceneId,
    go,
    jump,
    locate,
  }
}
export type Inspection = ReturnType<typeof useInspection>
