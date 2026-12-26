import {
  autocompletion,
  closeBrackets,
  closeBracketsKeymap,
  completionKeymap,
  type Completion,
} from "@codemirror/autocomplete"
import { StreamLanguage } from "@codemirror/language"
import { csharp } from "@codemirror/legacy-modes/mode/clike"
import { hoverTooltip, keymap, EditorView } from "@codemirror/view"
import type { EditorState } from "@codemirror/state"
import type { Problem } from "../contract"

export function markers(state: EditorState, problems: Problem[]) {
  return problems
    .filter((p) => p.line > 0 && p.line <= state.doc.lines)
    .map((p) => {
      const line = state.doc.line(p.line)
      const from = Math.min(line.to, line.from + Math.max(0, p.column - 1))
      return {
        from,
        to: Math.min(state.doc.length, from + Math.max(1, p.length)),
        severity: p.severity,
        message: p.code + " · " + p.message,
      }
    })
}

async function symbol(state: EditorState, pos: number) {
  const word = state.wordAt(pos)
  if (!word) return
  const info = (await window.studio.language({
    method: "symbol",
    source: state.doc.toString(),
    position: word.from,
  })) as { signature: string | null; offset: number | null }
  return { ...info, ...word }
}

export const roslyn = [
  StreamLanguage.define(csharp),
  closeBrackets(),
  autocompletion({
    override: [
      async (ctx) => {
        const prefix = ctx.matchBefore(/[\p{L}\d_]+/u)
        const from = prefix?.from ?? ctx.pos
        if (!ctx.explicit && !prefix && !ctx.matchBefore(/\.$/)) return null
        const options = (await window.studio.language({
          method: "complete",
          source: ctx.state.doc.toString(),
          position: from,
        })) as Completion[]
        return ctx.aborted ? null : { from, options, validFor: /^[\p{L}\d_]*$/u }
      },
    ],
  }),
  hoverTooltip(async (view, pos) => {
    const doc = view.state.doc
    const s = await symbol(view.state, pos)
    if (!s?.signature || doc !== view.state.doc) return null
    return {
      pos: s.from,
      end: s.to,
      create() {
        const dom = document.createElement("div")
        dom.className = "signature"
        dom.textContent = s.signature!
        return { dom }
      },
    }
  }),
  keymap.of([
    ...closeBracketsKeymap,
    ...completionKeymap,
    {
      key: "F12",
      run(view) {
        const state = view.state
        void symbol(state, state.selection.main.head)
          .then((s) => {
            if (
              s?.offset == null ||
              view.state.doc !== state.doc ||
              !view.dom.contains(view.dom.ownerDocument.activeElement) ||
              view.state.selection.main.head !== state.selection.main.head
            )
              return
            view.dispatch({
              selection: { anchor: s.offset },
              effects: EditorView.scrollIntoView(s.offset, { y: "center" }),
            })
          })
          .catch(console.error)
        return true
      },
    },
  ]),
]
