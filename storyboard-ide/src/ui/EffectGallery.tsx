import { useState, useLayoutEffect, useRef } from "react"
import { X, Plus } from "lucide-react"
import type { EditorView } from "@codemirror/view"
import { snippet, closeCompletion } from "@codemirror/autocomplete"
import { msg } from "../i18n"
import type { Span } from "./ranges"
import { contextStack } from "./uvsbCompletion"
import { buildEffect, effects, type Effect } from "./effects"

export function EffectGallery({
  editor,
  images,
  span,
  close,
  project,
}: {
  editor: EditorView
  project: import("./preview").Project
  images: string[]
  span: Span | null
  close: () => void
}) {
  const ref = useRef<HTMLDialogElement>(null)
  const [kind, choose] = useState<Effect>("effectPulse")
  const [image, pick] = useState(images[0])
  const [origin] = useState(() => ({
    doc: editor.state.doc,
    pos: editor.state.selection.main.head,
    empty: editor.state.selection.main.empty,
  }))
  const { doc, pos } = origin
  const line = doc.lineAt(pos)
  const here =
    origin.empty &&
    line.number > 1 &&
    !line.text.trim() &&
    !contextStack(doc.sliceString(0, line.from)).length
  const at = here ? line.from : doc.length
  const fx = buildEffect(kind, doc.toString(), span, image)
  const insert = () => {
    if (editor.state.readOnly || fx.error || editor.state.doc !== doc || !editor.dom.isConnected) return
    const prefix = here ? "" : doc.length ? "\n\n" : "storyboard 0\n"
    snippet(prefix + fx.template)(editor, null, at, here ? line.to : at)
    close()
  }
  useLayoutEffect(() => {
    const el = ref.current!
    closeCompletion(editor)
    el.showModal()
    return () => {
      el.close()
      if (editor.dom.isConnected) editor.focus()
    }
  }, [])
  return (
    <dialog
      className="gallery"
      ref={ref}
      onCancel={close}
      aria-label={msg("effectGallery")}
      onKeyDown={(e) => e.stopPropagation()}
    >
      <div className="reviewHead">
        <strong>{msg("effectGallery")}</strong>
        <span>{msg("effectExample")}</span>
        <span className="spacer" />
        <button title={msg("close")} onClick={close}>
          <X />
        </button>
      </div>
      <div className="galleryBody">
        <div className="swatches">
          {effects.map((k) => (
            <button key={k} data-effect={k} aria-pressed={kind === k} onClick={() => choose(k)}>
              <span className={"sample " + k}>
                {k === "effectFade" && image ? <img src={project.images.get(image)?.src} alt="" /> : <i />}
              </span>
              {msg(k)}
            </button>
          ))}
        </div>
        <div className="effectDetails">
          <b>{msg(span ? "effectTime" : "effectDefault")}</b>
          <code>
            {fx.clock} · {fx.active}
          </code>
          {kind === "effectFade" && images.length > 0 && (
            <select aria-label={msg("effectAsset")} value={image} onChange={(e) => pick(e.target.value)}>
              {images.map((v) => (
                <option key={v}>{v}</option>
              ))}
            </select>
          )}
          {fx.error ? (
            <p className="warn">{fx.error}</p>
          ) : (
            <pre aria-label={msg("effectCode")}>{fx.code}</pre>
          )}
        </div>
      </div>
      <footer>
        <span>{msg("effectTab")}</span>
        <span className="spacer" />
        <button id="insertEffect" disabled={!!fx.error} onClick={insert}>
          <Plus />
          {msg(here ? "effectHere" : "effectEnd")}
        </button>
      </footer>
    </dialog>
  )
}
