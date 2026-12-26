// Assemble the timestamped Electron screen recording. The sample recording
// is also used as a continuous backing track during silent inspection.
import { readFileSync, writeFileSync } from "node:fs"
import { spawnSync } from "node:child_process"
import { isAbsolute } from "node:path"
const tool = process.env.DUV_STORYBOARD_FFMPEG
if (!tool || !isAbsolute(tool)) throw Error("Configure DUV_STORYBOARD_FFMPEG")
const chapters = JSON.parse(readFileSync("dist/record/chapters.json", "utf8"))
const times = readFileSync("dist/record/list.txt", "utf8").match(/^duration .+$/gm)
const duration = Math.round(1000 * times.reduce((sum, s) => sum + Number(s.slice(9)), 0))
const meta = [";FFMETADATA1", "title=Storyboard IDE · Tidal Orbit", "artist=Dynamite Universe"]
for (const [i, c] of chapters.entries()) {
  meta.push(
    "[CHAPTER]",
    "TIMEBASE=1/1000",
    "START=" + c.ms,
    "END=" + (chapters[i + 1]?.ms ?? duration),
    "title=" + c.title,
  )
}
writeFileSync("dist/record/chapters.ffmeta", meta.join("\n") + "\n")
const result = spawnSync(
  tool,
  [
    "-nostdin",
    "-y",
    "-loglevel",
    "error",
    "-f",
    "concat",
    "-safe",
    "1",
    "-i",
    "dist/record/list.txt",
    "-stream_loop",
    "-1",
    "-i",
    "dist/showcase/tide.wav",
    "-i",
    "dist/record/chapters.ffmeta",
    "-map",
    "0:v",
    "-map",
    "1:a",
    "-map_metadata",
    "2",
    "-map_chapters",
    "2",
    "-vf",
    "fps=25,scale=1600:900:flags=lanczos,setsar=1,format=yuv420p",
    "-c:v",
    "libx264",
    "-threads",
    "6",
    "-preset",
    "fast",
    "-crf",
    "16",
    "-tune",
    "animation",
    "-af",
    "volume=0.56,afade=t=out:st=" + (duration / 1000 - 2) + ":d=2",
    "-c:a",
    "aac",
    "-b:a",
    "128k",
    "-ar",
    "48000",
    "-t",
    String(duration / 1000),
    "-movflags",
    "+faststart",
    "dist/Storyboard-IDE.mp4",
  ],
  { stdio: "inherit", windowsHide: true },
)
if (result.status !== 0) throw Error("Could not encode recording")
console.log(times.length + " captures, " + duration + " ms")
