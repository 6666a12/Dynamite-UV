import { useState, useMemo } from "react"
import { msg } from "../i18n"
import { mergeNotes, validateNotes } from "../notes"
import type { AuthorFile, NotebookNote } from "../contract"

type Store = (slot: string, value: string | null) => void
const scopeFor = (file?: AuthorFile) => (file ? ":project:" + file.root : "")
function local(key: string): NotebookNote[] {
  try {
    const rows = JSON.parse(localStorage.getItem(key + ":notes") ?? "[]")
    return validateNotes(
      rows.map((n: NotebookNote) => ({
        ...n,
        id: n.id ?? crypto.randomUUID(),
        author: n.author ?? "",
        updatedAt: n.updatedAt ?? 0,
      })),
    )
  } catch {
    return []
  }
}
export function useNotebook(
  key: string,
  file: AuthorFile | undefined,
  store: Store,
  report: (message: string) => void,
) {
  const [editing, revise] = useState<{ id: string; text: string }>()
  const [conflictBase, protect] = useState<NotebookNote[]>()
  const [notes, set] = useState(() => local(key))
  const [signature, sign] = useState(() => localStorage.getItem("studio:author") ?? "")
  function setSignature(name: string) {
    sign(name)
    try {
      localStorage.setItem("studio:author", name)
    } catch {
      report(msg("storageFull"))
    }
  }
  const scope = scopeFor(file)
  function saveNotes(next: NotebookNote[]) {
    try {
      validateNotes(next)
    } catch (e) {
      report(String(e))
      return false
    }
    set(next)
    store(scope + ":notes", JSON.stringify(file ? { base: conflictBase ?? file.notes, edits: next } : next))
    return true
  }
  function load(next: AuthorFile, open: boolean) {
    const slot = scopeFor(next) + ":notes"
    const pending = localStorage.getItem(key + slot)
    let rows = next.notes
    protect(undefined)
    if (!open) store(slot, null)
    else if (pending) {
      try {
        const saved = JSON.parse(pending)
        const base = validateNotes(saved.base),
          edits = validateNotes(saved.edits)
        try {
          const recovered = mergeNotes(base, edits, next.notes)
          if (JSON.stringify(recovered) !== JSON.stringify(rows) && window.confirm(msg("recoverNotes")))
            rows = recovered
        } catch {
          // A restored conflicting draft must never use the current disk version as its merge base.
          if (window.confirm(msg("recoverConflict"))) {
            protect(base)
            rows = edits
          }
        }
      } catch (e) {
        report(String(e))
      }
    }
    set(rows)
  }
  const changed = useMemo(() => !!file && JSON.stringify(file.notes) !== JSON.stringify(notes), [file, notes])
  return {
    conflict: !!conflictBase,
    editing,
    revise,
    notes,
    signature,
    setSignature,
    load,
    saveNotes,
    scope,
    changed,
  }
}
