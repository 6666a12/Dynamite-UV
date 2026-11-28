"""Generate clean-room silent Storyboard video fixtures and a strict local v2 pack."""
from __future__ import annotations

import argparse
from pathlib import Path
import shutil
import subprocess
import tempfile

from artwork import write_art
from generate import chart_data, prepare_output, put_json, put_text
from music import write_music

ENCODERS = {
    "h264": ("libx264", "avc1", ("-preset", "veryfast", "-crf", "18", "-x264-params", "open-gop=0:scenecut=0")),
    "h265": ("libx265", "hvc1", ("-preset", "ultrafast", "-crf", "20", "-x265-params", "open-gop=0:scenecut=0:pools=4:log-level=error")),
    "av1": ("libaom-av1", "av01", ("-cpu-used", "8", "-crf", "23", "-b:v", "0", "-row-mt", "1", "-lag-in-frames", "0")),
}
PROFILES = ((1280, 720, 30), (1920, 1080, 60))


def encode(ffmpeg: Path, path: Path, width: int, height: int, rate: int, codec: str) -> None:
    encoder, tag, args = ENCODERS[codec]
    # The moving boxes make individual frames distinguishable. Use only original lavfi data.
    subprocess.run([str(ffmpeg), "-nostdin", "-hide_banner", "-loglevel", "error", "-n",
                    "-f", "lavfi", "-i", f"testsrc2=size={width}x{height}:rate={rate}:duration=4",
                    "-map", "0:v:0", "-an", "-sn", "-dn", "-pix_fmt", "yuv420p",
                    "-c:v", encoder, "-tag:v", tag, "-threads", "8", "-g", str(rate), *args,
                    "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709",
                    "-movflags", "+faststart", str(path)], check=True, timeout=180)


def generate(output: Path, ffmpeg: Path) -> None:
    prepare_output(output)
    # Keep partially encoded or invalid fixtures out of the requested pack on tool failure.
    with tempfile.TemporaryDirectory(prefix="duv-video-", dir=output.parent) as temporary:
        root = Path(temporary)
        scripts, charts = root / "storyboard", root / "charts"
        (scripts / "video").mkdir(parents=True)
        charts.mkdir()
        write_art(root)
        write_music(root / "audio.wav")
        gameplay, entries, bindings = chart_data(), [], {}
        for codec in ENCODERS:
            for width, height, rate in PROFILES:
                chart = f"video-{codec}-{height}p{rate}"
                path = scripts / "video" / f"{chart}.mp4"
                print(f"Encoding {chart}", flush=True)
                encode(ffmpeg, path, width, height, rate, codec)
                put_text(scripts / f"{chart}.uvsb", f'''storyboard 0
backdrop mode="replace" color="#10131A"
video-asset "source" file="video/{chart}.mp4"
video "first" use="source" at=1000 until=3750 source-in=500
video "recut" use="source" at=4000 until=5500 source-in=2000
asset "mote" file="assets/mote.png"
sprite "foreground" asset="mote" clock="media-ms" {{
    active from=0 until=6200
    base "position.x" 960
    base "position.y" 480
    base "scale.x" 6
    base "scale.y" 6
    base "tint" "#E5F8FF"
}}
''')
                chart_file = f"charts/{chart}.json"
                put_json(root / chart_file, {"format": "dynamite-uv-chart", "formatVersion": 2,
                    "chartId": chart, **gameplay})
                entries.append({"id": chart, "difficulty": "custom", "difficultyKey": f"{codec.upper()} {height}p{rate}",
                                "level": 10, "charters": ["Atlas Lab Fixture"], "file": chart_file})
                bindings[chart] = f"{chart}.uvsb"
        put_json(scripts / "index.json", {"version": 0, "charts": bindings})
        put_json(root / "meta.json", {"format": "dynamite-uv-pack", "formatVersion": 2,
            "id": "fixture.storyboard-video", "revision": 1, "title": "Video Frame Study", "artist": "Atlas Lab Fixture",
            "audio": "audio.wav", "cover": "cover.png", "charts": entries})
        for item in root.iterdir():
            shutil.move(str(item), output / item.name)
    print(f"Generated {len(entries)} strict v2 video fixtures: {output}", flush=True)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--ffmpeg", type=Path, default=shutil.which("ffmpeg"))
    args = parser.parse_args()
    if not args.ffmpeg or not args.ffmpeg.is_file():
        parser.error("provide the FFmpeg executable with --ffmpeg")
    try:
        generate(args.output.absolute(), args.ffmpeg.resolve())
    except (OSError, ValueError, subprocess.SubprocessError) as error:
        parser.exit(1, f"error: {error}\n")


if __name__ == "__main__":
    main()
