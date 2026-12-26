import type { Drawing, Frame, Song, View } from "../contract"
import type { Span } from "./ranges"

export function timeLabel(seconds: number) {
  const ms = Math.round(seconds * 1000)
  return (
    [Math.floor(ms / 60000), Math.floor(ms / 1000) % 60].map((n) => String(n).padStart(2, "0")).join(":") +
    "." +
    String(ms % 1000).padStart(3, "0")
  )
}

export async function decode(song: Song, context: AudioContext) {
  const bytes = (data: string) => Uint8Array.from(atob(data), (c) => c.charCodeAt(0))
  const sound = await context.decodeAudioData(bytes(song.audio).buffer)
  const peaks = new Float32Array(Math.min(500000, Math.ceil(sound.duration * 1000)))
  let peak = 0.001
  for (let channel = 0; channel < sound.numberOfChannels; channel++) {
    const signal = sound.getChannelData(channel)
    for (let j = 0; j < peaks.length; j++) {
      let level = peaks[j]
      const stop = Math.floor(((j + 1) * signal.length) / peaks.length)
      for (let i = Math.floor((j * signal.length) / peaks.length); i < stop; i++)
        level = Math.max(level, Math.abs(signal[i]))
      peaks[j] = level
      peak = Math.max(peak, level)
    }
  }
  peaks.forEach((p, i) => (peaks[i] = p / peak))
  const images = await decodeImages(song.images)
  return { song, sound, images, peaks }
}

export async function decodeImages(data: Record<string, string>) {
  const images = new Map<string, HTMLImageElement>()
  await Promise.all(
    Object.entries(data).map(async ([path, encoded]) => {
      const image = new Image()
      image.src = "data:image/png;base64," + encoded
      await image.decode()
      images.set(path, image)
    }),
  )
  return images
}

export type Project = Awaited<ReturnType<typeof decode>>
export function paint(canvas: HTMLCanvasElement, frame: Frame, project: Project) {
  const ctx = canvas.getContext("2d")!
  ctx.clearRect(0, 0, canvas.width, canvas.height)
  ctx.fillStyle = frame.background
  ctx.fillRect(0, 0, 1920, 1080)
  let approximate = !!frame.video
  for (const item of frame.items) if (item.stage || drawItem(ctx, item, project)) approximate = true
  return approximate
}

export function drawItem(ctx: CanvasRenderingContext2D, item: Drawing, project: Project, x = 0, y = 0) {
  let approximate = false
  ctx.save()
  applyTransform(ctx, item, x, y)
  ctx.globalAlpha = item.opacity
  ctx.globalCompositeOperation = item.add ? "lighter" : "source-over"
  const { width: w, height: h, image, gradient, rgb } = item
  if (item.glow || item.particle) approximate = true
  if (image) {
    const img = project.images.get(image)!
    if (rgb.some((v) => v !== 255)) approximate = true
    drawSprite(ctx, item, img)
  } else {
    ctx.fillStyle = "rgb(" + rgb.join(",") + ")"
    if (gradient) {
      const [x, y, u, v] = gradient.points
      const fill = ctx.createLinearGradient(x * w, y * h, u * w, v * h)
      for (const stop of gradient.stops) fill.addColorStop(stop.at, stop.color)
      ctx.fillStyle = fill
      approximate = true
    }
    outlinePath(ctx, item)
    ctx.fill()
  }
  ctx.restore()
  return approximate
}

export function outlinePath(ctx: CanvasRenderingContext2D, item: Drawing) {
  const { width: w, height: h } = item
  ctx.beginPath()
  if (!item.image && (item.kind === "Ellipse" || item.particle))
    ctx.ellipse(w / 2, h / 2, w / 2, h / 2, 0, 0, Math.PI * 2)
  else ctx.rect(0, 0, w, h)
}
export function applyTransform(ctx: CanvasRenderingContext2D, item: Drawing, x = 0, y = 0) {
  const set = ([a, b, c, d, e, f]: Drawing["matrix"]) => ctx.setTransform(a, b, c, d, e - x, f - y)
  for (const clip of item.clips) {
    set(clip.matrix)
    ctx.beginPath()
    ctx.rect(clip.x, clip.y, clip.width, clip.height)
    ctx.clip()
  }
  set(item.matrix)
}

