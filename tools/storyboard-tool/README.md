# Storyboard CLI

Read-only checks for local UVSB scripts and v2 directory packs. The CLI calls the shared .NET validation library; it does not start Godot, run author code, or modify scripts, assets, or packs. GUI callers can use the shared library directly.

## Examples

Run from the repository root with the .NET SDK (the project targets `net9.0`):

```powershell
dotnet run --project tools/storyboard-tool -- --help
dotnet run --project tools/storyboard-tool -- check tools/storyboard-demo/fixtures/fragments/fragment-refs.uvsb
dotnet run --project tools/storyboard-tool -- check-pack .tmp/storyboard-demo/prism-relay
dotnet run --project tools/storyboard-tool -- check-pack .tmp/storyboard-demo/prism-relay --chart demo-replace --json
```

The last two examples use the local pack produced by the [Prism Relay generator](<../storyboard-demo/README.md>). Quote paths containing spaces.

## What gets checked

- `check <file.uvsb> [--json]` checks source syntax and source-level rules. It inspects declared local MP4 containers and source trims, but does not look for pack bindings or open PNG files. It does not validate PNG dimensions, asset-dependent geometry, chart timing, or audio.
- `check-pack <pack-dir> [--chart <id>] [--json]` checks the Storyboard bindings in a saved local v2 directory pack. Give it the pack root, not the `storyboard` subdirectory. It preflights bound scripts and assets and checks each selected binding using that chart's BPM map, audio offset, and audio duration. Without `--chart`, it selects all charts. With `--chart`, use the exact, case-sensitive ID; an unknown ID is invalid. A chart with no attachment is reported as `notBound` and does not fail the check. A pack with no Storyboard index can therefore pass without checking any attachments.

Pack preflight checks PNG headers and dimensions and the declared MP4 metadata and cue bounds, not the full PNG or video sample data. It does not test availability of the Windows video decoder. Peak working-set estimates include still images and gradients only. It is not a general-purpose pack audit: unbound chart files and cover art are not checked. Stray bindings whose chart IDs do not exist are warnings; their scripts aren't opened. Bound charts use the shared v2 decoder and WAV/MP3/FLAC/Vorbis duration probe. The CLI caps buffered pack metadata at 4 MiB, charts at 32 MiB each, and accepts local regular files, not links.

The estimated active texture set includes aligned RGBA8 rows, separately resident crops, and the shared gradient page if present. Slot and byte peaks may occur at different media times. Budget warnings are advisory; the estimate doesn't model prefetch overlap, live upload/retirement, or measured VRAM. Neither command verifies image decode in Godot, how the scene looks or reads in play, device performance, or release eligibility.

## GUI integration

Reference the shared .NET library and call `StoryboardValidation.CheckSourceText(text, sourceName)` for an unsaved text buffer or `StoryboardValidation.CheckPack(packDirectory, chartId)` for a saved pack. Use the structured diagnostics (source name, one-based line/column or JSON pointer when available, chart, fragment and object) instead of parsing CLI output. File paths in pack diagnostics are relative to the pack root. For an actual saved binding use `StoryboardValidation.OpenBoundPreview(packDirectory, exactChartId)`. It shares the pack check and returns that chart's compiled sampler, BPM timeline, resolved audio, script directory, video cues with exact frame selection, and both the recording and authored playback end in seconds. An unbound chart returns a successful `Check` with `notBound` and no preview; errors return diagnostics and no preview. Use `DisplayEndSeconds` for the mounted backdrop: an attachment with no timed draws can still replace the stock background for the recording. Keep the sampler on one thread. This is a snapshot of metadata and timing, not a decoder, live file watcher, editable project model or a guarantee that later reads of changed media will succeed. The layout of the future GUI is not part of this tool.

## Exit codes and JSON

| Code | Meaning |
| --- | --- |
| `0` | Check passed (with or without warnings), or help was shown. |
| `1` | The requested check found invalid data. |
| `2` | Bad invocation, such as a missing operand, unknown command, or unsupported option. |

For either check, `--json` writes one JSON object to stdout for a pass or a validation failure. It contains `command`, `input`, `chartId` (the requested filter or `null`), `isValid`, `scope`, `charts`, and `diagnostics`. Source-only checks have no chart entries. A chart entry has `chartId`, `scriptPath`, `status` (`notBound`, `valid`, or `invalid`), and a nullable `workingSet` with peaks in slots and bytes and their times in media seconds. Valid bindings also report `recordingDurationSeconds` and `playbackEndSeconds`; both are null for unchecked or invalid bindings. Diagnostics carry a severity (`error` or `warning`), a code, a message, and source or chart location information when available. Bad invocations write a usage error to stderr instead of a JSON report.
