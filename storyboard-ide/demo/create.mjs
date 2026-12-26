// Original, deterministic sample. Only generated playable files go into dist.
import { PNG } from "pngjs"
import { cpSync, mkdirSync, writeFileSync, copyFileSync } from "node:fs"

const folder = "dist/demo/"
mkdirSync(folder + "storyboard", { recursive: true })
const save = (name, data) => writeFileSync(folder + name, data)
const json = (name, value) => save(name, JSON.stringify(value, null, 2))
const beat = (i) => ({ bar: i >> 2, numerator: i % 4 === 2 ? 1 : i % 4, denominator: [1, 4, 2, 4][i % 4] })
const charts = ["lunar", "empty"].map((id) => ({
  id,
  file: id + ".json",
  difficulty: id === "lunar" ? "mega" : "casual",
  unrated: true,
  charters: ["Studio"],
}))
json("meta.json", {
  format: "dynamite-uv-pack",
  formatVersion: 2,
  id: "studio.tidal",
  revision: 1,
  title: "Tidal Orbit",
  artist: "Dynamite Universe",
  audio: "tide.wav",
  charts,
})
for (const { id, file } of charts) {
  const notes = (lane) =>
    Array.from({ length: 20 }, (_, n) => ({
      type: "tap",
      id: "n" + (n * 3 + lane),
      time: beat(n * 3 + lane + 1),
      center: 2.5,
      width: 1,
    }))
  json(file, {
    format: "dynamite-uv-chart",
    formatVersion: 2,
    chartId: id,
    audioOffsetSec: 0,
    timing: { bpms: [{ time: beat(0), bpm: 120 }] },
    notesLeft: notes(0),
    notesCenter: notes(1),
    notesRight: notes(2),
  })
}
json("storyboard/index.json", { version: 0, charts: { lunar: "scene.uvsb" } })
copyFileSync("demo/scene.uvsb", folder + "storyboard/scene.uvsb")

