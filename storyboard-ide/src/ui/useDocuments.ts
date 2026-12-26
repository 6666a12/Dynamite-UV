import { useEffect, useState, useRef } from "react"
import type { Song } from "../contract"
import { byName } from "./treeOrder"

type Script = { id: string; name: string; source: string }
type Tabs = { opened: string[]; selected: string; script: string }
export const blank = 'storyboard 0\nbackdrop mode="replace" color="#152031"\n'

function read(key: string) {
  try {
    return JSON.parse(localStorage.getItem(key) ?? "null")
  } catch {
    return null
  }
}
function loadScripts(key: string): Script[] {
  const rows = read(key + ":scripts")
  if (!Array.isArray(rows)) return []
  return rows.filter(
    (s) =>
      s &&
      typeof s.id === "string" &&
      s.id.startsWith("draft:") &&
      typeof s.source === "string" &&
      typeof s.name === "string",
  )
}
function restore(key: string, song: Song, scripts: Script[]): Tabs {
  const saved = read(key + ":tabs")
  const initial = ["uvsb", "chart", "cs"]
  if (!Array.isArray(saved?.opened))
    return {
      opened: initial,
      selected: !song.file && song.status === "Invalid" ? "chart" : "uvsb",
      script: "uvsb",
    }
  // Generated output only exists for the current session.
  const valid = new Set([...initial, "@audio", ...Object.keys(song.images), ...scripts.map((s) => s.id)])
  const opened = Array.from(new Set<string>(saved.opened)).filter((id) => valid.has(id))
  const selected = opened.includes(saved.selected) ? saved.selected : (opened.at(-1) ?? "")
  return { opened, selected, script: scripts.some((s) => s.id === selected) ? selected : "uvsb" }
}
function activate(t: Tabs, id: string): Tabs {
  return { ...t, selected: id, script: id === "uvsb" || id.startsWith("draft:") ? id : t.script }
}
export function useDocuments(song: Song, key: string, store: (slot: string, value: string | null) => void) {
  const [scripts, setScripts] = useState(() => loadScripts(key))
  const [tabs, update] = useState(() => restore(key, song, scripts))
  const { selected, opened, script } = tabs
  const current = scripts.find((s) => s.id === script)
  useEffect(() => {
    store(":tabs", JSON.stringify({ opened, selected }))
  }, [opened, selected])
  function open(id: string, focus = true) {
    update((t) => {
      const next = t.opened.includes(id) ? t : { ...t, opened: [...t.opened, id] }
      return focus || !next.selected ? activate(next, id) : next
    })
  }
  function close(id: string) {
    update((t) => {
      const index = t.opened.indexOf(id)
      if (index < 0) return t
      const opened = t.opened.filter((v) => v !== id)
      const next = { ...t, opened }
      return t.selected === id ? activate(next, opened[index] ?? opened.at(-1) ?? "") : next
    })
  }
  const previous = useRef(scripts)
  useEffect(() => {
    if (previous.current === scripts) return
    previous.current = scripts
    store(":scripts", JSON.stringify(scripts))
  }, [scripts])
  function create(name: string) {
    const id = "draft:" + crypto.randomUUID()
    setScripts((prev) => [...prev, { id, name, source: blank }].sort((a, b) => byName(a.name, b.name)))
    open(id)
  }
  function editScript(script: string, source: string | null) {
    if (source !== null) setScripts((prev) => prev.map((s) => (s.id === script ? { ...s, source } : s)))
    else {
      setScripts((prev) => prev.filter((s) => s.id !== script))
      close(script)
      update((t) => (t.script === script ? { ...t, script: "uvsb" } : t))
    }
  }
  return { scripts, script, current, selected, opened, open, close, create, editScript }
}
