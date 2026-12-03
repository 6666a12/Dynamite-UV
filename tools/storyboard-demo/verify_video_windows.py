"""Exercise declared videos through the Windows Godot scene and unpinned real-time gameplay."""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[2]
GODOT = ROOT.parent / "godot/Godot_v4.7.1-stable_mono_win64/Godot_v4.7.1-stable_mono_win64_console.exe"
TEST = "res://scenes/verification/storyboard_video.tscn"
GAME = "res://scenes/gameplay.tscn"


def ensure_isolated() -> None:
    result = subprocess.check_output(["tasklist.exe", "/FO", "CSV", "/NH"], text=True, errors="replace")
    if re.search(r'^"Godot[^\"]*\.exe"', result, re.IGNORECASE | re.MULTILINE):
        raise ValueError("close all existing Godot Mono windows before running the isolated verifier")


def run(cmd: list[str], env: dict[str, str], log: Path) -> str:
    print(log.stem, flush=True)
    with log.open("xb") as f:
        run_result = subprocess.run(cmd, cwd=ROOT, env=env, stdout=f, stderr=subprocess.STDOUT, timeout=75)
    text = log.read_text(encoding="utf-8", errors="replace")
    if run_result.returncode or re.search(r"^(?:ERROR|SCRIPT ERROR):", text, re.MULTILINE):
        raise RuntimeError(f"Godot verification failed (exit {run_result.returncode} / 0x{run_result.returncode:08x}): {log}")
    for line in text.splitlines():
        if line.startswith(("Vulkan ", "STORYBOARD_VIDEO_VERIFY ", "STORYBOARD_BENCH ", "STORYBOARD_VIDEO_FRAMES ")):
            print(line, flush=True)
    return text


def validate_realtime(text: str, chart: str, maximum_unavailable: int = 4) -> None:
    report = re.search(r"^STORYBOARD_VIDEO_FRAMES mode=declared updates=(\d+) unavailable_ticks=(\d+) endpoints=(True|False)$",
                       text, re.MULTILINE)
    rate = re.search(r"p(30|60)$", chart)
    if not report or not rate:
        raise RuntimeError(f"missing realtime video evidence: {chart}")
    updates, unavailable = int(report[1]), int(report[2])
    # Two seconds at 30/60 FPS, with room for presentation-clock jitter and occasional GPU delay.
    minimum = int(rate[1]) * 3 // 2
    if updates < minimum or unavailable > maximum_unavailable or report[3] != "True":
        raise RuntimeError(f"realtime video did not meet the smoke floor for {chart}: updates={updates} "
                           f"(minimum {minimum}), unavailable_ticks={unavailable} (maximum {maximum_unavailable}), "
                           f"endpoints={report[3]}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pack", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--godot", type=Path, default=GODOT)
    parser.add_argument("--ffmpeg", type=Path, required=True)
    parser.add_argument("--headless", action="store_true", help="skip real-time run and GPU readback")
    parser.add_argument("--chart", action="append", help="exact fixture chart IDs, default all")
    opt = parser.parse_args()
    if os.name != "nt":
        parser.error("Windows is the only target of this verification")
    pack, output, godot, ffmpeg = (p.resolve(strict=True) if p != opt.output else p.resolve() for p in
                                    (opt.pack, opt.output, opt.godot, opt.ffmpeg))
    ensure_isolated()
    output.mkdir(parents=True, exist_ok=False)
    # Do not touch player configuration or use the existing user data root.
    profile = output / "appdata"
    profile.mkdir()
    env = {k: v for k, v in os.environ.items() if not k.startswith(("DUV_VERIFY_", "DUV_STORYBOARD_"))}
    env.pop("DYNAMITE_UNIVERSE_START_SEC", None)
    env.update(APPDATA=str(profile), DUV_VERIFY_PACK=str(pack), DUV_VERIFY_AUTO="1", DUV_VERIFY_MODE="v2",
               DUV_STORYBOARD_FFMPEG=str(ffmpeg))
    ids = json.loads((pack / "storyboard/index.json").read_text(encoding="utf-8"))["charts"]
    if not opt.chart and not ids:
        parser.error("fixture has no charts")
    for chart in opt.chart or ids:
        if chart not in ids or not re.fullmatch(r"video-[a-z0-9]+-[a-z0-9]+", chart):
            parser.error(f"unknown input chart: {chart}")
        current = dict(env, DUV_VERIFY_CHART_ID=chart)
        base = [str(godot), "--path", "client", "--resolution", "1280x720", "--disable-vsync"]
        text = run([*base, "--headless" if opt.headless else "--max-fps", *([] if opt.headless else ["120"]), TEST],
                   current, output / f"{chart}-fixed.log")
        if ("STORYBOARD_VIDEO_VERIFY pass" not in text or (("gpu_readback=True" in text) == opt.headless)
                or (("STORYBOARD_VIDEO_COMPOSITE PASS" in text) == opt.headless)):
            raise RuntimeError("missing expected video frame and pixel evidence")
        if opt.headless:
            continue
        realtime = dict(current, DUV_STORYBOARD_BENCH="1", DUV_STORYBOARD_BENCH_FROM="1.5",
                        DUV_STORYBOARD_BENCH_UNTIL="3.5", DUV_STORYBOARD_MEMORY_MIB="128")
        text = run([*base, "--max-fps", "60", GAME], realtime, output / f"{chart}-realtime.log")
        validate_realtime(text, chart)
    print("STORYBOARD VIDEO WINDOWS PASS", flush=True)


if __name__ == "__main__":
    main()