function drawSprite(ctx: CanvasRenderingContext2D, item: Drawing, img: HTMLImageElement) {
  const { width: w, height: h, crop } = item
  ctx.imageSmoothingEnabled = !item.nearest
  if (crop) ctx.drawImage(img, crop.x, crop.y, crop.width, crop.height, 0, 0, w, h)
  else ctx.drawImage(img, 0, 0, w, h)
}

// The audio clock drives the silent tail as well. Only one sample request is in flight.
// A seek or draft swap invalidates stale responses without discarding the painted frame.
export class Transport {
  private node?: AudioBufferSourceNode
  private gain: GainNode
  private offset = 0
  private started = 0
  private generation = 0
  private seekId = 0
  // Pause invalidates outstanding samples without invalidating the displayed Auto effects.
  epoch = 0
  private busy = false
  private raf = 0
  private disposed = false
  private last = -1
  playing = false
  private loop: Span | null = null
  private speed = 1
  private compare = false
  view: View

  constructor(
    readonly project: Project,
    private audio: AudioContext,
    private display: (frame: Frame) => void,
    private fail: (e: unknown) => void,
  ) {
    this.view = project.song
    this.gain = audio.createGain()
    this.gain.connect(audio.destination)
  }
  volume(value: number) {
    this.gain.gain.value = value
  }
  get time() {
    const time = this.offset + (this.playing ? (this.audio.currentTime - this.started) * this.speed : 0)
    if (this.playing && this.loop && this.node?.loop && time >= this.loop.until.time) {
      const start = this.loop.from.time
      return start + ((time - start) % (this.loop.until.time - start))
    }
    return Math.min(this.view.end, time)
  }
  setRate(value: number) {
    const t = this.time
    this.speed = value
    this.seek(t)
  }
  setLoop(span: Span | null) {
    const t = this.time
    this.loop = span
    this.seek(this.playing && span && (t < span.from.time || t >= span.until.time) ? span.from.time : t)
  }
  showReference(enabled: boolean) {
    this.compare = enabled
    this.seekId++
    this.generation++
    this.last = -1
    this.tick()
  }
  private stopSound() {
    this.node?.stop()
    this.node?.disconnect()
    this.node = undefined
  }
  private startSound() {
    this.started = this.audio.currentTime
    if (this.offset >= this.project.sound.duration) return
    this.node = this.audio.createBufferSource()
    this.node.buffer = this.project.sound
    this.node.playbackRate.value = this.speed
    if (this.loop && this.loop.until.time <= this.project.sound.duration) {
      this.node.loop = true
      this.node.loopStart = this.loop.from.time
      this.node.loopEnd = this.loop.until.time
    }
    this.node.connect(this.gain)
    this.node.start(0, this.offset)
  }
  seek(value: number) {
    this.seekId++
    this.generation++
    this.offset = Math.min(this.view.end, Math.max(0, value))
    this.stopSound()
    if (this.playing) this.startSound()
    this.last = -1
    this.tick()
  }
  play() {
    if (this.playing) return
    void this.audio.resume().catch(this.fail)
    if (this.loop && (this.time < this.loop.from.time || this.time >= this.loop.until.time))
      this.offset = this.loop.from.time
    else if (this.time >= this.view.end) this.offset = 0
    this.playing = true
    this.startSound()
    this.tick()
  }
  pause() {
    if (!this.playing) return
    this.offset = this.time
    this.playing = false
    this.stopSound()
    this.generation++
    this.tick()
  }
  private tick = () => {
    cancelAnimationFrame(this.raf)
    if (this.disposed) return
    const t = this.time
    if (this.playing && t >= (this.loop?.until.time ?? this.view.end)) {
      if (this.loop) this.seek(this.loop.from.time)
      else this.pause()
      return
    }
    if (this.playing) this.raf = requestAnimationFrame(this.tick)
    if (this.busy || this.last === t) return
    this.busy = true
    const identity = this.generation
    window.studio
      .frame(t, this.compare)
      .then((frame) => {
        if (this.disposed || identity !== this.generation) return
        this.last = t
        this.epoch = this.seekId
        this.display(frame)
      })
      .catch((e) => {
        if (!this.disposed && identity === this.generation) {
          this.last = t
          this.playing = false
          this.stopSound()
          this.fail(e)
        }
      })
      .finally(() => {
        this.busy = false
        if (identity !== this.generation) this.tick()
      })
  }
  dispose() {
    this.disposed = true
    this.stopSound()
    this.gain.disconnect()
    cancelAnimationFrame(this.raf)
  }
}
