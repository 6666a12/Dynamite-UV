# Prism Relay — original Storyboard fixture

This tool generates one **local strict v2.0** pack for visual and Windows load testing. It reads no charts, images, audio, fonts, or templates. The title and graphic plates are drawn in code, including the lettering; the music is a hand-composed and synthesized stereo cue. Nothing here is a shipped game asset.

## Generate and select a variant

Requires Python 3.10+ and Pillow (tested with Pillow 13.0.0). No Godot, ffmpeg, asset service, network access or system font is used by the generator. From the repo root:

```powershell
# Install Pillow in your Python environment if it is not already available.
python -m pip install Pillow==13.0.0
python -B tools/storyboard-demo/generate.py
# Or supply a different new/empty pack directory:
python -B tools/storyboard-demo/generate.py --output .tmp/storyboard-demo/another-run
```

The default pack root is `.tmp/storyboard-demo/prism-relay/`, relative to the repo rather than to the shell's working directory. `--output` is the **pack root** itself. A nonempty destination or destination symlink/junction is an error; files are created exclusively, never updated in place. If a run is interrupted, choose a new directory rather than reusing a partial pack. On the same Python/Pillow build, repeated runs to empty directories produce identical bytes.

Open the pack via the normal local chart library, or select its absolute root and exact chart ID with the existing Editor/Internal test harness (`DUV_VERIFY_PACK`, `DUV_VERIFY_MODE=v2`, `DUV_VERIFY_CHART_ID`). `DUV_VERIFY_AUTO=1` is useful for comparable recordings. For intended runs, turn on **Settings → Display → Storyboard** and choose full UI motion; reduced/off falls back to the stock background in this prototype. All entries share the same 20.400-second, 44.1 kHz stereo PCM WAV, identical chart notes and timing, and the same judgement preset and Gameplay Digest. The chart has three populated lanes, two holds, two mixers, and a denser post-switch phrase; BarTime zero is 0.600 s, and 120 BPM changes to 160 at BarTime `4+1/4` (9.100 s media time).

| Exact chart ID | Scenario |
| --- | --- |
| `demo-keep` | Full visual sequence, original gameplay background remains behind it. |
| `demo-replace` | Same sequence, except the gameplay background is replaced with `#10131A`. |
| `title-only` | A1 only: entrance, hold, fade; default Keep backdrop. |
| `stress-100` / `stress-500` / `stress-1500` | Exactly 100 / 500 / 1,500 separate, simultaneous sprites with interpolated rotation from 4.000 s inclusive to 16.000 s exclusive. Zero Storyboard sprites outside that window; there are no extra scene sprites. |

The stress levels share the demo's 18×18 PNG, the same replacement backdrop, and the same first *N* sprite positions and angle tracks. Compare 6.000, 10.000 and 14.000 s, or record the steady 5–15 s window; check 3.999/4.000 and 15.999/16.000 s for the draw-count transitions. Use the **same stress chart** with Storyboard **Off** as the ordinary gameplay baseline; Off restores the stock backdrop, so compare the three Full levels directly when isolating scaling under a fixed backdrop. A fixed media clock helps visual frame comparisons, but elapsed-time performance measurements should use the benchmark's intended real-time or per-frame-timing mode.

The pack includes `meta.json`, six strict chart JSONs in `charts/`, `audio.wav`, `cover.png`, and `storyboard/index.json`. The index only has `version: 0` and the `charts` mapping. Its paths are relative to `storyboard/`; those scripts in turn resolve their generated PNGs in `assets/`. No renames or index edits are needed to select a variant.

## Visual recording cues

Times are **raw media seconds**, not countdown or calibrated judgement time. Include the gameplay HUD and all three lanes in the crop so the recording shows whether notes remain legible.

