import { reviewMarkers, type Review } from "./reviewMarkers"
import { uvsb } from "./uvsbCompletion"
import type { Span } from "./ranges"
import { msg, locale } from "../i18n"
import { lintGutter, setDiagnostics } from "@codemirror/lint"
import { roslyn, markers } from "./language"
import type { Problem } from "../contract"
import { useLayoutEffect, useRef } from "react"
import { EditorState, Compartment } from "@codemirror/state"
import { showDialog, EditorView, lineNumbers, keymap, highlightActiveLine } from "@codemirror/view"
import { defaultKeymap, history, historyKeymap, indentWithTab } from "@codemirror/commands"
import {
  indentUnit,
  indentOnInput,
  indentService,
  foldGutter,
  foldKeymap,
  StreamLanguage,
  bracketMatching,
  syntaxHighlighting,
  HighlightStyle,
} from "@codemirror/language"
import { tags } from "@lezer/highlight"
import { highlightSelectionMatches, search, searchKeymap } from "@codemirror/search"

const translations = () =>
  EditorState.phrases.of({
    Find: msg("find"),
    Replace: msg("replace"),
    next: msg("next"),
    previous: msg("previous"),
    all: msg("all"),
    replace: msg("replace"),
    "replace all": msg("replaceAll"),
    "match case": msg("caseSensitive"),
    "by word": msg("wholeWord"),
    regexp: msg("regex"),
  })
const colors = HighlightStyle.define([
  { tag: tags.keyword, color: "#9fbbf4" },
  { tag: tags.typeName, color: "#8dcccd" },
  { tag: tags.definition(tags.variableName), color: "#b9d6f2" },
  { tag: tags.propertyName, color: "#c1cbd9" },
  { tag: tags.string, color: "#8bd4c6" },
  { tag: tags.number, color: "#deb683" },
  { tag: tags.comment, color: "#8895a4" },
])

const syntax = StreamLanguage.define({
  token(s) {
    if (s.eatSpace()) return null
    if (s.match("//")) {
      s.skipToEnd()
      return "comment"
    }
    if (s.match(/"(?:[^"\\]|\\.)*"/)) return "string"
    if (s.match(/-?\d+(?:\.\d+)?/)) return "number"
    if (s.match(/[a-zA-Z][\w.-]*/)) return s.peek() === "=" ? "propertyName" : "keyword"
    s.next()
    return null
  },
})

// Diagnostics, the status bar and navigation all count columns from one.
function gotoLine(view: EditorView) {
  const { result, close } = showDialog(view, {
    class: "cm-goto-line",
    label: msg("gotoPrompt"),
    input: { type: "text", name: "point" },
    focus: true,
    submitLabel: msg("go"),
  })
  void result.then((form) => {
    if (!view.dom.isConnected) return
    const match = form && /^(\d+)(?::(\d+))?$/.exec(form.querySelector("input")!.value.trim())
    view.dispatch({ effects: close })
    if (!match) return
    const line = view.state.doc.line(Math.max(1, Math.min(view.state.doc.lines, Number(match[1]))))
    const anchor = Math.min(line.to, line.from + Math.max(0, Number(match[2] ?? 1) - 1))
    view.dispatch({ selection: { anchor }, effects: EditorView.scrollIntoView(anchor, { y: "center" }) })
    view.focus()
  })
  return true
}

export function Editor({
  initial,
  review,
  script,
  activeView,
  locked,
  change,
  hidden,
  jump,
  problems,
  cs,
  cursor,
}: {
  review?: Review
  script?: { images: string[]; span: Span | null }
  activeView?: React.RefObject<EditorView | null>
  initial: string
  locked: boolean
  change: (doc: string) => void
  cs?: boolean
  problems?: Problem[]
  cursor?: (position: string, offset: number) => void
  hidden?: boolean
  jump?: { line: number; column: number }
}) {
  const latest = useRef({ change, cursor, script })
  latest.current = { change, cursor, script }
  const parent = useRef<HTMLDivElement>(null)
  const view = useRef<EditorView | null>(null)
  const phrases = useRef(new Compartment())
  const tools = useRef(new Compartment())
  const mode = useRef(new Compartment())
  useLayoutEffect(() => {
    const v = new EditorView({
      parent: parent.current!,
      doc: initial,
      extensions: [
        EditorState.tabSize.of(4),
        indentUnit.of("    "),
        cs ? [roslyn, indentOnInput()] : syntax,
        script ? uvsb(() => latest.current.script!) : [],
        tools.current.of([]),
        indentService.of((context, pos) => {
          if (context.simulatedBreak !== pos) return
          const line = context.state.doc.lineAt(pos)
          const before = line.text.slice(0, pos - line.from).trim()
          const depth = context.lineIndent(line.from, -1)
          if (!before || before.startsWith("//")) return depth
          if (before.endsWith("{") && !before.includes("//")) return depth + context.unit
          if (!cs) return depth
          if (before.startsWith(".") && !before.endsWith(";")) return depth
          // The C# stream mode handles scope exits, call arguments and completed statements.
        }),
        highlightSelectionMatches(),
        foldGutter(),
        lintGutter(),
        syntaxHighlighting(colors),
        lineNumbers(),
        bracketMatching(),
        highlightActiveLine(),
        history(),
        search({ top: true }),
        phrases.current.of(translations()),
        keymap.of([
          { key: "Mod-g", run: gotoLine },
          indentWithTab,
          ...foldKeymap,
          ...searchKeymap,
          ...defaultKeymap,
          ...historyKeymap,
        ]),
        EditorView.theme({}, { dark: true }),
        mode.current.of(EditorState.readOnly.of(locked)),
        EditorView.updateListener.of((update) => {
          if (update.docChanged) latest.current.change(update.state.doc.toString())
          if (update.selectionSet || update.docChanged) {
            const pos = update.state.selection.main.head
            const line = update.state.doc.lineAt(pos)
            latest.current.cursor?.(
              line.number + ":" + (pos - line.from + 1),
              update.state.wordAt(pos)?.from ?? pos,
            )
          }
        }),
      ],
    })
    view.current = v
    return () => v.destroy()
  }, [])
  useLayoutEffect(() => {
    const v = view.current!
    if (activeView && !hidden) activeView.current = v
    return () => {
      if (activeView?.current === v) activeView.current = null
    }
  }, [activeView, hidden])
  useLayoutEffect(() => {
    const v = view.current!
    v.dispatch({ effects: tools.current.reconfigure(review ? reviewMarkers(v.state.doc, review) : []) })
  }, [review])
  useLayoutEffect(() => {
    view.current?.dispatch({ effects: mode.current.reconfigure(EditorState.readOnly.of(locked)) })
  }, [locked])
  useLayoutEffect(() => {
    view.current?.dispatch({ effects: phrases.current.reconfigure(translations()) })
  }, [locale])
  useLayoutEffect(() => {
    const editor = view.current
    if (!jump || !editor || jump.line < 1 || jump.line > editor.state.doc.lines) return
    const line = editor.state.doc.line(jump.line)
    const anchor = Math.min(line.to, line.from + jump.column - 1)
    editor.dispatch({ selection: { anchor }, effects: EditorView.scrollIntoView(anchor, { y: "center" }) })
    editor.focus()
  }, [jump])
  useLayoutEffect(() => {
    const editor = view.current
    if (editor && problems) editor.dispatch(setDiagnostics(editor.state, markers(editor.state, problems)))
  }, [problems])
  return <div className="editor" data-language={cs ? "cs" : "text"} hidden={hidden} ref={parent} />
}
