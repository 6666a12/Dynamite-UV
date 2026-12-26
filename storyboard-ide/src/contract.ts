export type Pack = { id: string; title: string; artist: string; charts: string[] }
export type Beat = { time: number; bar: string; beat: number }
export type SceneNode = {
  id: string
  kind: string
  parent: number
  order: number
  line: number
  column: number
  from: number
  until: number
  repeats: number
  asset: string | null
  fragment: string | null
  tracks: { name: string; keys: number }[]
}
export type View = {
  keyframes: number[]
  scene: SceneNode[]
  sceneId: number
  background: string
  end: number
  beats: Beat[]
  retained?: string[]
}
export type StageMode = "game" | "show" | "chart"
export type StageOptions = {
  mode: StageMode
  dim: number
  speed: number
  mirror: boolean
  hud: boolean
  notes: boolean
  lines: boolean
  effects: boolean
  background: boolean
}
export type Metrics = { fps: number; ms: number; objects: number; bytes: number }
export type StageFrame = {
  picking?: boolean
  surface?: boolean
  monitor?: boolean
  revision?: number
  resize?: number
  park?: boolean
  state: StageOptions & {
    sceneId: number
    time: number
    playing: boolean
    epoch: number
    excluded?: number[]
    video?: string | null
    videoFrame?: number
  }
  bounds: { x: number; y: number; width: number; height: number }
}
export type StageStatus =
  | { kind: "resize"; id: number; parked: boolean; jpeg?: string }
  | { kind: "missing" | "loading" }
  | { kind: "failed"; reason: string }
  | {
      kind: "ready"
      sceneId: number
      mode: StageMode
      masks?: Record<number, string>
      metrics?: Metrics
      videoError?: string
      jpeg?: string
      revision?: number
    }
export type Song = Pack &
  View & {
    recording?: boolean
    stageSession?: string
    instance: string
    recordingId: string
    chartId: string
    duration: number
    status: "Valid" | "Invalid" | "NotBound"
    audioName: string
    audio: string
    source: string
    file: string | null
    chartSource: string
    chartFile: string
    images: Record<string, string>
    available: boolean
    notes: number[]
    diagnostics: string[]
  }
type Transform = [number, number, number, number, number, number]
type Rect = { x: number; y: number; width: number; height: number }
export type Drawing = {
  stage?: boolean
  filter?: boolean
  node: number
  repeat: number | null
  matrix: Transform
  width: number
  height: number
  opacity: number
  kind: string
  clips: (Rect & { matrix: Transform })[]
  rgb: number[]
  add: boolean
  nearest: boolean
  particle: string | null
  glow: boolean
  image: string | null
  crop: Rect | null
  gradient: { points: number[]; stops: { at: number; color: string }[] } | null
}
export type Frame = {
  video?: string | null
  videoFrame?: number
  sceneId: number
  time: number
  bar: number
  bpm: number
  items: Drawing[]
  compare: boolean
  background: string
}
export type Problem = {
  line: number
  column: number
  length: number
  file: string
  severity: "warning" | "error"
  code: string
  message: string
}
export type AuthorFile = { notes: NotebookNote[]; source: string; name: string; seed: number; root: string }
export type NotebookNote = {
  id: string
  time: number
  text: string
  span?: { from: { time: number; bar?: string }; until: { time: number; bar?: string } }
  author: string
  updatedAt: number
  editedBy?: string
}
export type LanguageQuery = {
  source: string
  method: "uvsb" | "check" | "complete" | "symbol" | "references"
  position?: number
}
export type Analysis = {
  problems: Problem[]
  outline: { name: string; line: number; end: number; kind: string; depth: number }[]
}
export type BuildReport = {
  ok: boolean
  cancelled?: boolean
  problems: Problem[]
  log: string
  error?: string
  assets?: number
  lines?: Record<number, number>
  source?: string
  id?: string
  images?: Record<string, string>
}
export interface Studio {
  capture(session: string, frame: StageFrame): Promise<string | null>
  stage(session: string, frame: StageFrame | null): void
  onStage(listener: (session: string, status: StageStatus) => void): () => void
  setLocale(locale: import("./i18n").Locale): void
  language(query: LanguageQuery): Promise<unknown>
  project(
    action: "create" | "open" | "save",
    source: string,
    notes: NotebookNote[],
  ): Promise<AuthorFile | null>
  generate(source: string): Promise<BuildReport>
  stopGeneration(): Promise<void>
  useGenerated(id: string): Promise<View>
  choose(demo: boolean): Promise<Pack | null>
  prepare(id: string): Promise<Song>
  commit(): Promise<void>
  cancel(): Promise<void>
  frame(time: number, compare?: boolean): Promise<Frame>
  pin(compare: boolean): Promise<View>
  compile(source: string | null): Promise<View>
}
declare global {
  interface Window {
    studio: Studio
  }
}