| Time (s) | Capture |
| --- | --- |
| 0.58 → 1.70 → 3.10 | Title slides in, holds at its anchor, then fades without moving; absent at 3.540 s. Record both backdrop modes around 1.70 s. |
| 3.75 / 4.15 / 4.90 | Left curved-flight atlas token progresses cyan → amber → violet; the right token loops using nearest sampling. |
| 5.55 / 7.10 | Left token follows the curved path, holds its last atlas frame, and keeps its angle; the right rotated crop clips the sweeping beam against the angled gradient. The nearest token is flipped between 5.200 and 7.770 s. |
| 8.85 → 9.10 → 9.51 → 9.85 | First additive clip begins, peaks at the tempo switch, has a real gap, then peaks again on the new tempo after 0.750 s. The carrier label is locked to the media clock. |
| 11.2–12.1 / 15.1 | Dense taps with right / left Mixer, plus the rotated crop and full graphics. Useful for checking real judgement-line and note contrast. |
| 19.3 | Quiet coda title after the final 18.475 s chord, before the audio ends at 20.400 s. |

For a non-graphical strict pack check, run:

```powershell
dotnet run --project tools/chart-tool -- validate-v2 .tmp/storyboard-demo/prism-relay
ffprobe -v error -show_entries stream=codec_name,sample_rate,channels,duration .tmp/storyboard-demo/prism-relay/audio.wav
```

The generator itself checks every PNG and reads its generated RIFF/PCM WAV back. These checks do not replace in-game review of clipping, compositing, readability, or frame performance.

To compare direct rendering and instancing on Windows Forward Mobile, build the Debug client and run both paths in the same session (with no other visible Godot instance):

```powershell
python -B tools/storyboard-demo/verify_windows.py bench --compare-batch --rounds 3 --pack .tmp/storyboard-demo/prism-relay --output .tmp/storyboard-batch-ab
```

For reproducible **pixel and transport** checks rather than a benchmark, run `python -B tools/storyboard-demo/check_draw_chain.py --output .tmp/chain-new` after the Debug client build and closing any running Godot processes. The [draw-chain test](<check_draw_chain.py>) creates an original synthetic chart and a fresh AppData for every case. It compares actual direct and MultiMesh framebuffer output (including non-white texture channels, opacity, flips, crops, sequences, rotated clips, fills and particle glows), then checks rewind, pause-time texture retirement, stock fallback, HUD opt-out and media timing against the calibrated judge trace. The compatibility case requires a working OpenGL compatibility renderer; both paths are Windows desktop checks, not Android/iOS performance results. MP4 decoding uses the [separate video verifier](<verify_video_windows.py>); only its windowed run checks the video behind a foreground PNG in the final framebuffer.

