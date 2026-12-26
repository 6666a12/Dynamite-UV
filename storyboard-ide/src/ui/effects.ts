import type { Span } from "./ranges"
import { msg } from "../i18n"

export const effects = [
  "effectPulse",
  "effectFade",
  "effectClip",
  "effectMove",
  "effectOrbit",
  "effectShape",
] as const
export type Effect = (typeof effects)[number]

function fraction(bar: string) {
  const match = /^(\d+)(?:\+(\d+)\/(\d+))?$/.exec(bar)
  if (!match) return null
  const den = BigInt(match[3] ?? 1)
  return den ? [BigInt(match[1]) * den + BigInt(match[2] ?? 0), den] : null
}
function middle(a: string, b: string) {
  const left = fraction(a),
    right = fraction(b)
  if (!left || !right) return ""
  const [x, y] = left,
    [z, w] = right
  const num = x * w + z * y,
    den = 2n * y * w
  let gcd = den,
    rem = num % den
  while (rem) [gcd, rem] = [rem, gcd % rem]
  return '"' + (num / den).toString() + (num % den ? "+" + (num % den) / gcd + "/" + den / gcd : "") + '"'
}
export function effectRange(span: Span | null) {
  const a = span?.from.bar,
    b = span?.until.bar
  const x = Math.round((span?.from.time ?? 0) * 1000),
    y = Math.round((span?.until.time ?? 2) * 1000)
  const range =
    a != null && b != null
      ? { clock: "bar", from: '"' + a + '"', until: '"' + b + '"', mid: middle(a, b) }
      : {
          clock: "media-ms",
          from: String(x),
          until: String(y),
          mid: y - x >= 2 ? String(Math.floor((x + y) / 2)) : "",
        }
  return { ...range, active: "active from=" + range.from + " until=" + range.until }
}

export function assets(source: string) {
  return Array.from(
    source.matchAll(/^\s*(asset|region)\s+"([^"\r\n]+)"(?:[^\n]*?\b(?:file|asset)\s*=\s*"([^"\r\n]+)")?/gm),
    (m) => ({ kind: m[1], id: m[2], path: m[3] }),
  )
}

export function buildEffect(kind: Effect, source: string, span: Span | null, image?: string) {
  const { clock, from, until, mid, active } = effectRange(span)
  const error =
    kind === "effectFade" && !image
      ? msg("effectEmpty")
      : from === until || (kind === "effectFade" && !mid)
        ? msg("effectNoSpan")
        : ""
  const names = new Set(
    Array.from(
      source.matchAll(/\b(?:shape|sprite|group|asset|region|clip|emitter)\s+"([^"]+)"/g),
      (m) => m[1],
    ),
  )
  function unique(prefix: string) {
    let i = 1
    while (names.has(prefix + "-" + i)) i++
    return prefix + "-" + i
  }
  const id = unique(kind.slice(6).toLowerCase())
  const field = (n: number, value: string) => "#{" + n + ":" + value + "}"
  const name = '"' + field(1, id) + '"'
  const clockText = 'clock="' + clock + '"'
  const center = ['base "position.x" 960', 'base "position.y" 540']
  const tint = 'base "tint" "' + field(2, "#8ED5EB") + '"'
  function track(prop: string, a: string, b: string) {
    return [
      'track "' + prop + '" {',
      "    key at=" + from + " value=" + a + ' ease="sine-out"',
      "    key at=" + until + " value=" + b,
      "}",
    ]
  }
  const lines: string[] = []
  const block = (head: string, body: string[]) => [head + " {", ...body.map((v) => "    " + v), "}"]
  const rect = ' kind="rect" width=360 height=28'
  if (kind === "effectFade") {
    const known = assets(source).find(
      (v) => v.kind === "asset" && v.path === image && /^[\w.-]+$/u.test(v.id),
    )
    const ref = known?.id ?? unique("image")
    if (!known && image)
      lines.push('asset "' + ref + '" file=' + JSON.stringify(image).replace(/[{}]/g, "\\$&"))
    lines.push(
      ...block("sprite " + name + ' asset="' + ref + '" ' + clockText, [
        active,
        ...center,
        'track "opacity" {',
        "    key at=" + from + ' value=0 ease="sine-out"',
        "    key at=" + mid + " value=" + field(2, "1") + ' ease="sine-in"',
        "    key at=" + until + " value=0",
        "}",
      ]),
    )
  } else if (kind === "effectClip" || kind === "effectOrbit") {
    const clip = kind === "effectClip"
    lines.push(
      ...block("group " + name + " " + clockText, [
        active,
        ...center,
        ...track("rotation", "0", field(3, clip ? "45" : "360")),
        ...(clip ? ["clip-rect x=-120 y=-80 width=240 height=160"] : []),
        ...block(
          'shape "' +
            unique(clip ? "stripe" : "dot") +
            '" ' +
            (clip ? rect : 'kind="ellipse" width=48 height=48'),
          [active, tint, ...(clip ? [] : ['base "position.x" 280'])],
        ),
      ]),
    )
  } else {
    const body = [active, tint]
    if (kind === "effectMove")
      body.push('base "position.y" 540', ...track("position.x", "-200", field(3, "960")))
    else body.push(...center)
    if (kind === "effectPulse")
      body.push(...track("scale.x", "0.1", field(3, "2")), ...track("opacity", "1", "0"))
    lines.push(...block("shape " + name + rect + " " + clockText, body))
  }
  const template = lines.join("\n")
  return {
    template,
    code: template.replace(/#\{\d+:([^{}]*)\}/g, "$1").replace(/\\([{}])/g, "$1"),
    error,
    clock,
    active,
  }
}
