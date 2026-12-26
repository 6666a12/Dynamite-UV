import type { Beat } from "../contract"

export type Point = { time: number; bar?: string; beat?: number }
export type Span = { from: Point; until: Point }
export type Gesture = { mode: "new" | "move" | "left" | "right"; origin: number; initial: Span | null }
export const clamp = (n: number, lo: number, hi: number) => Math.max(lo, Math.min(n, hi))

export function nearest(beats: Beat[], time: number) {
  let lo = 0,
    hi = beats.length
  while (lo < hi) {
    const mid = (lo + hi) >>> 1
    if (beats[mid].time < time) lo = mid + 1
    else hi = mid
  }
  if (lo === 0) return 0
  if (lo === beats.length || time - beats[lo - 1].time < beats[lo].time - time) return lo - 1
  return lo
}

export function resolveRange(
  drag: Gesture,
  t: number,
  beats: Beat[],
  end: number,
  free: boolean,
): Span | null {
  const { initial, origin, mode } = drag
  const snap = !free && beats.length > 1
  const media = (value: number) => ({ time: clamp(Math.round(value * 1000) / 1000, 0, end) })
  const point = (value: number): Point => {
    const time = clamp(value, 0, end)
    if (!snap || time < beats[0].time || time > beats.at(-1)!.time) return media(time)
    return beats[nearest(beats, time)]
  }
  if (initial && mode === "move") {
    const { from, until } = initial
    if (snap && from.beat !== undefined && until.beat !== undefined) {
      const width = until.beat - from.beat
      const offset = nearest(beats, t) - nearest(beats, origin)
      const index = clamp(from.beat - beats[0].beat + offset, 0, beats.length - width - 1)
      return { from: beats[index], until: beats[index + width] }
    }
    const dt = clamp(t - origin, -from.time, end - until.time)
    const moved = { from: media(from.time + dt), until: media(until.time + dt) }
    return moved.until.time > moved.from.time ? moved : null
  }
  const a =
    initial && mode === "left" ? initial.until : initial && mode === "right" ? initial.from : point(origin)
  const b = point(t)
  if (Math.abs(a.time - b.time) < 0.001) return null
  return a.time < b.time ? { from: a, until: b } : { from: b, until: a }
}

export function listeningRange(span: Span | null, beats: Beat[], end: number, padded: boolean): Span | null {
  if (!span || !padded || !beats.length) return span
  const a = nearest(beats, span.from.time),
    b = nearest(beats, span.until.time)
  return {
    from: beats[a - (beats[a].time >= span.from.time ? 1 : 0)] ?? { time: 0 },
    until: beats[b + (beats[b].time <= span.until.time ? 1 : 0)] ?? { time: end },
  }
}

export function viewport(start: number, length: number, end: number) {
  const width = clamp(length, Math.min(0.25, end), end)
  const left = clamp(start, 0, end - width)
  return { left, width }
}