The benchmark runner sets background dim to 0% for unattenuated pixels, verifies the active sprite counts and actual instanced batches, and records separate logs. See [measured results and limitations](../../docs/archive/reports/2026-11-27-storyboard-prism-relay.md#优化后的-ab).

For a private original-asset workload rather than synthetic Prism Relay sprites, see the [Twin Bloom profile and reproducible settings](../../docs/archive/reports/2026-11-storyboard-twin-bloom.md) and the two offline conversion guides: [4K chart](mania_local_chart.md) and [storyboard excerpts](twin_bloom_local_osb.md). The third-party inputs and all generated media must stay in ignored local storage.

## Motion fixture: easing and animated window

[The motion generator](<generate_motion_fixture.py>) writes **Prism Relay: Motion Study** (`fixture.storyboard-motion`), a separate local v2.0 pack. It reuses the original Prism Relay audio and chart timing/notes, copies the two small authored `.uvsb` files below, and draws one static 520×360 PNG. It does not modify or regenerate the six Prism Relay baselines. Use the same Python/Pillow environment as above and keep the pack in local/Internal storage.

```powershell
python -B tools/storyboard-demo/generate_motion_fixture.py
$env:DUV_VERIFY_PACK = (Resolve-Path .tmp/storyboard-demo/motion-fixture).Path
$env:DUV_VERIFY_MODE = 'v2'
$env:DUV_VERIFY_CHART_ID = 'cross-bpm-easing' # or 'animated-window'
```

The default output is `.tmp/storyboard-demo/motion-fixture/`; pass `--output` to use a different new or empty pack root. In an Editor/Internal client with the new UVSB support, use the local chart library or the existing verification selector shown above. Enable Storyboard and full UI motion; for launch instructions see the [Godot run convention](<../../docs/verification.md#运行截图和录屏>).

| Exact chart ID | Raw media time | Expected result |
| --- | --- | --- |
| [`cross-bpm-easing`](<fixtures/motion/cross-bpm-easing.uvsb>) | **8.100 → 9.100 → 9.850 s** | The orange token moves toward a fixed target. At the 120→160 BPM switch (BarTime `4+1/4`), the bar segment is halfway through, even though media time is 4/7 through. The custom formula yields `p=1.25`, sending the token to `(655,410)` along the Bézier end tangent. It rotates past 75° (≈81.58°); opacity and tint channels are clamped. At 9.850 s it settles at `(610,440)` and 75°, holding until 10.600 s. |
| [`animated-window`](<fixtures/motion/animated-window.uvsb>) | **3.000–4.000 / 4.000–5.500 / 5.500–7.200 s** | The dim outer frame is visible even with the inner window closed. The window opens from zero width, then slides across and down the stationary grid. The outer clip is tilted 24° and the inner clip −39° relative to it; both cut the image, with different edge angles. |
| [`animated-window`](<fixtures/motion/animated-window.uvsb>) | **8.000–9.000 / 10.000 / 12.000 s** | Zero height suppresses the grid despite nonzero width. The window bounces open again to full height at 10.000 s, then closes on width at 12.000 s. The dim frame remains until 12.500 s. |

These are target observations, not a report of in-game verification.

## Fragment fixture: reference vs manual expansion

[The fragment generator](<generate_fragment_fixture.py>) writes **Prism Relay: Fragment Study** (`fixture.storyboard-fragment`), a separate local v2.0 pack. The lamps use original UVSB shapes, not external artwork. Both charts share the original Prism Relay synthesized audio, notes and BPM map. The generator does not regenerate or overwrite the Prism Relay or Motion Study packs. Use the Python/Pillow environment above and keep the pack in local/Internal storage.

```powershell
python -B tools/storyboard-demo/generate_fragment_fixture.py
$env:DUV_VERIFY_PACK = (Resolve-Path .tmp/storyboard-demo/fragment-fixture).Path
$env:DUV_VERIFY_MODE = 'v2'
$env:DUV_VERIFY_CHART_ID = 'fragment-refs' # or 'fragment-expanded'
```

Pass `--output` to use a different new or empty pack root. Select [`fragment-refs`](<fixtures/fragments/fragment-refs.uvsb>) to try a forward reference with four repeats and a single no-block placement nested under a translated group. Select [`fragment-expanded`](<fixtures/fragments/fragment-expanded.uvsb>) for the same visuals written as ordinary groups and shapes with absolute bar times. Enable Storyboard and full UI motion in Editor/Internal. The [UVSB specification](<../../docs/storyboard-script-spec.md#fragment-与-clip-use定义一次在不同位置重用>) explains the syntax.

| Raw media time | Expected in both variants |
| --- | --- |
| Before **8.850 s** | No lamps; the replacement backdrop is already active. The spare magenta panel is never drawn at any time. |
| **8.850 → 9.100 s** | The first left lamp starts. At the 120→160 BPM switch (`4+1/4`), the amber flare is halfway across its local path and opacity is 0.9, although 4/7 of that window's media time has passed. |
| **9.2875 / 9.6625 / 10.0375 s** | Left pulses 2–4 restart at their shared boundary without double drawing. A frame sampled exactly on each boundary shows the new pulse's local-time-zero state. |
| **9.75625–10.13125 s** (end excluded) | The right lamp runs once, independently of the left. At **9.85 s**, the left is at its midpoint while the later right lamp is still approaching its midpoint. |
| From **10.4125 s** | Neither lamp draws. Seeking back to the same media time in either chart should reproduce the same frame. |

These are comparison targets, not an in-game verification report.

## Type Study: title, typewriter, word highlight and karaoke

[The text generator](<generate_text_fixture.py>) builds one local `type-study` chart. Use the [author rasterizer dependencies](<../storyboard-text/requirements.txt>) (HarfBuzz, FreeType, Pillow and Unicode grapheme segmentation); its default font is the repository's licensed [Source Han Sans CN](<../../THIRD_PARTY_NOTICES.md>). You can pass a licensed local OTF/TTF via `--font`; the font itself is **not** copied to the pack. The pack uses the existing synthesized Prism Relay audio (no sung vocal); the lyric timings are demonstration cues, not detected lyrics.

```powershell
python -m pip install -r tools/storyboard-text/requirements.txt
python -B tools/storyboard-demo/generate_text_fixture.py --output .tmp/storyboard-demo/type-study
# Pair with the opt-in SDK sweep study for pure .NET timing/seek tests.
dotnet run --project tools/storyboard-sdk-demo -- .tmp/storyboard-demo/sweep-study --sweep
dotnet run --project tools/core-tests -- --storyboard-author-samples .tmp/storyboard-demo/type-study .tmp/storyboard-demo/sweep-study
```

| Media time | What to look for |
| --- | --- |
| 0.750–3.300 s | The Chinese title and Latin subtitle share one slide, hold, and fade; the lines stay centered at their settled position. |
| 3.800–6.400 s | Discrete typewriter cuts reveal the Chinese units one at a time and the Latin phrase as one shaped unit, without moving the line. |
| 6.600–9.900 s | The whole line stays visible. The active word changes at 7.400, 7.900 and 8.300 s. |
| 10.100–15.000 s | The color boundary moves continuously at the authored speeds, reaches the end at 14.000 s, then holds until the cue ends. |

The [layout helper](<text_layout.py>) shapes each full line once, checks font coverage, and uses authored timed units. A timed boundary may not split an extended grapheme or a shaped glyph cluster. A discrete clip cut must also have a clear column between the positioned ink of all preceding and following units. If glyphs join or their ink overlaps, author one larger timed unit rather than cutting a glyph. The two karaoke masks deliberately share a moving boundary so they don't double-blend glyph edges. Output is transparent PNGs and existing sprite, tint and clip tracks; there is no new UVSB text directive, font decoder, automatic lyric alignment, RTL authoring or per-character transform in gameplay. The commands above check data and seek semantics, not GPU pixels.

## Streaming regression fixture

[The streaming generator](<generate_streaming_fixture.py>) writes a different, original 20-second pack to a new ignored directory:

```powershell
python -B tools/storyboard-demo/generate_streaming_fixture.py --output .tmp/storyboard-demo/streaming-fixture
$env:DUV_VERIFY_PACK = (Resolve-Path .tmp/storyboard-demo/streaming-fixture).Path
$env:DUV_STORYBOARD_MEMORY_MIB = '128' # repeat with '256'
<Godot-Mono> --path client --render-thread safe res://scenes/verification/storyboard_residency.tscn
```

The five charts cover 128-slot reuse and retirement, 129-slot fallback/recovery, aliases and separate crops, 1024 declarations with a small active set, and eight simultaneous 16 MiB textures. Run with `--headless` for scheduler behavior; use Forward Mobile/Vulkan to verify backend retirement. Follow the [Godot run convention](<../../docs/verification.md#运行截图和录屏>) before launching. These checks do not certify real-time presentation or production video.

## Windows MP4 video fixture

[Video Frame Study](<generate_video_fixture.py>) generates six local test charts: H.264, HEVC, and AV1 at 720p30 and 1080p60. Each uses the same original chart/audio, a PNG in front of the video, and two disjoint media-clock trims. No third-party media is used or stored in Git. Use a local FFmpeg build with `libx264`, `libx265`, and `libaom-av1` to generate the fixtures, and H.264, HEVC, and `libdav1d` decoders for playback.

```powershell
$ffmpeg = 'C:\Tools\ffmpeg\bin\ffmpeg.exe'
python -B tools/storyboard-demo/generate_video_fixture.py --ffmpeg $ffmpeg --output .tmp/storyboard-demo/video-fixture
# Close remaining Godot Mono processes before the isolated Windows graphics run.
dotnet build client/DynamiteUniverse.csproj -c Debug
python -B tools/storyboard-demo/verify_video_windows.py --ffmpeg $ffmpeg --pack .tmp/storyboard-demo/video-fixture --output .tmp/storyboard-evidence/video-fixture-run
```

The [Windows verifier](<verify_video_windows.py>) compares source-frame indices and GPU texture hashes across stepping, a backward seek and a second trim. It also runs a real-time gameplay window; texture-update and unavailable-tick counts are **not** measured display refresh. `--headless` omits GPU readback and real-time gameplay. This is not the DynaMaker recording export path.
