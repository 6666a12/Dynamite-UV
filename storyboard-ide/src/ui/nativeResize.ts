import type { StageFrame, StageStatus } from "../contract"

// HTML owns the moving surface. Keep the original native resolution throughout
// the gesture, including playback. No sizes are sent until the final commit.
let serial = 0
export class NativeResize {
  private drag?: {
    id: number
    first: StageFrame
    park: boolean
    resume?: () => void
    sequence: number
  }

  constructor(
    private canvas: HTMLCanvasElement,
    private sync: () => void,
  ) {}

  start(first: StageFrame, resume: () => void) {
    if (this.drag) this.cancel()
    this.canvas.dataset.preparing = "true"
    const d = (this.drag = { id: ++serial, first, park: false, resume, sequence: 0 })
    this.sync()
    return () => {
      if (this.drag !== d) return
      this.drag = undefined
      delete this.canvas.dataset.preparing
      // The next React layout effect measures the committed or reverted bounds.
    }
  }

  request(state: StageFrame["state"]): StageFrame | undefined {
    const d = this.drag
    if (!d) return
    if (
      state.sceneId !== d.first.state.sceneId ||
      state.mode !== d.first.state.mode ||
      state.mirror !== d.first.state.mirror
    ) {
      this.cancel()
      return
    }
    return { resize: d.id, park: d.park, bounds: d.first.bounds, state: d.resume ? d.first.state : state }
  }

  async receive(status: Extract<StageStatus, { kind: "resize" }>) {
    const d = this.drag
    if (!d || d.id !== status.id) return
    if (status.parked && d.park) {
      const resume = d.resume
      d.resume = undefined
      delete this.canvas.dataset.preparing
      resume?.()
      if (resume && this.drag === d) this.sync()
    }
    if (!status.jpeg || this.drag !== d) return
    const seq = ++d.sequence
    const image = new Image()
    image.src = "data:image/jpeg;base64," + status.jpeg
    try {
      await image.decode()
    } catch {
      if (this.drag === d && !d.park) {
        this.cancel()
        this.sync()
      }
      return
    }
    if (this.drag !== d || seq !== d.sequence) return
    this.canvas.getContext("2d")!.drawImage(image, 0, 0, this.canvas.width, this.canvas.height)
    this.canvas.dataset.resizing = String(d.id)
    if (!d.park) {
      // The first native frame is already beneath the HWND before it leaves.
      d.park = true
      this.sync()
    }
  }

  restored() {
    if (!this.drag) delete this.canvas.dataset.resizing
  }

  cancel() {
    const previous = this.drag
    this.drag = undefined
    delete this.canvas.dataset.preparing
    this.restored()
    previous?.resume?.()
  }
}
