# AFTERLIGHT / UVSB Particle Studies

A 36-second, 1920×1080/60 showcase for the production storyboard particle pipeline. The UVSB, title cards, diagnostic atlas and stereo score are original and generated locally. The generator rasterizes text with an installed Segoe UI or DejaVu face; it does not distribute font files. No testdata, downloaded art, audio samples, chart pack, client boot, or gameplay UI are used.

| Media time | Chapter | What to inspect |
| --- | --- | --- |
| 00:00–00:10.6 | A bloom after death | A single rocket fans out into sparks, rotating filaments and an expanding shock ring. Two branches emit delayed embers with partial velocity inheritance. |
| 00:10.3–00:21.5 | Three fields, one flow | The same streams pass through a curl, a damped attractor and a time-oscillating pulse. The drawn contours follow their separate media-time windows; all three are active from 15.15 to 19.40 s. |
| 00:21.2–00:27.7 | Five looks. No textures. | Each of `soft-dot`, `dot`, `spark`, `ring` and `shard` has a large native swatch and a small live emitter. |
| 00:27.4–00:36.0 | Edge glow: off / on | Left inset shows the complete atlas and bright magenta neighboring tiles. Both live specimens use the same irregular hollow crop, fixed birth parameters, velocity stretch and spin. Only the right emitter declares a 15-logical-pixel cyan glow. |

## Prepare and preflight

From the repository root with Python 3.10+, .NET SDK supporting `net9.0`, Godot 4.7.1 Mono, FFmpeg with `libx264` and AAC, and FFprobe:

```powershell
python -m pip install -r tools/storyboard-demo/particles/requirements.txt
python -B tools/storyboard-demo/particles/demo.py prepare
# Real parser, compiler and 2,160 forward sampler frames plus out-of-order checkpoints. No Godot.
dotnet run --project tools/storyboard-demo/particles/check/ParticlesCheck.csproj -c Release -- .tmp/afterlight-particles/bundle
# Builds only; does not launch the engine.
dotnet build tools/storyboard-demo/particles/capture/ParticlesCapture.csproj --nologo
```

The generated canonical score is at `.tmp/afterlight-particles/bundle/afterlight.uvsb`; its generator is [choreography.py](<choreography.py>). `prepare` rewrites the generated bundle deterministically (subject to installed font/library versions). It does not touch existing recordings. The generator has no runtime role during capture.

## Capture (authorized visible-Godot run)

Follow [handoff §6.2](<../../../docs/handoff.md#62-启动截图和录屏>) and close residual Godot processes before starting. Use the installed **console** Godot Mono executable; assign its full path to `$Godot`. Do not use `--headless`: the offscreen viewport requires a working rendering device. Run from the repository root:

```powershell
$project = 'tools/storyboard-demo/particles/capture'
$bundle = (Resolve-Path '.tmp/afterlight-particles/bundle').Path
$out = (Resolve-Path '.tmp/afterlight-particles').Path
$movie = Join-Path $out 'AFTERLIGHT - UVSB Particle Studies 1080p60.mp4'
$encoder = (Get-Command ffmpeg).Source
& $Godot --path $project -- $bundle $encoder $movie
if ($LASTEXITCODE -ne 0) { throw "Godot capture failed: $LASTEXITCODE" }
python -B tools/storyboard-demo/particles/demo.py verify
```

The scene preloads and compiles the complete UVSB with `StoryboardSampler`, then samples and renders through `StoryboardCanvas` at exactly `frame / 60` in a 1920×1080 `SubViewport`. After each GPU draw, RGB24 is piped to FFmpeg: H.264/yuv420p BT.709 + 48 kHz stereo AAC. A partial MP4 becomes the named MP4 only after complete encoding; failed runs may leave partial and checkpoint evidence. Use a fresh output stem for each retake or move the previous outputs aside explicitly. The verifier decodes both streams, checks frame count, duration/PTS, frame rate and codecs, matches encoded checkpoints to native PNGs, and checks the two atlas frames for visible cyan on the glow-on side and no magenta neighbor leakage in either live specimen. It also writes a contact sheet and machine-readable report beside the MP4.

**Crop path:** the game’s [StoryboardTextureStore](<../../../client/scripts/game/gameplay/StoryboardTextureStore.cs#L374-L389>) currently uses `Image.GetRegion` on RGBA8 before uploading an `ImageTexture`, not Godot’s `AtlasTexture` wrapper. The capture does the same synchronous preloading instead of the game's residency scheduler. The neighbors remain visible in the overview inset; the object’s texture really is the UVSB crop — no pretrimmed substitute asset is generated. This verifies the production texture/renderer path, not a shader over full-atlas `AtlasTexture` UVs.

For a fast atlas-only smoke capture (frames 1740–1799, one second at 60 fps; output has one atlas checkpoint):

```powershell
$smoke = Join-Path $out 'atlas-smoke.mp4'
& $Godot --path $project -- $bundle $encoder $smoke 1740 60
if ($LASTEXITCODE -ne 0) { throw "Godot capture failed: $LASTEXITCODE" }
python -B tools/storyboard-demo/particles/demo.py verify --video $smoke --slice 1740 60
```

The tool is not connected to shipping projects, release packages or the repository-wide verification runner. The capture and inspection artifacts remain in ignored `.tmp/afterlight-particles/`.
