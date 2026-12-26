import { msg, locale } from "./i18n"
import { spawn } from "node:child_process"
import { createInterface } from "node:readline"
import { mkdtempSync, rmSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"

type Call = { resolve: (value: unknown) => void; reject: (e: Error) => void }
export class Bridge {
  private readonly process
  private readonly calls: Call[] = []
  private failure?: Error
  private readonly cache?: string

  constructor(root?: string) {
    const dll = join(__dirname, "bridge/StoryboardIde.Bridge.dll")
    const cache = (this.cache = root ? mkdtempSync(join(tmpdir(), "storyboard-preview-")) : undefined)
    this.process = spawn("dotnet", root ? [dll, root, cache!] : [authorDll], { windowsHide: true })
    const lines = createInterface({ input: this.process.stdout, crlfDelay: Infinity })
    lines.on("line", (line) => {
      const call = this.calls.shift()
      if (!call) return
      try {
        const reply = JSON.parse(line)
        if (reply.error) call.reject(new Error(reply.error))
        else call.resolve(reply.result)
      } catch {
        call.reject(new Error(msg("invalidReply")))
      }
    })
    this.process.stderr.on("data", (data) => console.error(data.toString()))
    this.process.on("error", (e) => this.stop(e))
    this.process.stdin.on("error", (e) => this.stop(e))
    this.process.on("close", () => this.stop())
  }

  request(method: string, args = {}) {
    return new Promise((resolve, reject) => {
      if (this.failure) return reject(this.failure)
      this.calls.push({ resolve, reject })
      this.process.stdin.write(JSON.stringify({ method, ...args, locale }) + "\n")
    })
  }

  stop(e = new Error(msg("serviceClosed"))) {
    if (this.failure) return
    this.failure = e
    for (const call of this.calls.splice(0)) call.reject(e)
    this.process.kill()
    // Electron may exit before child 'exit' callbacks run. Only remove the
    // private directory allocated for this particular bridge.
    if (this.cache) {
      try {
        rmSync(this.cache, { recursive: true, force: true, maxRetries: 3 })
      } catch (e) {
        console.error(e)
      }
    }
  }
}
export const authorDll = join(__dirname, "author/StoryboardIde.Author.dll")
