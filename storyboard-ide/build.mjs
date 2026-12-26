import { build } from "esbuild"
import { copyFileSync } from "node:fs"
import "./demo/create.mjs"

const common = { bundle: true, outdir: "dist", target: "es2023" }
await build({
  ...common,
  entryPoints: ["src/main.ts", "src/preload.ts", "src/stageWorker.ts"],
  platform: "node",
  external: ["electron"],
  outExtension: { ".js": ".cjs" },
})
await build({ ...common, entryPoints: ["src/ui/app.tsx"], platform: "browser", minify: true })
copyFileSync("src/index.html", "dist/index.html")
