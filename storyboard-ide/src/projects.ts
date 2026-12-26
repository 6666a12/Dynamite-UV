import { mergeNotes, validateNotes } from "./notes"
import { msg } from "./i18n"
import { randomUUID } from "node:crypto"
import { basename, dirname, join, relative, resolve, isAbsolute } from "node:path"
import {
  mkdir,
  lstat,
  readFile,
  writeFile,
  rename,
  readdir,
  copyFile,
  unlink,
  realpath,
} from "node:fs/promises"
import type { AuthorFile, NotebookNote } from "./contract"

export type Target = { recordingId?: string; root: string; id: string; chartId: string }
const sourceName = "src/Generator.cs"

function outside(pack: string, dir: string) {
  const name = relative(pack, dir)
  if (!(name === ".." || name.startsWith("..\\") || name.startsWith("../") || isAbsolute(name)))
    throw Error(msg("projectInsidePack"))
}
async function regular(path: string, limit: number) {
  const info = await lstat(path)
  if (!info.isFile() || info.size > limit) throw Error(msg("invalidFile") + path)
}
async function directory(path: string) {
  if (!(await lstat(path)).isDirectory()) throw Error(msg("linkedFolder") + path)
}
async function safeRoot(target: Target, root: string) {
  await directory(root)
  const actual = await realpath(root)
  const pack = await realpath(target.root)
  outside(pack, actual)
  const nested = relative(actual, pack)
  if (!isAbsolute(nested) && nested !== ".." && !nested.startsWith("..\\") && !nested.startsWith("../"))
    throw Error(msg("packInsideProject"))
  await directory(join(actual, "src"))
  return actual
}
const noteLimit = 2 * 1024 * 1024
function notebook(target: Target, notes: NotebookNote[]) {
  const data =
    JSON.stringify({ version: 1, recordingId: target.recordingId, notes: validateNotes(notes) }, null, 2) +
    "\n"
  if (Buffer.byteLength(data) > noteLimit) throw Error(msg("notesLimit"))
  return data
}
async function readNotes(target: Target, dir: string) {
  const file = join(dir, "notes.json")
  try {
    await regular(file, noteLimit)
    const value = JSON.parse(await readFile(file, "utf8"))
    if (value?.version !== 1 || value.recordingId !== target.recordingId) throw Error(msg("invalidNotes"))
    return validateNotes(value.notes)
  } catch (e) {
    if ((e as NodeJS.ErrnoException).code === "ENOENT") return []
    throw Error(msg("invalidNotes"))
  }
}
export class AuthorProject {
  private constructor(
    private target: Target,
    readonly root: string,
    private manifest: string,
    private disk: string,
    readonly seed: number,
    private rows: NotebookNote[],
  ) {}
  info(): AuthorFile {
    return {
      notes: structuredClone(this.rows),
      name: basename(this.root),
      source: this.disk,
      seed: this.seed,
      root: this.root,
    }
  }
  private static async load(target: Target, root: string) {
    const dir = await safeRoot(target, root)
    const file = join(dir, "project.json")
    await regular(file, 128 * 1024)
    const manifest = await readFile(file, "utf8")
    const p = JSON.parse(manifest.replace(/^\uFEFF/, ""))
    if (
      p.version !== 1 ||
      p.entry !== sourceName ||
      p.packId !== target.id ||
      p.chartId !== target.chartId ||
      typeof p.pack !== "string" ||
      !Number.isSafeInteger(p.seed) ||
      p.seed < 0
    )
      throw Error(msg("invalidProject"))
    if (isAbsolute(p.pack) || relative(resolve(dir, p.pack), target.root) !== "")
      throw Error(msg("packMismatch"))
    const source = join(dir, sourceName)
    await regular(source, 4 * 1024 * 1024)
    const bytes = await readFile(source)
    const disk = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true }).decode(bytes)
    return new AuthorProject(target, dir, manifest, disk, p.seed, await readNotes(target, dir))
  }
  static async open(target: Target, manifest: string) {
    if (basename(manifest).toLowerCase() !== "project.json") throw Error(msg("selectManifest"))
    return this.load(target, dirname(manifest))
  }
  static async create(target: Target, path: string, source: string, notes: NotebookNote[] = []) {
    const data = notebook(target, notes)
    const root = join(await realpath(dirname(path)), basename(path))
    outside(await realpath(target.root), root)
    const pack = relative(root, target.root).replaceAll("\\", "/")
    if (isAbsolute(pack)) throw Error(msg("sameDrive"))
    const manifest = {
      version: 1,
      id: randomUUID(),
      pack,
      packId: target.id,
      chartId: target.chartId,
      seed: 2026,
      entry: sourceName,
    }
    await mkdir(root) // Never take over an existing directory.
    await mkdir(join(root, "src"))
    await mkdir(join(root, "assets"))
    await writeFile(join(root, sourceName), source, { flag: "wx" })
    await writeFile(join(root, "notes.json"), data, { flag: "wx" })
    await writeFile(join(root, "project.json"), JSON.stringify(manifest, null, 2) + "\n", { flag: "wx" })
    return this.load(target, root)
  }
  async save(source: string, notes: NotebookNote[] = this.rows) {
    validateNotes(notes)
    const noteTemp = join(this.root, "." + randomUUID() + ".tmp")
    const lock = String(process.pid)
    const temp = join(this.root, "src", "." + randomUUID() + ".tmp")
    await safeRoot(this.target, this.root)
    // Exclusive save for all IDE instances. The source file is replaced in one rename.
    const guard = join(this.root, ".storyboard-save.lock")
    await writeFile(guard, lock, { flag: "wx" })
    let created = false,
      noteCreated = false
    try {
      const other = await AuthorProject.load(this.target, this.root)
      if (other.disk !== this.disk || other.manifest !== this.manifest) throw Error(msg("saveConflict"))
      const merged = mergeNotes(this.rows, notes, other.rows)
      const writeSource = source !== this.disk
      const writeNotes = JSON.stringify(merged) !== JSON.stringify(other.rows)
      if (writeNotes) {
        await writeFile(noteTemp, notebook(this.target, merged), { flag: "wx" })
        noteCreated = true
      }
      if (writeSource) {
        await writeFile(temp, source, { flag: "wx" })
        created = true
      }
      if (writeSource) await rename(temp, join(this.root, sourceName))
      try {
        if (writeNotes) await rename(noteTemp, join(this.root, "notes.json"))
      } catch (e) {
        if (writeSource) {
          await writeFile(temp, this.disk, { flag: "wx" })
          await rename(temp, join(this.root, sourceName))
        }
        throw e
      }
      this.rows = structuredClone(merged)
      this.disk = source
      return this.info()
    } finally {
      if (noteCreated) await unlink(noteTemp).catch(() => {})
      if (created) await unlink(temp).catch(() => {})
      await unlink(guard)
    }
  }
  async snapshotAssets(destination: string, signal?: AbortSignal) {
    await safeRoot(this.target, this.root)
    const manifest = join(this.root, "project.json")
    await regular(manifest, 128 * 1024)
    if ((await readFile(manifest, "utf8")) !== this.manifest) throw Error(msg("manifestChanged"))
    let bytes = 0
    async function copy(src: string, dst: string) {
      await directory(src)
      await mkdir(dst, { recursive: true })
      for (const entry of await readdir(src, { withFileTypes: true })) {
        signal?.throwIfAborted()
        const a = join(src, entry.name),
          b = join(dst, entry.name)
        if (entry.isDirectory()) await copy(a, b)
        else {
          const stat = await lstat(a)
          if (!stat.isFile() || (bytes += stat.size) > 128 * 1024 * 1024) throw Error(msg("assetLimit"))
          await copyFile(a, b)
        }
      }
    }
    await copy(join(this.root, "assets"), join(destination, "assets"))
  }
}
