import { useEffect, useState, type RefObject } from "react"
import type { View } from "../contract"
import { listeningRange, type Span } from "./ranges"
import type { Transport } from "./preview"

export function useReview(transport: RefObject<Transport | null>, initial: View) {
  const [view, setView] = useState<View>(initial)
  const [playing, run] = useState(false)
  const [loop, repeat] = useState(false)
  const [span, range] = useState<Span | null>(null)
  const [padded, setPadding] = useState(false)
  const [rate, setSpeed] = useState(1)

  const listening = listeningRange(span, view.beats, view.end, padded)
  const from = listening?.from.time ?? 0,
    until = listening?.until.time ?? view.end
  useEffect(() => {
    transport.current?.setLoop(loop ? { from: { time: from }, until: { time: until } } : null)
  }, [loop, from, until])

  function pause() {
    transport.current!.pause()
    run(false)
  }
  function seek(time: number) {
    if (loop && (time < from || time >= until)) {
      transport.current!.setLoop(null)
      repeat(false)
    }
    transport.current!.seek(time)
  }
  function toggle() {
    const player = transport.current!
    if (player.playing) pause()
    else {
      player.play()
      run(true)
    }
  }
  function select(span: Span | null) {
    range(span)
    if (!span) repeat(false)
  }
  function playRange(target: Span) {
    const player = transport.current!
    repeat(true)
    player.setLoop(target)
    player.seek(target.from.time)
    player.play()
    run(true)
  }
  function restore(saved: Span, play: boolean) {
    const point = (p: Span["from"]) =>
      view.beats.find((b) => b.bar === p.bar && b.time === p.time) ?? { time: p.time }
    const resolved = { from: point(saved.from), until: point(saved.until) }
    pause()
    select(resolved)
    if (play) playRange(listeningRange(resolved, view.beats, view.end, padded)!)
    else seek(resolved.from.time)
  }
  function audition() {
    const player = transport.current!
    if (loop && player.playing) {
      pause()
      return
    }
    if (listening) playRange(listening)
  }
  function speed(rate: number) {
    setSpeed(rate)
    transport.current!.setRate(rate)
  }
  function update(next: View) {
    const player = transport.current!
    setView(next)
    player.view = next
    player.showReference(false)
    if (span && span.until.time > next.end) select(null)
    player.seek(player.time)
  }
  return {
    playing,
    run,
    repeat,
    update,
    toggle,
    restore,
    timeline: {
      view,
      span,
      select,
      loop,
      rate,
      padded,
      pad: () => setPadding(!padded),
      seek,
      pause,
      speed,
      audition,
    },
  }
}
