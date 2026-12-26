import type { Drawing, SceneNode } from "../contract"
import { drawItem, type Project } from "./preview"

// Repaint one stage pixel per candidate, in reverse draw order. This shares sprite
// filtering, alpha, gradient, ellipse and clipping behavior with the visible canvas.
export function pick(
  items: Drawing[],
  project: Project,
  x: number,
  y: number,
  pixel: CanvasRenderingContext2D,
  worlds?: Map<number, DataView>,
) {
  if (x < 0 || x >= 1920 || y < 0 || y >= 1080) return
  for (let i = items.length - 1; i >= 0; i--) {
    const item = items[i]
    const [a, b, c, d, e, f] = item.matrix
    const w = item.width,
      h = item.height
    if (item.filter || item.opacity <= 0 || a * d === b * c) continue
    if (
      Math.abs(x - e - (a * w + c * h) / 2) > (Math.abs(a * w) + Math.abs(c * h)) / 2 + 1 ||
      Math.abs(y - f - (b * w + d * h) / 2) > (Math.abs(b * w) + Math.abs(d * h)) / 2 + 1
    )
      continue
    const mask = worlds?.get(i)
    if (mask) {
      const width = mask.getUint32(0, true),
        height = mask.getUint32(4, true)
      const det = a * d - b * c
      const u = Math.floor((((x - e) * d - (y - f) * c) / det / w) * width)
      const v = Math.floor((((y - f) * a - (x - e) * b) / det / h) * height)
      const p = v * width + u
      if (u < 0 || v < 0 || u >= width || v >= height || !(mask.getUint8(8 + (p >> 3)) & (1 << p % 8)))
        continue
    }
    pixel.clearRect(0, 0, 1, 1)
    drawItem(pixel, item, project, Math.floor(x), Math.floor(y))
    if (pixel.getImageData(0, 0, 1, 1).data[3]) return item
  }
}

export function belongs(nodes: SceneNode[], index: number, root: number) {
  for (let n = index; n >= 0; n = nodes[n].parent) if (n === root) return true
  return false
}

export function visibleItems(nodes: SceneNode[], items: Drawing[], hidden: Set<number>, solo: number) {
  if (!hidden.size && solo < 0) return items
  return items.filter((item) => {
    if (solo >= 0 && !belongs(nodes, item.node, solo) && !(item.filter && belongs(nodes, solo, item.node)))
      return false
    for (let n = item.node; n >= 0; n = nodes[n].parent) if (hidden.has(n)) return false
    return true
  })
}
