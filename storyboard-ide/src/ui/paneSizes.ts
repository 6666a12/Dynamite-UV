export type Pane = "files" | "editor" | "notes" | "timeline" | "problems" | "properties"
export type Preferences = Partial<Record<Pane, number>> & {
  sidebar?: boolean
  notebook?: "notes" | "info"
  tree?: string
  panel?: string
}
export function preferences(raw: unknown): Preferences {
  if (!raw || typeof raw !== "object") return {}
  const p = raw as Preferences
  const valid: Preferences = {}
  for (const k of ["files", "editor", "notes", "timeline", "problems", "properties"] as const) {
    const v = p[k]
    if (typeof v === "number" && v > 0 && v < (k === "editor" ? 1 : 16384)) valid[k] = v
  }
  if (typeof p.sidebar === "boolean") valid.sidebar = p.sidebar
  if (p.notebook === "info" || p.notebook === "notes") valid.notebook = p.notebook
  if (p.tree && ["files", "code", "scene"].includes(p.tree)) valid.tree = p.tree
  if (p.panel !== undefined && ["", "problems", "output", "outline"].includes(p.panel)) valid.panel = p.panel
  return valid
}

export const clamp = (value: number, min: number, max: number) => Math.min(Math.max(value, min), max)
function range(value: number, min: number, max: number) {
  max = Math.max(min, max)
  return { min, max, value: clamp(Math.round(value), min, max) }
}
// The center shares the space left by both sidebars. Only the editor is stored as a ratio.
export function dimensions(width: number, height: number, pro: boolean, sidebar: boolean, p: Preferences) {
  const centerMin = pro ? 324 + 306 : 570
  const available = width - centerMin
  const notes = range(p.notes ?? clamp(width * 0.24, 284, 420), 222, available - (pro ? 166 : 0))
  const files = range(p.files ?? clamp(width * 0.14, 182, 260), 166, available - (sidebar ? notes.value : 0))
  if (pro) notes.max = available - files.value
  const center = width - (pro ? files.value : 0) - (sidebar ? notes.value : 0)
  const editor = range(center * (p.editor ?? (sidebar ? 0.55 : 0.47)), 324, center - 306)
  const timeline = range(p.timeline ?? clamp(height * 0.18, 127, 205), 96, height - 71 - 365)
  const content = height - 71 - timeline.value
  const problems = range(p.problems ?? clamp(height * 0.12, 80, 185), 64, content - 240)
  const properties = range(p.properties ?? clamp(height * 0.16, 124, 180), 90, content - 265)
  return { files, editor, notes, timeline, problems, properties, center }
}
