# Storyboard CLI

Run from the checkout with .NET 9. All three commands leave the input pack unchanged. Only `validate-render` launches Godot and compiles pack shaders. Use trusted local projects for this step.

```powershell
dotnet run --project tools/storyboard-tool -- check tools/storyboard-demo/fixtures/fragments/fragment-refs.uvsb
dotnet run --project tools/storyboard-tool -- check-pack .tmp/ensemble --chart switchyard --json
dotnet run --project tools/storyboard-tool -- validate-render .tmp/ensemble --chart switchyard --json
```

Generate [Ensemble](<../storyboard-sdk-demo/README.md>) for the pack examples. Quote paths containing spaces. Use `--help` for syntax.

| Command | Coverage |
| --- | --- |
| `check <file.uvsb>` | Syntax, source rules, declared MP4 containers and trims. Skips pack bindings, PNG data, chart timing and audio. |
| `check-pack <pack-dir>` | Local v2 bindings, chart BPM, offset and audio duration, PNG headers, MP4 metadata, [stage resources](<../../docs/storyboard-stage.md>), embedded GLB structure and named animations. |
| `validate-render <pack-dir>` | Pack preflight followed by Godot preparation, model import, material slots, shader compilation, uniform reflection and representative draws. |

Pack commands take the pack root and select all charts by default. `--chart <id>` requires an exact, case-sensitive ID. An unknown ID fails. A declared chart without an attachment is `notBound` and its file remains unchecked. Orphan bindings produce warnings. Static preflight can succeed with no attachments. Render validation requires at least one valid binding.

Preflight accepts regular local files and caps buffered metadata at 4 MiB and individual charts at 32 MiB. The working set estimates RGBA8 rows, crops and gradients. Byte and slot peaks can occur at different times. Estimates exclude stage resources, prefetch overlap and actual GPU allocations.

## Render validation

Use Godot 4.7.1 .NET with a graphics device. `GODOT_BIN` overrides the sibling Windows installation or `godot` on PATH. The CLI builds the [capture project](<../storyboard-demo/particles/capture>) once and opens a small window per valid binding. Each process has a 120-second timeout.

The gameplay canvas prepares the stages and samples zero plus up to seven other distinct stage start times in traversal order. Each sample shares sprite textures by PNG path and crop. The validator clears draw commands and releases these textures after each draw. It reads back a frame and skips video playback. This checks selected frames on the current renderer. Full playback, visual approval and mobile performance need separate tests.

`UVSB_RENDER` reports the first render failure per chart. Compiler errors use the shader file and line when available and include the UVSB reference. Binding and import errors point to the declaring part. To run GPU checks, build the CLI and SDK demo in Debug and run `python -B tools/storyboard-tool/smoke_render.py`.

## GUI integration

Use [StoryboardValidation](<../../shared/Storyboard/StoryboardValidation.cs>) directly for static checks. `CheckSourceText` accepts an unsaved buffer. `CheckPack` reads saved bindings. `OpenBoundPreview` returns a single-threaded sampler, recording and playback times, resolved audio, BPM timeline, stage bytes and video cues. Use `DisplayEndSeconds` for backdrop duration. Unbound charts have no preview. Reopen after changing input files.

## Exit codes and JSON

- `0` means success, including warnings or help. `1` means invalid input or render failure. `2` means bad invocation and writes usage to stderr.
- `--json` emits one object for a completed check with `command`, `input`, `chartId`, `isValid`, `scope`, `charts` and `diagnostics`. Source checks have no chart entries.
- Each chart has `chartId`, `scriptPath`, `status` (`notBound`, `valid` or `invalid`) and nullable `workingSet`. Only `valid` charts have `recordingDurationSeconds` and `playbackEndSeconds`. Both are null for `notBound` and `invalid`, including failed draws. Check the overall result before using a preview.
- Diagnostics include severity, code, message and available source, chart, fragment or object locations. File positions are one-based. Pack paths are relative to the pack root.
