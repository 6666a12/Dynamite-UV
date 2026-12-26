import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs"
import { spawnSync } from "node:child_process"
import { dirname, resolve } from "node:path"

const engine =
  process.env.STORYBOARD_GODOT ||
  resolve("../../godot/Godot_v4.7.1-stable_mono_win64/Godot_v4.7.1-stable_mono_win64.exe")
const marker = "stage/.godot/ide-fonts.ready"
if (!existsSync(engine)) {
  if (process.argv.includes("--required")) throw Error("Set STORYBOARD_GODOT to Godot 4.7.1 Mono")
  console.warn("Native stage unavailable. Set STORYBOARD_GODOT to Godot 4.7.1 Mono for game preview.")
  process.exit(0)
}

function run(command, args) {
  const r = spawnSync(command, args, { stdio: "inherit", windowsHide: true, timeout: 120000 })
  if (r.error || r.status !== 0) throw r.error ?? Error(command + " failed with status " + r.status)
}
let changed = !existsSync(marker)
for (const file of [
  "assets/fonts/SpaceGrotesk-Regular.woff2",
  "assets/fonts/SpaceGrotesk-Bold.woff2",
  "assets/fonts/SourceHanSansCN-VF.woff2",
  "assets/fonts/UiRegular.tres",
  "shaders/note_material.gdshader",
  "shaders/note_surface.gdshader",
  "shaders/bleed_hud.gdshader",
]) {
  const source = "../editor/" + file
  const target = "stage/" + file
  if (existsSync(target) && readFileSync(source).equals(readFileSync(target))) continue
  mkdirSync(dirname(target), { recursive: true })
  copyFileSync(source, target)
  changed = true
}
run("dotnet", ["build", "stage", "--nologo"])
if (changed) {
  run(engine, ["--headless", "--path", resolve("stage"), "--import"])
  writeFileSync(marker, "4.7.1")
}
