import type { NotebookNote } from "./contract"
import { msg } from "./i18n"

export function validateNotes(rows: unknown): NotebookNote[] {
  if (!Array.isArray(rows) || rows.length > 5000) throw Error(msg("invalidNotes"))
  const ids = new Set<string>()
  const time = (n: number) => Number.isFinite(n) && n >= 0
  const point = (p: NonNullable<NotebookNote["span"]>["from"]) =>
    p && time(p.time) && (p.bar === undefined || typeof p.bar === "string")
  for (const n of rows) {
    if (
      !n ||
      typeof n.id !== "string" ||
      !n.id ||
      n.id.length > 100 ||
      ids.has(n.id) ||
      typeof n.text !== "string" ||
      !n.text.trim() ||
      n.text.length > 12000 ||
      typeof n.author !== "string" ||
      n.author.length > 80 ||
      (n.editedBy !== undefined && (typeof n.editedBy !== "string" || n.editedBy.length > 80)) ||
      !time(n.time) ||
      !time(n.updatedAt) ||
      n.updatedAt > 8640000000000000 ||
      (n.span !== undefined &&
        (!n.span ||
          !point(n.span.from) ||
          !point(n.span.until) ||
          n.time !== n.span.from.time ||
          n.span.until.time <= n.time))
    )
      throw Error(msg("invalidNotes"))
    ids.add(n.id)
  }
  return rows
}

// Replay only local edits against the base the writer actually saw. Never resurrect a remote deletion.
export function mergeNotes(base: NotebookNote[], local: NotebookNote[], disk: NotebookNote[]) {
  const map = (rows: NotebookNote[]) => new Map(rows.map((n) => [n.id, n]))
  const original = map(base),
    edits = map(local),
    result = map(disk)
  const same = (a?: NotebookNote, b?: NotebookNote) => JSON.stringify(a) === JSON.stringify(b)
  for (const id of new Set([...original.keys(), ...edits.keys()])) {
    const old = original.get(id),
      next = edits.get(id),
      other = result.get(id)
    if (same(old, next) || same(next, other)) continue
    if (!same(old, other)) throw Error(msg("noteConflict"))
    if (next) result.set(id, next)
    else result.delete(id)
  }
  return [...result.values()]
}
