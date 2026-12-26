import {
  pickedCompletion,
  autocompletion,
  closeBrackets,
  closeBracketsKeymap,
  completionKeymap,
  snippetCompletion,
  type Completion,
  type CompletionContext,
} from "@codemirror/autocomplete"
import { keymap } from "@codemirror/view"
import { msg, type MessageKey } from "../i18n"
import { assets, buildEffect, effects } from "./effects"
import type { Span } from "./ranges"

const easing = [
  "linear",
  "step",
  ...["sine", "quad", "cubic", "quart", "quint", "expo", "circ", "back", "elastic", "bounce"].flatMap((k) =>
    ["-in", "-out", "-in-out"].map((end) => k + end),
  ),
]
const properties: Record<string, MessageKey> = {
  "position.x": "unitPos",
  "position.y": "unitPos",
  "scale.x": "unitScale",
  "scale.y": "unitScale",
  rotation: "unitAngle",
  opacity: "unitOpacity",
  tint: "unitColor",
  visible: "unitFlag",
  "flip-x": "unitFlag",
  "flip-y": "unitFlag",
  blend: "unitBlend",
}
const children = new Map(
  Object.entries({
    track: "key segment",
    "clip-rect": "track",
    sequence: "frame",
    "linear-gradient": "stop",
    path: "key",
    group: "active base track path clip-rect sprite shape group",
    shape: "active base track path linear-gradient",
    sprite: "active base track path sequence",
  }),
)
const parameters: Record<string, string> = {
  asset: "file",
  backdrop: "mode color",
  sprite: "asset clock order",
  shape: "kind width height clock order",
  group: "clock order",
  region: "asset x y width height",
  active: "from until",
  key: "at value ease",
  segment: "from until start-value end-value ease",
  frame: "duration-ms",
  sequence: "mode phase-ms",
  "linear-gradient": "from-x from-y to-x to-y",
  "clip-rect": "x y width height",
  stop: "at color",
}
export function contextStack(text: string) {
  const stack: string[] = []
  let head = ""
  for (const match of text.matchAll(/\/\/[^\n]*|"(?:\\.|[^"\\\n])*"|[{};\n]|[\w.-]+/g)) {
    const word = match[0]
    if (word === "{") {
      stack.push(head)
      head = ""
    } else if (word === "}") {
      stack.pop()
      head = ""
    } else if (word === ";" || word === "\n") head = ""
    else if (!head) head = word
  }
  return stack
}
type Inputs = { images: string[]; span: Span | null }
export function suggest(ctx: CompletionContext, { images, span }: Inputs) {
  const { state, pos } = ctx
  if (state.readOnly) return null
  const line = state.doc.lineAt(pos),
    left = line.text.slice(0, pos - line.from),
    right = line.text.slice(pos - line.from)
  if (left.replace(/"(?:\\.|[^"\\])*"/g, "").includes("//")) return null
  const node = left.trimStart().split(/\s/)[0]
  const field = left.match(/(?:^|\s)([\w-]+)\s*=\s*("?)([^"\s{}]*)$/)
  const property = left.match(/^\s*(?:base|track)\s+("?)([\w.-]*)$/)
  const positional = left.match(/^\s*(?:base\s+"(sampling|blend)"|frame)\s+("?)([\w.-]*)$/)
  if (field || property || positional) {
    const quoted = (field?.[2] ?? property?.[1] ?? positional?.[2]) === '"'
    const prefix = field?.[3] ?? property?.[2] ?? positional?.[3] ?? ""
    const from = pos - prefix.length
    const opts: Completion[] = []
    function offer(label: string, key: MessageKey) {
      const value = JSON.stringify(label)
      opts.push({
        label,
        type: "constant",
        detail: msg(key),
        info: label === "opacity" ? 'base "opacity" 0.8' : undefined,
        apply(view, completion, from, to) {
          if (view.state.readOnly) return
          const current = view.state
          const tail = current.sliceDoc(to, current.doc.lineAt(to).to)
          const rest = quoted ? tail.match(/^[^"\n]*"/)?.[0] : undefined
          const stop = to + (rest ?? tail.match(/^[\w./-]*/)?.[0] ?? "").length
          const start = from - (quoted ? 1 : 0)
          view.dispatch({
            changes: { from: start, to: stop, insert: value },
            selection: { anchor: start + value.length },
            annotations: pickedCompletion.of(completion),
            userEvent: "input.complete",
          })
        },
      })
    }
    if (property) {
      const parent = contextStack(state.sliceDoc(0, line.from)).at(-1)
      if (node === "base" && (parent === "sprite" || parent === "shape")) offer("pivot", "uvPivot")
      if (node === "base" && parent === "sprite") offer("sampling", "uvSampling")
      if (parent === "clip-rect") for (const p of ["x", "y", "width", "height"]) offer(p, "unitPos")
      else
        for (const [p, key] of Object.entries(properties)) {
          if (
            parent === "group" &&
            !p.startsWith("position.") &&
            !p.startsWith("scale.") &&
            !["visible", "rotation"].includes(p)
          )
            continue
          offer(p, key)
        }
    } else
      switch (positional ? (positional[1] ?? "asset") : field![1]) {
        case "file":
          for (const name of images) offer(name, "assetPath")
          break
        case "asset":
          for (const item of assets(state.doc.toString()))
            if (node !== "region" || item.kind === "asset") offer(item.id, "assetId")
          break
        case "ease":
          for (const name of easing) offer(name, "easeHint")
          break
        case "clock":
          for (const c of ["bar", "media-ms"]) offer(c, "clockHint")
          break
        case "kind":
          if (node === "shape") for (const k of ["rect", "ellipse"]) offer(k, "uvField")
          break
        case "blend":
          for (const k of ["normal", "add"]) offer(k, "unitBlend")
          break
        case "sampling":
          for (const k of ["linear", "nearest"]) offer(k, "uvField")
          break
        case "mode":
          if (node === "backdrop") for (const k of ["replace", "keep"]) offer(k, "uvField")
          else if (node === "sequence") for (const k of ["loop", "once-hold"]) offer(k, "uvField")
          break
      }
    return opts.length ? { from, options: opts } : null
  }
  const word = left.match(/[\w.-]*$/)![0]
  if (!word && !ctx.explicit) return null
  const options: Completion[] = []
  if (left.trim() === word) {
    const source = state.doc.toString()
    const parent = contextStack(source.slice(0, line.from)).at(-1)
    const keywords = parent
      ? (children.get(parent) ?? "")
      : "storyboard backdrop asset region sprite shape group fragment clip emitter"
    const details: Record<string, MessageKey> = {
      active: "uvWindow",
      track: "trackCompletion",
      base: "uvBase",
      key: "uvKey",
      segment: "uvSegment",
    }
    for (const label of keywords.split(" ").filter(Boolean))
      options.push({ label, type: "keyword", detail: msg(details[label] ?? "uvScene") })
    if (!parent && line.number > 1 && right.trim() === "") {
      for (const kind of effects) {
        if (!ctx.explicit && !kind.slice(6).toLowerCase().startsWith(word.toLowerCase())) continue
        const fx = buildEffect(kind, source, span, images[0])
        if (!fx.error)
          options.push(
            snippetCompletion(fx.template, {
              label: kind.slice(6).toLowerCase(),
              type: "snippet",
              detail: msg(kind),
              info: fx.code,
            }),
          )
      }
    }
  } else if ((left.match(/"/g)?.length ?? 0) % 2 === 0 && Object.hasOwn(parameters, node)) {
    const parent = contextStack(state.sliceDoc(0, line.from)).at(-1)
    const fields = node === "key" && parent === "path" ? "at x y ease" : parameters[node]
    for (const label of fields.split(" "))
      if (!(label === "clock" && parent === "group") && !left.includes(label + "="))
        options.push({
          label,
          apply: label + "=",
          type: "property",
          detail: msg(label === "ease" ? "easeHint" : label === "clock" ? "clockHint" : "uvField"),
        })
  }
  return options.length ? { from: pos - word.length, options } : null
}
export const uvsb = (get: () => Inputs) => [
  closeBrackets(),
  autocompletion({ override: [(ctx) => suggest(ctx, get())] }),
  keymap.of([...closeBracketsKeymap, ...completionKeymap]),
]
