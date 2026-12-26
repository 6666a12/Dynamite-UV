import { Decoration, WidgetType, EditorView, GutterMarker, gutter } from "@codemirror/view"
import type { Text } from "@codemirror/state"
import { msg } from "../i18n"
import type { Changes } from "./sourceReview"

class Lens extends WidgetType {
  constructor(
    readonly label: string,
    readonly open: () => void,
  ) {
    super()
  }
  toDOM() {
    const el = document.createElement("button")
    el.className = "instanceLens"
    el.textContent = this.label
    el.onmousedown = (e) => e.preventDefault()
    el.onclick = this.open
    return el
  }
}
class Marker extends GutterMarker {
  constructor(
    readonly kind: Changes[number]["kind"],
    readonly open: () => void,
  ) {
    super()
  }
  toDOM() {
    const el = document.createElement("button")
    el.className = "changeMarker " + this.kind
    el.title = msg(this.kind) + " · " + msg("diffPick")
    el.onmousedown = (e) => e.preventDefault()
    el.onclick = this.open
    return el
  }
}
export type Review = {
  groups?: Map<number, number[]>
  diff?: Changes
  inspect: (line: number) => void
  compare: (index: number) => void
}
export function reviewMarkers(doc: Text, review: Review) {
  const widgets: import("@codemirror/state").Range<Decoration>[] = []
  for (const [line, ids] of review.groups ?? []) {
    if (line < 1 || line > doc.lines) continue
    widgets.push(
      Decoration.widget({
        block: true,
        side: -1,
        widget: new Lens(msg("instancesAtLine", { count: ids.length }), () => review.inspect(line)),
      }).range(doc.line(line).from),
    )
  }
  const diff = review.diff ?? []
  return [
    EditorView.decorations.compute(["doc"], (state) =>
      state.doc === doc ? Decoration.set(widgets, true) : Decoration.none,
    ),
    diff.length
      ? gutter({
          class: "changeGutter",
          lineMarker(view, block) {
            if (view.state.doc !== doc) return null
            const num = doc.lineAt(block.from).number
            let lo = 0,
              hi = diff.length
            while (lo < hi) {
              const mid = (lo + hi) >> 1
              if (diff[mid].last < num) lo = mid + 1
              else hi = mid
            }
            const item = diff[lo]
            return item && item.first <= num ? new Marker(item.kind, () => review.compare(lo)) : null
          },
        })
      : [],
  ]
}