let seed = 345
const random = () => (seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296
const { sin, cos, PI, pow, abs, exp, hypot, min, max } = Math
const tau = 2 * PI
function audio() {
  const rate = 24000,
    size = rate * 32 * 2
  const w = Buffer.alloc(44 + size)
  w.write("RIFF")
  w.writeUInt32LE(36 + size, 4)
  w.write("WAVEfmt ", 8)
  w.writeUInt32LE(16, 16)
  w.writeUInt16LE(1, 20)
  w.writeUInt16LE(1, 22)
  w.writeUInt32LE(rate, 24)
  w.writeUInt32LE(2 * rate, 28)
  w.writeUInt16LE(2, 32)
  w.writeUInt16LE(16, 34)
  w.write("data", 36)
  w.writeUInt32LE(size, 40)
  const chords = [
    [38, 45, 52, 53, 57, 64],
    [34, 41, 48, 50, 53, 60],
    [41, 48, 55, 57, 60, 64],
    [36, 43, 50, 52, 55, 62],
  ]
  const pitch = (n) => 440 * tau * pow(2, (n - 69) / 12)
  for (let i = 0; i < size / 2; i++) {
    const t = i / rate
    let v = 0
    for (let j = Math.floor(t * 4); j >= max(0, Math.floor(t * 4) - 12); j--) {
      const u = t - j / 4,
        chord = chords[(j >> 4) % 4],
        f = pitch(chord[[2, 4, 3, 5, 4, 3, 5, 4][j % 8]] + 12)
      v +=
        (sin(f * u) + 0.26 * sin(f * 2.008 * u)) *
        (1 - exp(-u * 110)) *
        exp(-u * 2.8) *
        (0.08 + 0.09 * cos(j * 2) ** 2)
      if (j % 4 === 0) v += sin(pitch(chord[0]) * u) * min(1, u * 24) * exp(-u * 1.5) * 0.32
      if (j % 2 === 0) v += sin(310 * u + 13 * (1 - exp(-u * 62))) * exp(-u * 14) * 0.22
      if (j % 8 === 0) for (const n of chord.slice(1)) v += 0.063 * sin(pitch(n) * u) * sin((PI * u) / 3) ** 2
    }
    w.writeInt16LE(Math.round(Math.tanh(v) * min(1, t * 10, (32 - t) / 2) * 28500), 44 + i * 2)
  }
  save("tide.wav", w)
}
audio()
mkdirSync("dist/showcase", { recursive: true })
for (const name of ["meta.json", "lunar.json", "empty.json", "tide.wav"])
  copyFileSync(folder + name, "dist/showcase/" + name)
cpSync("demo/prism", "dist/showcase/storyboard", { recursive: true })
copyFileSync(folder + "storyboard/index.json", "dist/showcase/storyboard/index.json")

const noise = Float32Array.from({ length: 65536 }, random)
function wave(x, y) {
  const X = Math.floor(x),
    Y = Math.floor(y)
  let fx = x - X,
    fy = y - Y
  fx *= fx * (3 - 2 * fx)
  fy *= fy * (3 - 2 * fy)
  const lerp = (i) => noise[i & 65535] * (1 - fx) + noise[(i + 1) & 65535] * fx
  const i = X + Y * 331
  return lerp(i) * (1 - fy) + lerp(i + 331) * fy
}
function turbulence(x, y) {
  let sum = 0
  for (let i = 1; i <= 64; i *= 2) sum += (wave(x * i, y * i) - 0.5) / i
  return sum
}
function layer(name, w, h, render) {
  const img = new PNG({ width: w, height: h })
  const buf = new Uint8ClampedArray(img.data.buffer, img.data.byteOffset, img.data.length)
  const put = (x, y, r, g, b, a = 255) => {
    if (x < 0 || y < 0 || x >= w || y >= h) return
    const i = (Math.floor(y) * w + Math.floor(x)) * 4
    buf[i] = r
    buf[i + 1] = g
    buf[i + 2] = b
    buf[i + 3] = a
  }
  render(put)
  save("storyboard/" + name + ".png", PNG.sync.write(img))
}
function star(put, x, y, r) {
  const width = Math.ceil(6 * r)
  for (let j = -width; j <= width; j++)
    for (let i = -width; i <= width; i++) {
      const a = exp(-hypot(i, j) / r) * 1.9 + exp(-min(abs(i), abs(j)) * 2 - (hypot(i, j) / r) * 0.4) * 0.65
      if (a > 0.02) put(x + i, y + j, 174 + 70 * a, 225 + 20 * a, 255, 255 * a)
    }
}
layer("stars", 1920, 1080, (put) => {
  for (let i = 0; i < 135; i++) star(put, random() * 1920, random() * 680 + 24, random() ** 4 * 2.6 + 0.34)
})
layer("orbit", 860, 860, (put) => {
  for (const [radius, opacity] of [
    [237, 80],
    [244, 34],
    [310, 60],
    [388, 40],
  ]) {
    for (let i = 0; i < 7000; i++) {
      const a = (i * tau) / 7000
      if (radius === 244 && i % 9 > 1) continue
      put(430 + radius * cos(a), 430 + radius * sin(a), 160, 225, 255, opacity * (1 + 0.6 * sin(a * 4)))
    }
  }
  for (let i = 0; i < 160; i++) {
    const a = (tau * i) / 160
    for (let j = 0; j < (i % 10 ? 3 : 12); j++)
      put(430 + (249 + j) * cos(a), 430 + (249 + j) * sin(a), 185, 224, 255, i % 10 ? 50 : 140)
  }
  for (const [a, r] of [
    [0.3, 237],
    [3.74, 310],
    [5.3, 388],
    [2.4, 237],
    [6, 310],
  ])
    star(put, 430 + r * cos(a), 430 + r * sin(a), 3.3)
})
layer("lake", 1920, 1080, (put) => {
  for (let x = 0; x < 1920; x++) {
    const u = (x - 960) / 960
    const ridges = Array.from(
      { length: 7 },
      (_, n) =>
        710 +
        n * 16 -
        abs(u) ** 1.26 * (200 + n * 15) +
        turbulence(x / 170, 13 * n) * 88 +
        sin(x / 120 + n * 1.2) * 26,
    )
    for (let y = 0; y < 1080; y++) {
      const water = y >= 818,
        depth = (y - 818) / 262
      const ripple = water ? turbulence(x / 54, y / 2.7) : 0
      const X = x - 960 + (water ? ripple * 105 : 0),
        Y = (water ? 1636 - y * 1 + (818 - y) * 0.65 + 45 * ripple : y) - 425
      const r = hypot(X, Y),
        d = r - 199,
        k = abs(d)
      const glow = exp(-max(0, d) / 280)
      const cloud = turbulence(x / 420, (Y + x * 0.24) / 55)
      const fog = exp(-abs(Y - 274) / 150) * (0.74 + 0.72 * cloud)
      const rim = exp(-k / 2.5) * 0.9 + exp(-k / 22) * 0.44 + exp(-k / 75) * 0.25
      const flare = exp(-hypot(X - 146, Y + 136) / 48) + 0.64 * exp(-abs(Y + 136) / 2 - abs(X - 146) / 155)
      const edge = (rim + flare) * (0.88 + 0.35 * sin(X / 140 - Y * 0.007))
      const inside = d < 0 ? 0.09 : 1
      const a = (glow * (0.68 + cloud * 0.37) + fog) * inside
      let R = 4 + 37 * a + 55 * fog * inside + 207 * edge,
        G = 10 + 122 * a + 205 * edge,
        B = 23 + 158 * a + 257 * edge
      if (d < 0) {
        R += 8
        G += 11
        B += 18
      }
      if (!water && d > 0 && random() > 0.9983) {
        const v = 160 * random()
        R += v
        G += v
        B += v
      }
      if (water) {
        const s = (0.45 + 0.29 * ripple) * (1 - depth * 0.77)
        const ray = exp(-abs(u + ripple * 0.16) * 11) * max(0, ripple + 0.55) * 115
        R = R * s + ray * 0.7
        G = G * s + ray
        B = B * s + ray + 9
      }
      for (let n = 0; n < 7; n++) {
        const yy = water ? 1636 - y + ripple * 43 : y
        if (yy < ridges[n]) continue
        const mist = (0.95 - abs(u) * 0.73) * (1 - n / 7) * (0.36 + max(0, yy - ridges[n]) / 265)
        const light = (water ? 0.55 : 1) * mist * (1 + cloud * 0.37)
        R = 3 + 91 * light
        G = 10 + 193 * light
        B = 20 + 236 * light
      }
      const grain = (random() - 0.5) * 9
      put(x, y, R + grain, G + grain, B + grain)
    }
  }
})
